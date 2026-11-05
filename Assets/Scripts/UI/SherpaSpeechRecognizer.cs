using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SherpaOnnx;
using UnityEngine;

// Transcription de la voix de l'étudiant avec Sherpa-ONNX (hors ligne, en direct).
// - Le modèle est chargé UNE fois, en arrière-plan.
// - Le son est envoyé par petits morceaux (Feed), tout le calcul se fait dans un thread à part
//   pour ne pas ralentir la scène 3D.
// - CurrentText = tout ce qui a été dit + la phrase en cours (avec majuscules et points).
//
// ISOLATION DE LA VOIX (3 filtres, dans cet ordre) :
//   1) Filtre de volume : le bruit de fond et les voix lointaines (trop faibles) sont coupés.
//   2) Empreinte vocale : pendant les ~4 premières secondes où l'étudiant parle, le programme
//      apprend sa voix. Ensuite, chaque phrase est comparée à cette empreinte : si ce n'est pas
//      la même personne (un autre élève qui parle derrière), le son est remplacé par du silence.
//   3) Si le modèle de voix est absent, seuls les filtres 1 existent (comme avant).
public sealed class SherpaSpeechRecognizer : IDisposable
{
    // Dossier du modèle dans Assets/StreamingAssets/SherpaOnnx/stt-models/
    public const string ModelFolderName = "sherpa-onnx-streaming-zipformer-en-20M-2023-02-17";

    private const string EncoderFile = "encoder-epoch-99-avg-1.int8.onnx";
    private const string DecoderFile = "decoder-epoch-99-avg-1.int8.onnx";
    private const string JoinerFile = "joiner-epoch-99-avg-1.int8.onnx";
    private const string TokensFile = "tokens.txt";

    // Modèle d'empreinte vocale : Assets/StreamingAssets/SherpaOnnx/speaker-models/
    public const string SpeakerModelFolderName = "speaker-models";
    public const string SpeakerModelFile = "nemo_en_titanet_small.onnx";

    public enum SpeakerState { Off, Learning, Ready }

    private sealed class Chunk
    {
        public float[] Samples;
        public int SampleRate;
        public bool Finish;
    }

    private readonly string modelDirectory;
    private readonly string speakerModelPath;
    private readonly object textLock = new object();
    private readonly StringBuilder committed = new StringBuilder();
    private string partial = string.Empty;
    private int version;

    private OnlineRecognizer recognizer;
    private OnlineStream curStream;                   // flux audio en cours (renouvelé à chaque nouvelle phrase)
    private bool segmentSeen;
    private SpeakerEmbeddingExtractor extractor;
    private Task loadTask;
    private BlockingCollection<Chunk> queue;
    private Thread worker;
    private TaskCompletionSource<string> finished;
    private bool disposed;

    // =====================================================================
    //  RÉGLAGES (à modifier ici si besoin)
    // =====================================================================

    // ---- 1) Filtre de volume
    // Si l'étudiant n'est pas assez capté : baisser GateMultiplier (ex. 2) ou GateMinimum (ex. 0.004).
    // Si du bruit passe encore : les augmenter (ex. 4 et 0.012).
    public float GateMultiplier = 3f;
    public float GateMinimum = 0.006f;

    // Une voix plus faible que (ce ratio x le volume habituel de l'étudiant) est ignorée :
    // c'est la voix des gens loin du micro. 0 = désactivé. Si l'étudiant est coupé quand il chuchote : 0.12.
    public float NearFieldRatio = 0.20f;

    // ---- 2) Empreinte vocale
    // false = on désactive l'isolation par la voix (il reste le filtre de volume).
    public bool SpeakerIsolation = true;

    // Score de ressemblance (0 = autre personne, 1 = identique) à partir duquel on dit "c'est l'étudiant".
    //   Trop de voix d'autres personnes passent  -> augmenter (0.40)
    //   La voix de l'étudiant est parfois coupée -> baisser (0.28)
    public float SpeakerAccept = 0.34f;

    // En dessous de ce score, on arrête de transcrire (quelqu'un d'autre a pris la parole).
    public float SpeakerKeep = 0.20f;

    // true = écrit dans la Console Unity les scores ("[STT/voix] score=0.52 -> étudiant").
    // Sert à régler les seuils ci-dessus. Mettre false quand tout marche bien.
    public bool LogSpeakerScores = true;

    // ---- Constantes internes
    private const int HangoverFrames = 18;           // ~0,36 s gardées ouvertes après la fin d'un mot
    private const int PreRollFrames = 8;             // ~160 ms remises avant le début d'un mot
    private const float EnrollSeconds = 4f;          // durée de voix nécessaire pour apprendre la voix
    private const float EnrollConsistency = 0.30f;   // les 2 moitiés de l'apprentissage doivent se ressembler
    private const float DecideSeconds = 1.0f;        // 1re vérification d'une nouvelle phrase
    private const float HeldRetrySeconds = 0.5f;     // on revérifie toutes les 0,5 s tant que pas accepté
    private const float RecheckSeconds = 0.5f;       // et toutes les 0,5 s une fois accepté
    private const float WindowAcceptedSeconds = 1.5f;
    private const float WindowHeldSeconds = 2.5f;
    private const float ShortUtteranceBonus = 0.06f; // mot très court : on est un peu plus tolérant
    private const float ContinuitySeconds = 2.0f;    // une pause plus courte = même "tour de parole"
    private const float MaxHistSeconds = 6f;
    private const int MaxProfileVectors = 8;
    private const float NewStreamAfterSeconds = 1.2f; // après cette pause, le modèle repart de zéro

    // ---- État du filtre (utilisé seulement par le thread de calcul)
    private int sr = 16000;
    private int frameSize = 320;
    private float[] pend = new float[0];
    private float[] zeroFrame = new float[320];
    private readonly Queue<float[]> preRoll = new Queue<float[]>();
    private readonly List<float> outBuf = new List<float>();
    private float noiseFloor = 0.002f;
    private float voiceLevel;                         // volume habituel de l'étudiant (gardé entre les réponses)
    private int voiceCount;
    private int hangover;
    private bool inSegment;
    private long clock;                               // nombre d'échantillons traités
    private long lastOpenEnd = long.MinValue / 4;
    private bool accepted = true;                     // true = le vrai son est envoyé au modèle
    private readonly List<float> hist = new List<float>();   // son "ouvert" récent (vérification de la voix)
    private long histTotal;
    private long nextCheckAt;
    private double histLoudSum;
    private int histLoudCount;

    // ---- Empreinte de l'étudiant
    private readonly object speakerLock = new object();
    private float[] profile;                          // empreinte moyenne (normalisée)
    private readonly List<float[]> profileVectors = new List<float[]>();
    private readonly List<float> enrollBuf = new List<float>();
    private int enrollTries;
    private int extractorFailures;
    private volatile bool clearRequested;

    public string LoadError { get; private set; }
    public bool IsLoaded { get { return recognizer != null; } }
    public bool IsSessionRunning { get { return worker != null && worker.IsAlive; } }

    // Change à chaque nouveau texte (sert à ne publier que quand il y a du nouveau)
    public int Version { get { return Volatile.Read(ref version); } }

    // Off = pas d'isolation par la voix, Learning = apprend la voix, Ready = voix mémorisée
    public SpeakerState SpeakerStatus
    {
        get
        {
            if (!SpeakerIsolation || extractor == null)
                return SpeakerState.Off;
            return profile != null ? SpeakerState.Ready : SpeakerState.Learning;
        }
    }

    public SherpaSpeechRecognizer()
    {
        // À appeler sur le thread principal (Unity)
        modelDirectory = GetModelDirectory();
        speakerModelPath = GetSpeakerModelPath();
    }

    public static string GetModelDirectory()
    {
        return Path.Combine(Application.streamingAssetsPath, "SherpaOnnx", "stt-models", ModelFolderName);
    }

    public static string GetSpeakerModelPath()
    {
        return Path.Combine(Application.streamingAssetsPath, "SherpaOnnx", SpeakerModelFolderName, SpeakerModelFile);
    }

    public static bool IsModelInstalled()
    {
        string dir = GetModelDirectory();
        return File.Exists(Path.Combine(dir, EncoderFile))
            && File.Exists(Path.Combine(dir, DecoderFile))
            && File.Exists(Path.Combine(dir, JoinerFile))
            && File.Exists(Path.Combine(dir, TokensFile));
    }

    public static bool IsSpeakerModelInstalled()
    {
        return File.Exists(GetSpeakerModelPath());
    }

    // À appeler quand un NOUVEL étudiant commence : la voix mémorisée est oubliée.
    public void ResetSpeaker()
    {
        lock (speakerLock)
        {
            profile = null;
            profileVectors.Clear();
        }
        clearRequested = true;
        voiceLevel = 0f;
        voiceCount = 0;
    }

    // ---------- Chargement du modèle (en arrière-plan) ----------

    public Task LoadAsync()
    {
        if (loadTask == null)
            loadTask = Task.Run(Load);
        return loadTask;
    }

    private void Load()
    {
        try
        {
            var config = new OnlineRecognizerConfig();
            config.FeatConfig.SampleRate = 16000;
            config.FeatConfig.FeatureDim = 80;

            config.ModelConfig.Transducer.Encoder = Path.Combine(modelDirectory, EncoderFile);
            config.ModelConfig.Transducer.Decoder = Path.Combine(modelDirectory, DecoderFile);
            config.ModelConfig.Transducer.Joiner = Path.Combine(modelDirectory, JoinerFile);
            config.ModelConfig.Tokens = Path.Combine(modelDirectory, TokensFile);
            config.ModelConfig.NumThreads = 2;
            config.ModelConfig.Provider = "cpu";
            config.ModelConfig.Debug = 0;

            config.DecodingMethod = "greedy_search";
            config.MaxActivePaths = 4;

            // Fin de phrase détectée après une pause : le texte est "validé"
            config.EnableEndpoint = 1;
            config.Rule1MinTrailingSilence = 2.4f;
            config.Rule2MinTrailingSilence = 1.2f;
            config.Rule3MinUtteranceLength = 300f;

            recognizer = new OnlineRecognizer(config);
            Debug.Log("[STT] Sherpa-ONNX prêt (" + ModelFolderName + ").");
        }
        catch (Exception ex)
        {
            LoadError = ex.Message;
            Debug.LogWarning("[STT] Impossible de charger le modèle Sherpa : " + ex);
            return;
        }

        LoadSpeakerModel();
    }

    // Le modèle de voix est facultatif : s'il manque, tout marche comme avant (filtre de volume seulement).
    private void LoadSpeakerModel()
    {
        if (!SpeakerIsolation)
            return;

        if (!File.Exists(speakerModelPath))
        {
            Debug.LogWarning("[STT] Modèle de voix introuvable (" + speakerModelPath
                + ") : l'isolation par la voix est désactivée, seul le filtre de volume est actif.");
            return;
        }

        try
        {
            var sc = new SpeakerEmbeddingExtractorConfig();
            sc.Model = speakerModelPath;
            sc.NumThreads = 1;
            sc.Debug = 0;
            sc.Provider = "cpu";
            extractor = new SpeakerEmbeddingExtractor(sc);
            Debug.Log("[STT] Isolation de la voix prête (" + SpeakerModelFile + ").");
        }
        catch (Exception ex)
        {
            extractor = null;
            Debug.LogWarning("[STT] Impossible de charger le modèle de voix : " + ex.Message
                + " -> filtre de volume seulement.");
        }
    }

    // ---------- Une session = une réponse de l'étudiant ----------

    public void BeginSession()
    {
        if (recognizer == null)
            throw new InvalidOperationException("Le modèle de reconnaissance n'est pas chargé.");

        StopWorkerNow();

        lock (textLock)
        {
            committed.Clear();
            partial = string.Empty;
        }
        Interlocked.Increment(ref version);

        ResetGateState();

        var newQueue = new BlockingCollection<Chunk>();
        var newFinished = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        OnlineStream stream = recognizer.CreateStream();

        queue = newQueue;
        finished = newFinished;
        worker = new Thread(() => WorkerLoop(stream, newQueue, newFinished))
        {
            IsBackground = true,
            Name = "SherpaSTT"
        };
        worker.Start();
    }

    private void ResetGateState()
    {
        noiseFloor = 0.002f;
        hangover = 0;
        pend = new float[0];
        preRoll.Clear();
        outBuf.Clear();
        inSegment = false;
        segmentSeen = false;
        clock = 0;
        lastOpenEnd = long.MinValue / 4;
        hist.Clear();
        histTotal = 0;
        nextCheckAt = 0;
        histLoudSum = 0;
        histLoudCount = 0;
        accepted = !UseSpeakerFilter;
        enrollBuf.Clear();
        enrollTries = 0;
        clearRequested = false;
    }

    private bool UseSpeakerFilter
    {
        get { return SpeakerIsolation && extractor != null && profile != null; }
    }

    // Envoie du son (n'importe quelle fréquence : Sherpa le convertit tout seul).
    // Le son est simplement mis en file : le filtrage se fait dans le thread de calcul.
    public void Feed(float[] samples, int sampleRate)
    {
        BlockingCollection<Chunk> q = queue;
        if (q == null || q.IsAddingCompleted || samples == null || samples.Length == 0 || sampleRate <= 0)
            return;

        try
        {
            q.Add(new Chunk { Samples = samples, SampleRate = sampleRate });
        }
        catch (InvalidOperationException)
        {
            // la session vient de se terminer : on ignore
        }
    }

    // Termine la réponse : traite le dernier son et renvoie le texte complet
    public async Task<string> EndSessionAsync()
    {
        BlockingCollection<Chunk> q = queue;
        TaskCompletionSource<string> done = finished;
        if (q == null || done == null)
            return CurrentText;

        try
        {
            q.Add(new Chunk { Finish = true });
            q.CompleteAdding();
        }
        catch (InvalidOperationException)
        {
        }

        Task timeout = Task.Delay(TimeSpan.FromSeconds(4));
        if (await Task.WhenAny(done.Task, timeout) != done.Task)
            Debug.LogWarning("[STT] La transcription n'a pas fini à temps : texte partiel renvoyé.");

        return CurrentText;
    }

    public string CurrentText
    {
        get
        {
            lock (textLock)
            {
                string current = Tidy(partial, false);
                if (current.Length == 0)
                    return committed.ToString();
                return committed.Length == 0 ? current : committed + " " + current;
            }
        }
    }

    // ---------- Thread de calcul ----------

    private void WorkerLoop(OnlineStream stream, BlockingCollection<Chunk> q, TaskCompletionSource<string> done)
    {
        curStream = stream;
        try
        {
            foreach (Chunk chunk in q.GetConsumingEnumerable())
            {
                if (chunk.Finish)
                {
                    if (inSegment)
                        EndSegment();
                    DeliverOutput();

                    curStream.InputFinished();
                    DecodeAvailable();
                    CommitCurrent(true);
                    break;
                }

                if (clearRequested)
                {
                    clearRequested = false;
                    enrollBuf.Clear();
                    enrollTries = 0;
                    accepted = true;
                }

                ProcessSamples(chunk.Samples, chunk.SampleRate);
                DeliverOutput();
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[STT] Erreur pendant la transcription : " + ex.Message);
        }
        finally
        {
            try { if (curStream != null) curStream.Dispose(); } catch { }
            curStream = null;
            done.TrySetResult(CurrentText);
        }
    }

    // Envoie au modèle ce que le filtre a préparé (vrai son ou silence)
    private void DeliverOutput()
    {
        if (outBuf.Count == 0)
            return;

        float[] data = outBuf.ToArray();
        outBuf.Clear();

        curStream.AcceptWaveform(sr, data);
        DecodeAvailable();

        SetPartial(recognizer.GetResult(curStream).Text);

        if (recognizer.IsEndpoint(curStream))
            CommitCurrent(false);
    }

    private void DecodeAvailable()
    {
        while (recognizer.IsReady(curStream))
            recognizer.Decode(curStream);
    }

    // Nouvelle phrase après une vraie pause : on termine proprement l'ancien flux et on en ouvre un tout neuf.
    // (Sinon le petit modèle perd souvent les premiers mots après une pause.)
    private void RollStream()
    {
        DeliverOutput();
        curStream.InputFinished();
        DecodeAvailable();
        CommitCurrent(true);
        try { curStream.Dispose(); } catch { }
        curStream = recognizer.CreateStream();

        // un nouveau flux démarre sur un peu de silence (comme une vraie phrase), sinon le début est mal compris
        outBuf.AddRange(new float[(int)(0.5f * sr)]);
    }

    // ---------- Filtres (par tranches de 20 ms) ----------

    private void ProcessSamples(float[] samples, int sampleRate)
    {
        if (sampleRate != sr)
        {
            sr = sampleRate;
            frameSize = Math.Max(1, sr / 50);
            zeroFrame = new float[frameSize];
            pend = new float[0];
            preRoll.Clear();
        }

        float[] all;
        if (pend.Length == 0)
        {
            all = samples;
        }
        else
        {
            all = new float[pend.Length + samples.Length];
            Array.Copy(pend, 0, all, 0, pend.Length);
            Array.Copy(samples, 0, all, pend.Length, samples.Length);
        }

        int offset = 0;
        while (all.Length - offset >= frameSize)
        {
            float[] frame = new float[frameSize];
            Array.Copy(all, offset, frame, 0, frameSize);
            offset += frameSize;
            ProcessFrame(frame);
        }

        int rest = all.Length - offset;
        pend = new float[rest];
        if (rest > 0)
            Array.Copy(all, offset, pend, 0, rest);
    }

    private void ProcessFrame(float[] frame)
    {
        clock += frame.Length;

        float sum = 0f;
        for (int i = 0; i < frame.Length; i++)
            sum += frame[i] * frame[i];
        float rms = (float)Math.Sqrt(sum / frame.Length);

        // Seuil de volume : bruit ambiant x multiplicateur, et "assez proche du micro" par rapport à l'étudiant
        float threshold = Math.Max(GateMinimum, noiseFloor * GateMultiplier);
        if (voiceLevel > 0f && NearFieldRatio > 0f)
            threshold = Math.Max(threshold, voiceLevel * NearFieldRatio);
        bool loud = rms > threshold;

        if (loud)
            hangover = HangoverFrames;
        else if (hangover > 0)
            hangover--;
        else
            noiseFloor = Math.Min(0.05f, noiseFloor * 0.95f + rms * 0.05f);   // apprend le bruit ambiant

        bool open = hangover > 0;

        if (open)
        {
            if (!inSegment)
                StartSegment();
            ProcessOpenFrame(frame, loud, rms);
        }
        else
        {
            if (inSegment)
                EndSegment();
            // du silence (et pas "rien") pour que la détection de fin de phrase continue de fonctionner
            outBuf.AddRange(zeroFrame);
        }

        preRoll.Enqueue(frame);
        while (preRoll.Count > PreRollFrames)
            preRoll.Dequeue();
    }

    // Début d'une phrase (le son devient assez fort)
    private void StartSegment()
    {
        inSegment = true;

        bool filter = UseSpeakerFilter;
        bool newTurn = clock - lastOpenEnd > (long)(ContinuitySeconds * sr);

        if (segmentSeen && clock - lastOpenEnd > (long)(NewStreamAfterSeconds * sr))
            RollStream();
        segmentSeen = true;
        if (newTurn)
        {
            hist.Clear();
            histTotal = 0;
            histLoudSum = 0;
            histLoudCount = 0;
            accepted = !filter;
            nextCheckAt = (long)((accepted ? RecheckSeconds : DecideSeconds) * sr);
        }
        else if (!filter)
        {
            accepted = true;
        }

        // on remet la tranche d'avant pour ne pas couper la 1re syllabe
        foreach (float[] pre in preRoll)
        {
            hist.AddRange(pre);
            histTotal += pre.Length;
            if (accepted)
                outBuf.AddRange(pre);
        }
    }

    private void ProcessOpenFrame(float[] frame, bool loud, float rms)
    {
        hist.AddRange(frame);
        histTotal += frame.Length;
        if (loud)
        {
            histLoudSum += rms;
            histLoudCount++;
        }
        int maxHist = (int)(MaxHistSeconds * sr);
        if (hist.Count > maxHist)
            hist.RemoveRange(0, hist.Count - maxHist);

        if (accepted)
        {
            outBuf.AddRange(frame);
            if (loud)
            {
                voiceCount++;
                voiceLevel += Math.Max(0.01f, 1f / voiceCount) * (rms - voiceLevel);
            }
        }
        else
        {
            outBuf.AddRange(zeroFrame);
        }

        if (extractor == null || !SpeakerIsolation)
            return;

        // 1) Pas encore de voix mémorisée : on l'apprend avec les ~4 premières secondes de parole
        if (profile == null)
        {
            if (loud)
            {
                enrollBuf.AddRange(frame);
                if (enrollBuf.Count >= (int)(EnrollSeconds * sr))
                    TryEnroll();
            }
            return;
        }

        // 2) Voix mémorisée : on vérifie de temps en temps que c'est bien elle qui parle
        if (histTotal >= nextCheckAt)
            VerifySpeaker();
    }

    // Fin d'une phrase (le son est retombé)
    private void EndSegment()
    {
        inSegment = false;
        lastOpenEnd = clock;

        if (extractor == null || !SpeakerIsolation || profile == null || accepted)
            return;

        // Phrase courte ("Yes.", "Okay.") qui n'a pas eu le temps d'être vérifiée
        int n = hist.Count;
        bool ok;
        if (n >= (int)(0.5f * sr))
        {
            float score;
            ok = TryScore(LastSamples(WindowHeldSeconds), out score)
                 && score >= SpeakerAccept - ShortUtteranceBonus;
            Log("fin de phrase courte", score, ok);
        }
        else
        {
            float avg = histLoudCount > 0 ? (float)(histLoudSum / histLoudCount) : 0f;
            ok = voiceLevel > 0f && avg >= voiceLevel * 0.8f;
            Log("mot très court (volume " + avg.ToString("0.000") + ")", float.NaN, ok);
        }

        if (ok)
            AcceptNow();
    }

    // ---------- Voix de l'étudiant ----------

    private void TryEnroll()
    {
        float[] all = enrollBuf.ToArray();
        int half = all.Length / 2;
        float[] a = new float[half];
        float[] b = new float[all.Length - half];
        Array.Copy(all, 0, a, 0, half);
        Array.Copy(all, half, b, 0, b.Length);

        float[] ea = Embed(a);
        float[] eb = Embed(b);
        float[] eAll = Embed(all);
        if (eAll == null)
        {
            enrollBuf.Clear();
            return;
        }

        float agree = (ea != null && eb != null) ? Dot(ea, eb) : 1f;

        // Si les 2 moitiés ne se ressemblent pas, plusieurs voix se sont mélangées : on garde la 2e moitié et on continue
        if (agree < EnrollConsistency && enrollTries < 2)
        {
            enrollTries++;
            enrollBuf.RemoveRange(0, half);
            Debug.Log("[STT/voix] apprentissage incertain (accord " + agree.ToString("0.00") + ") : on recommence avec la suite.");
            return;
        }

        lock (speakerLock)
        {
            profileVectors.Clear();
            profileVectors.Add(eAll);
            profile = MeanOf(profileVectors);
        }
        enrollBuf.Clear();
        accepted = true;
        nextCheckAt = histTotal + (long)(RecheckSeconds * sr);
        Debug.Log("[STT/voix] Voix de l'étudiant mémorisée (accord " + agree.ToString("0.00")
            + "). Les autres voix sont maintenant ignorées.");
    }

    private void VerifySpeaker()
    {
        float score;
        float seconds = accepted ? WindowAcceptedSeconds : WindowHeldSeconds;
        float[] window = LastSamples(seconds);
        if (!TryScore(window, out score))
        {
            nextCheckAt = histTotal + (long)(HeldRetrySeconds * sr);
            return;
        }

        if (accepted)
        {
            if (score < SpeakerKeep)
            {
                // Une autre voix (ou un doute) : on arrête de transcrire. Si c'était une fausse alerte,
                // la suite est récupérée dès que la voix de l'étudiant est reconnue à nouveau.
                Log("autre voix", score, false);
                accepted = false;
                nextCheckAt = histTotal + (long)(HeldRetrySeconds * sr);
                return;
            }
            else
            {
                Log("étudiant", score, true);
                if (score >= 0.5f)
                    LearnFrom(window);
            }
            nextCheckAt = histTotal + (long)(RecheckSeconds * sr);
        }
        else
        {
            bool ok = score >= SpeakerAccept;
            Log("vérification", score, ok);
            if (ok)
                AcceptNow();
            else
                nextCheckAt = histTotal + (long)(HeldRetrySeconds * sr);
        }
    }

    // La phrase en cours est bien celle de l'étudiant : on envoie au modèle ce qui avait été retenu
    private void AcceptNow()
    {
        accepted = true;
        nextCheckAt = histTotal + (long)(RecheckSeconds * sr);

        float[] back = LastSamples(WindowHeldSeconds);
        outBuf.AddRange(back);
    }

    // Affine l'empreinte avec une voix très bien reconnue (la moyenne devient plus stable)
    private void LearnFrom(float[] window)
    {
        float[] e = Embed(window);
        if (e == null)
            return;

        lock (speakerLock)
        {
            if (profileVectors.Count >= MaxProfileVectors)
                profileVectors.RemoveAt(1);   // on garde toujours l'apprentissage de départ
            profileVectors.Add(e);
            profile = MeanOf(profileVectors);
        }
    }

    private bool TryScore(float[] window, out float score)
    {
        score = 0f;
        float[] e = Embed(window);
        float[] p = profile;
        if (e == null || p == null)
            return false;
        score = Dot(e, p);
        return true;
    }

    private float[] LastSamples(float seconds)
    {
        int n = Math.Min(hist.Count, (int)(seconds * sr));
        return hist.GetRange(hist.Count - n, n).ToArray();
    }

    private float[] Embed(float[] samples)
    {
        SpeakerEmbeddingExtractor ex = extractor;
        if (ex == null || samples == null || samples.Length < (int)(0.4f * sr))
            return null;

        try
        {
            using (OnlineStream s = ex.CreateStream())
            {
                s.AcceptWaveform(sr, samples);
                s.InputFinished();
                if (!ex.IsReady(s))
                    return null;
                return Normalize(ex.Compute(s));
            }
        }
        catch (Exception e)
        {
            extractorFailures++;
            Debug.LogWarning("[STT/voix] Erreur de calcul de l'empreinte : " + e.Message);
            if (extractorFailures >= 5)
            {
                Debug.LogWarning("[STT/voix] Trop d'erreurs : isolation par la voix désactivée.");
                extractor = null;
                accepted = true;
            }
            return null;
        }
    }

    private static float[] Normalize(float[] v)
    {
        double s = 0;
        for (int i = 0; i < v.Length; i++)
            s += (double)v[i] * v[i];
        float n = (float)Math.Sqrt(s);
        if (n < 1e-8f)
            return v;
        float[] r = new float[v.Length];
        for (int i = 0; i < v.Length; i++)
            r[i] = v[i] / n;
        return r;
    }

    private static float Dot(float[] a, float[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        double s = 0;
        for (int i = 0; i < n; i++)
            s += (double)a[i] * b[i];
        return (float)s;
    }

    private static float[] MeanOf(List<float[]> list)
    {
        float[] m = new float[list[0].Length];
        for (int k = 0; k < list.Count; k++)
            for (int i = 0; i < m.Length; i++)
                m[i] += list[k][i];
        return Normalize(m);
    }

    private void Log(string what, float score, bool ok)
    {
        if (!LogSpeakerScores)
            return;
        string s = float.IsNaN(score) ? "" : " score=" + score.ToString("0.00");
        Debug.Log("[STT/voix] " + what + s + " -> " + (ok ? "étudiant (transcrit)" : "ignoré"));
    }

    // ---------- Texte ----------

    private void SetPartial(string text)
    {
        string value = text ?? string.Empty;
        lock (textLock)
        {
            if (value == partial)
                return;
            partial = value;
        }
        Interlocked.Increment(ref version);
    }

    // La phrase en cours devient du texte "validé" (avec majuscule et point)
    private void CommitCurrent(bool final)
    {
        string text = recognizer.GetResult(curStream).Text;
        string sentence = IsNoiseWord(text) ? string.Empty : Tidy(text, true);

        lock (textLock)
        {
            if (sentence.Length > 0)
            {
                if (committed.Length > 0)
                    committed.Append(' ');
                committed.Append(sentence);
            }
            partial = string.Empty;
        }
        Interlocked.Increment(ref version);

        if (!final)
            recognizer.Reset(curStream);
    }

    // Sur du bruit, le petit modèle écrit souvent un seul mot "bidon" : on ne le garde pas
    private static bool IsNoiseWord(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return true;
        string w = raw.Trim().ToLowerInvariant();
        if (w.IndexOf(' ') >= 0)
            return false;
        switch (w)
        {
            case "the":
            case "a":
            case "and":
            case "uh":
            case "um":
            case "oh":
            case "eh":
            case "huh":
            case "hmm":
            case "yeah":
            case "but":
            case "it":
            case "so":
            case "to":
            case "in":
                return true;
            default:
                return false;
        }
    }

    // Le modèle écrit en MAJUSCULES et sans ponctuation : on rend ça lisible
    private static string Tidy(string raw, bool endWithPeriod)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        string s = raw.Trim().ToLowerInvariant();
        s = Regex.Replace(s, @"\bi\b", "I");
        s = char.ToUpperInvariant(s[0]) + s.Substring(1);

        if (endWithPeriod && !char.IsPunctuation(s[s.Length - 1]))
            s += ".";
        return s;
    }

    // ---------- Nettoyage ----------

    private void StopWorkerNow()
    {
        BlockingCollection<Chunk> q = queue;
        Thread t = worker;
        queue = null;
        worker = null;

        if (q != null && !q.IsAddingCompleted)
        {
            try { q.CompleteAdding(); } catch (InvalidOperationException) { }
        }

        if (t != null && t.IsAlive)
            t.Join(2000);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;

        StopWorkerNow();
        if (extractor != null)
        {
            extractor.Dispose();
            extractor = null;
        }
        if (recognizer != null)
        {
            recognizer.Dispose();
            recognizer = null;
        }
    }
}

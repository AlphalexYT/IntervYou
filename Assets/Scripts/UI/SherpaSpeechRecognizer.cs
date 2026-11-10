using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SherpaOnnx;
using UnityEngine;
using Debug = UnityEngine.Debug;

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
//
// TEXTE FINAL AVEC WHISPER (multilingue, beaucoup plus précis) :
//   - Pendant que l'étudiant parle, le petit modèle affiche un texte "en direct" (approximatif).
//   - Au clic sur "Finish my answer", Whisper retranscrit toute la voix de l'étudiant (déjà isolée)
//     et ce texte remplace le texte en direct : c'est lui qui sert aux déclencheurs et à l'export.
//   - Whisper reconnaît la langue tout seul : du français est écrit en français.
//   - Si Whisper est absent ou trop lent, on garde le texte en direct.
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

    // Whisper : Assets/StreamingAssets/SherpaOnnx/stt-models/sherpa-onnx-whisper-base/
    // (le gros fichier du décodeur est coupé en morceaux .part1, .part2 pour passer sur GitHub :
    //  il est recollé tout seul au 1er lancement dans le dossier des données du jeu)
    public const string WhisperFolderName = "sherpa-onnx-whisper-base";
    private const string WhisperEncoderFile = "base-encoder.int8.onnx";
    private const string WhisperDecoderFile = "base-decoder.int8.onnx";
    private const string WhisperTokensFile = "base-tokens.txt";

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
    private OfflineRecognizer whisper;
    private readonly object whisperLock = new object();
    private readonly string whisperDirectory;
    private readonly string whisperCacheDirectory;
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

    // DIAGNOSTIC : enregistre le son reçu pour chaque réponse dans un fichier .wav
    // (dossier affiché dans la Console). Désactivé par défaut : c'est la voix de l'étudiant.
    // Quand il est désactivé, les anciens fichiers de diagnostic sont supprimés au premier démarrage.
    public bool SaveDebugAudio = false;
    private static bool diagnosticNettoye;

    // ---- 3) Whisper (texte final)
    // false = on garde seulement le texte en direct du petit modèle (comme avant).
    public bool UseWhisper = true;
    // "" = Whisper reconnaît la langue tout seul. "en" = force l'anglais, "fr" = force le français.
    // Les entrevues sont en anglais (cours d'anglais langue seconde) : sans "en", un accent ou un bruit
    // faisait parfois sortir une autre langue (ex. du polonais).
    public string WhisperLanguage = "en";
    // Temps maximum d'attente du texte Whisper après "Finish my answer" (sinon texte en direct)
    public float WhisperTimeoutSeconds = 30f;

    // Son de l'étudiant gardé pour Whisper (seulement ce qui a passé les filtres)
    private readonly List<float> wAudio = new List<float>();
    private readonly List<int> wCuts = new List<int>();
    private int wSilenceRun;
    private long wSpeechSamples;
    private bool wActive;           // Whisper était prêt au début de cette réponse
    private string debugDir;
    private readonly List<float> rawDebug = new List<float>();
    private int rawRate;
    private double rawSum;
    private float rawPeak;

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
    public bool IsWhisperReady { get { return whisper != null; } }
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
        debugDir = Path.Combine(Application.persistentDataPath, "stt-debug");
        whisperDirectory = Path.Combine(Application.streamingAssetsPath, "SherpaOnnx", "stt-models", WhisperFolderName);
        whisperCacheDirectory = Path.Combine(Application.persistentDataPath, "stt-models", WhisperFolderName);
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
        LoadWhisper();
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

    // ---------- Whisper : chargement ----------

    private void LoadWhisper()
    {
        if (!UseWhisper)
            return;

        try
        {
            string encoder = Path.Combine(whisperDirectory, WhisperEncoderFile);
            string tokens = Path.Combine(whisperDirectory, WhisperTokensFile);
            string decoder = ResolveSplitFile(whisperDirectory, WhisperDecoderFile);

            if (!File.Exists(encoder) || !File.Exists(tokens) || decoder == null)
            {
                Debug.LogWarning("[STT] Whisper introuvable dans " + whisperDirectory
                    + " : on garde le texte en direct du petit modèle.");
                return;
            }

            var config = new OfflineRecognizerConfig();
            config.FeatConfig.SampleRate = 16000;
            config.FeatConfig.FeatureDim = 80;
            config.ModelConfig.Whisper.Encoder = encoder;
            config.ModelConfig.Whisper.Decoder = decoder;
            config.ModelConfig.Whisper.Language = WhisperLanguage ?? "";
            config.ModelConfig.Whisper.Task = "transcribe";
            config.ModelConfig.Whisper.TailPaddings = -1;
            config.ModelConfig.Tokens = tokens;
            config.ModelConfig.NumThreads = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
            config.ModelConfig.Provider = "cpu";
            config.ModelConfig.Debug = 0;
            config.DecodingMethod = "greedy_search";
            config.MaxActivePaths = 4;

            var w = new OfflineRecognizer(config);
            lock (whisperLock)
                whisper = w;
            Debug.Log("[STT] Whisper prêt (" + WhisperFolderName + ", " + config.ModelConfig.NumThreads + " threads).");
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[STT] Impossible de charger Whisper : " + ex.Message + " -> texte en direct seulement.");
        }
    }

    // Le décodeur fait plus de 100 Mo (limite de GitHub) : il est rangé en morceaux .part1, .part2...
    // On les recolle une seule fois dans le dossier des données du jeu (là où on a le droit d'écrire).
    private string ResolveSplitFile(string dir, string name)
    {
        string whole = Path.Combine(dir, name);
        if (File.Exists(whole))
            return whole;

        var parts = new List<string>();
        for (int i = 1; ; i++)
        {
            string p = whole + ".part" + i;
            if (!File.Exists(p))
                break;
            parts.Add(p);
        }
        if (parts.Count == 0)
            return null;

        long total = 0;
        foreach (string p in parts)
            total += new FileInfo(p).Length;

        string target = Path.Combine(whisperCacheDirectory, name);
        if (File.Exists(target) && new FileInfo(target).Length == total)
            return target;

        Directory.CreateDirectory(whisperCacheDirectory);
        string tmp = target + ".tmp";
        using (FileStream output = File.Create(tmp))
        {
            foreach (string p in parts)
                using (FileStream input = File.OpenRead(p))
                    input.CopyTo(output);
        }
        if (File.Exists(target))
            File.Delete(target);
        File.Move(tmp, target);
        Debug.Log("[STT] Modèle Whisper recollé (" + parts.Count + " morceaux) dans " + target);
        return target;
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

        SupprimerAncienDiagnostic();
        ResetGateState();
        rawDebug.Clear();
        rawRate = 0;
        rawSum = 0;
        rawPeak = 0f;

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
        wActive = whisper != null && UseWhisper;
        wAudio.Clear();
        wCuts.Clear();
        wSilenceRun = 0;
        wSpeechSamples = 0;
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
        {
            Debug.LogWarning("[STT] La transcription n'a pas fini à temps : texte partiel renvoyé.");
            return CurrentText;
        }

        // Texte final avec Whisper (sur la voix de l'étudiant gardée pendant la réponse)
        if (wActive && whisper != null)
        {
            int rate = sr;
            float[] audio = wAudio.ToArray();
            int[] cuts = wCuts.ToArray();
            long speech = wSpeechSamples;

            if (speech < (long)(0.3f * rate))
            {
                SetFinalText(string.Empty);    // presque rien dit : pas de texte inventé
            }
            else
            {
                Task<string> job = Task.Run(() => TranscribeWithWhisper(audio, cuts, rate));
                Task wait = Task.Delay(TimeSpan.FromSeconds(WhisperTimeoutSeconds));
                if (await Task.WhenAny(job, wait) == job && job.Result != null)
                    SetFinalText(job.Result);
                else
                    Debug.LogWarning("[STT] Whisper trop lent ou en erreur : on garde le texte en direct.");
            }
        }

        return CurrentText;
    }

    private void SetFinalText(string text)
    {
        lock (textLock)
        {
            committed.Clear();
            committed.Append(text ?? string.Empty);
            partial = string.Empty;
        }
        Interlocked.Increment(ref version);
    }

    // Retranscrit la réponse par morceaux de 28 s maximum (Whisper ne prend pas plus de 30 s d'un coup),
    // en coupant de préférence dans un silence.
    private string TranscribeWithWhisper(float[] audio, int[] cuts, int rate)
    {
        try
        {
            lock (whisperLock)
            {
                if (whisper == null)
                    return null;

                var watch = Stopwatch.StartNew();
                int max = (int)(28f * rate);
                var parts = new List<string>();
                int start = 0;
                while (start < audio.Length)
                {
                    int end = Math.Min(audio.Length, start + max);
                    if (end < audio.Length)
                    {
                        int best = -1;
                        foreach (int c in cuts)
                            if (c > start + 2 * rate && c <= end)
                                best = c;
                        if (best > 0)
                            end = best;
                    }

                    float[] piece = new float[end - start];
                    Array.Copy(audio, start, piece, 0, piece.Length);
                    start = end;

                    if (!HasVoice(piece, rate))
                        continue;

                    using (OfflineStream s = whisper.CreateStream())
                    {
                        s.AcceptWaveform(rate, piece);
                        whisper.Decode(s);
                        string t = CleanWhisperText(s.Result.Text);
                        if (t.Length > 0)
                            parts.Add(t);
                    }
                }

                string result = string.Join(" ", parts).Trim();
                Debug.Log("[STT] Whisper : " + (audio.Length / (float)rate).ToString("0.0") + " s de voix retranscrites en "
                    + (watch.ElapsedMilliseconds / 1000f).ToString("0.0") + " s -> \"" + result + "\"");
                return result;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[STT] Erreur Whisper : " + ex.Message);
            return null;
        }
    }

    private static bool HasVoice(float[] samples, int rate)
    {
        int loud = 0;
        foreach (float v in samples)
            if (v > 0.01f || v < -0.01f)
                loud++;
        return loud > rate / 5;
    }

    // Whisper invente parfois une phrase "toute faite" sur un bruit : on la retire.
    private static readonly string[] WhisperHallucinations =
    {
        "thank you", "thanks for watching", "thank you for watching", "thank you very much", "you", "bye",
        "merci", "merci d'avoir regardé", "merci de votre attention",
        "sous-titres réalisés par la communauté d'amara.org", "sous-titrage st' 501", "sous-titrage société radio-canada"
    };

    private static string CleanWhisperText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        // [Music], (applause), *rires*... : pas des paroles
        string s = Regex.Replace(raw, @"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*", " ");
        s = Regex.Replace(s, @"\s+", " ").Trim();

        string bare = Regex.Replace(s.ToLowerInvariant(), @"[.!?,…\s]+$", "").Trim();
        foreach (string h in WhisperHallucinations)
            if (bare == h)
                return string.Empty;
        return s;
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
                    ReportDebug();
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

    // Résumé dans la Console + fichier .wav du son reçu (pour comprendre une mauvaise transcription)
    private void ReportDebug()
    {
        try
        {
            long n = (long)(clock);
            if (rawRate <= 0 || n <= 0)
            {
                Debug.LogWarning("[STT] Aucun son reçu du micro pendant cette réponse.");
                return;
            }
            float rms = (float)Math.Sqrt(rawSum / n);
            string niveau = rms < 0.003f ? "TRÈS FAIBLE (micro coupé ou trop loin ?)" : rms < 0.01f ? "faible" : rms > 0.2f ? "très fort (saturé ?)" : "correct";
            Debug.Log("[STT] Son reçu : " + (n / (float)rawRate).ToString("0.0") + " s à " + rawRate + " Hz, volume moyen "
                + rms.ToString("0.000") + " (" + niveau + "), max " + rawPeak.ToString("0.00"));

            if (!SaveDebugAudio || rawDebug.Count == 0)
                return;
            Directory.CreateDirectory(debugDir);
            string file = Path.Combine(debugDir, "reponse_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".wav");
            WriteWav(file, rawDebug, rawRate);
            Debug.Log("[STT] Son de la réponse enregistré ici (à envoyer pour diagnostic) : " + file);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[STT] Impossible d'enregistrer le son de diagnostic : " + ex.Message);
        }
    }

    // Vie privée : retire les réponses .wav écrites par d'anciennes versions (une fois par lancement)
    private void SupprimerAncienDiagnostic()
    {
        if (SaveDebugAudio || diagnosticNettoye) return;
        diagnosticNettoye = true;
        try
        {
            if (Directory.Exists(debugDir))
            {
                Directory.Delete(debugDir, true);
                Debug.Log("[STT] Anciens fichiers audio de diagnostic supprimés : " + debugDir);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[STT] Impossible de supprimer les fichiers audio de diagnostic : " + ex.Message);
        }
    }

    private static void WriteWav(string path, List<float> samples, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = samples.Count * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (float v in samples)
                w.Write((short)(Math.Max(-1f, Math.Min(1f, v)) * 32767));
        }
    }

    // ---------- Filtres (par tranches de 20 ms) ----------

    private void ProcessSamples(float[] samples, int sampleRate)
    {
        rawRate = sampleRate;
        foreach (float v in samples)
        {
            rawSum += (double)v * v;
            float a = Math.Abs(v);
            if (a > rawPeak) rawPeak = a;
        }
        if (SaveDebugAudio && rawDebug.Count < sampleRate * 180)   // 3 minutes max
            rawDebug.AddRange(samples);

        if (sampleRate != sr)
        {
            sr = sampleRate;
            frameSize = Math.Max(1, sr / 50);
            zeroFrame = new float[frameSize];
            pend = new float[0];
            preRoll.Clear();
            wAudio.Clear();
            wCuts.Clear();
            wSilenceRun = 0;
            wSpeechSamples = 0;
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
            WhisperSilence(zeroFrame.Length);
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
            {
                outBuf.AddRange(pre);
                WhisperAdd(pre, false);
            }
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
            WhisperAdd(frame, true);
            if (loud)
            {
                voiceCount++;
                voiceLevel += Math.Max(0.01f, 1f / voiceCount) * (rms - voiceLevel);
            }
        }
        else
        {
            outBuf.AddRange(zeroFrame);
            WhisperSilence(zeroFrame.Length);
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
        WhisperAdd(back, true);
    }

    // ---------- Tampon pour Whisper ----------
    // On garde la voix acceptée, avec au plus 0,3 s de silence entre deux phrases
    // (les endroits de silence servent à couper en morceaux de moins de 30 s).
    private void WhisperAdd(float[] samples, bool speech)
    {
        if (!wActive || wAudio.Count > sr * 600)
            return;
        wAudio.AddRange(samples);
        wSilenceRun = 0;
        if (speech)
            wSpeechSamples += samples.Length;
    }

    private void WhisperSilence(int n)
    {
        if (!wActive || wAudio.Count == 0)
            return;
        int max = (int)(0.3f * sr);
        if (wSilenceRun >= max)
            return;
        if (wSilenceRun == 0)
            wCuts.Add(wAudio.Count);
        int add = Math.Min(n, max - wSilenceRun);
        for (int i = 0; i < add; i++)
            wAudio.Add(0f);
        wSilenceRun += add;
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
        lock (whisperLock)
        {
            if (whisper != null)
            {
                whisper.Dispose();
                whisper = null;
            }
        }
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

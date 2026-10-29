using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SherpaOnnx;
using UnityEngine;

// Transcription de la voix de l'étudiant avec Sherpa-ONNX (hors ligne, en direct).
// - Le modèle est chargé UNE fois, en arrière-plan.
// - Le son est envoyé par petits morceaux (Feed), le calcul se fait dans un thread à part
//   pour ne pas ralentir la scène 3D.
// - CurrentText = tout ce qui a été dit + la phrase en cours (avec majuscules et points).
public sealed class SherpaSpeechRecognizer : IDisposable
{
    // Dossier du modèle dans Assets/StreamingAssets/SherpaOnnx/stt-models/
    public const string ModelFolderName = "sherpa-onnx-streaming-zipformer-en-20M-2023-02-17";

    private const string EncoderFile = "encoder-epoch-99-avg-1.int8.onnx";
    private const string DecoderFile = "decoder-epoch-99-avg-1.int8.onnx";
    private const string JoinerFile = "joiner-epoch-99-avg-1.int8.onnx";
    private const string TokensFile = "tokens.txt";

    private sealed class Chunk
    {
        public float[] Samples;
        public int SampleRate;
        public bool Finish;
    }

    private readonly string modelDirectory;
    private readonly object textLock = new object();
    private readonly StringBuilder committed = new StringBuilder();
    private string partial = string.Empty;
    private int version;

    private OnlineRecognizer recognizer;
    private Task loadTask;
    private BlockingCollection<Chunk> queue;
    private Thread worker;
    private TaskCompletionSource<string> finished;
    private bool disposed;

    public string LoadError { get; private set; }
    public bool IsLoaded { get { return recognizer != null; } }
    public bool IsSessionRunning { get { return worker != null && worker.IsAlive; } }

    // Change à chaque nouveau texte (sert à ne publier que quand il y a du nouveau)
    public int Version { get { return Volatile.Read(ref version); } }

    public SherpaSpeechRecognizer()
    {
        // À appeler sur le thread principal (Unity)
        modelDirectory = GetModelDirectory();
    }

    public static string GetModelDirectory()
    {
        return Path.Combine(Application.streamingAssetsPath, "SherpaOnnx", "stt-models", ModelFolderName);
    }

    public static bool IsModelInstalled()
    {
        string dir = GetModelDirectory();
        return File.Exists(Path.Combine(dir, EncoderFile))
            && File.Exists(Path.Combine(dir, DecoderFile))
            && File.Exists(Path.Combine(dir, JoinerFile))
            && File.Exists(Path.Combine(dir, TokensFile));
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

    // Envoie du son (n'importe quelle fréquence : Sherpa le convertit tout seul)
    public void Feed(float[] samples, int sampleRate)
    {
        BlockingCollection<Chunk> q = queue;
        if (q == null || q.IsAddingCompleted || samples == null || samples.Length == 0)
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
        try
        {
            foreach (Chunk chunk in q.GetConsumingEnumerable())
            {
                if (chunk.Finish)
                {
                    stream.InputFinished();
                    DecodeAvailable(stream);
                    CommitCurrent(stream, true);
                    break;
                }

                stream.AcceptWaveform(chunk.SampleRate, chunk.Samples);
                DecodeAvailable(stream);

                SetPartial(recognizer.GetResult(stream).Text);

                if (recognizer.IsEndpoint(stream))
                    CommitCurrent(stream, false);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[STT] Erreur pendant la transcription : " + ex.Message);
        }
        finally
        {
            try { stream.Dispose(); } catch { }
            done.TrySetResult(CurrentText);
        }
    }

    private void DecodeAvailable(OnlineStream stream)
    {
        while (recognizer.IsReady(stream))
            recognizer.Decode(stream);
    }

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
    private void CommitCurrent(OnlineStream stream, bool final)
    {
        string text = recognizer.GetResult(stream).Text;
        string sentence = Tidy(text, true);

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
            recognizer.Reset(stream);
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
        if (recognizer != null)
        {
            recognizer.Dispose();
            recognizer = null;
        }
    }
}

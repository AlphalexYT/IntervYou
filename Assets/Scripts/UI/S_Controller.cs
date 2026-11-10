using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Windows.Speech;

public class S_Controler2 : MonoBehaviour
{
    // Plus de liste d'intervieweurs ici : S_Controler (Alexandre) choisit qui est présent,
    // et chaque personnage porte son genre avec le composant IntervieweurVoix.

    private DictationRecognizer dictationRecog;
    // S_Controler est le SEUL script qui tire la salle et place les intervieweurs.
    // Ici on récupère seulement les intervieweurs présents pour leur donner une voix.
    private S_Controler salles;
    private GameObject[] intervs = Array.Empty<GameObject>();
    private readonly Dictionary<GameObject, InterviewerVoiceProfile> interviewerVoices = new();
    private readonly StringBuilder dictationTranscript = new();
    private TextToSpeechService textToSpeechService;
    private TaskCompletionSource<bool> dictationEnded;
    private Task<string> dictationStopTask;
    private string dictationHypothesis = string.Empty;
    private bool dictationActive;

    // --- Reconnaissance vocale Sherpa-ONNX (remplace la dictée Windows quand le modèle est installé) ---
    private SherpaSpeechRecognizer sherpa;
    private bool sherpaActive;
    private bool sherpaPendingStart;
    private Task<string> sherpaStopTask;
    private string lastSherpaText = string.Empty;
    private int lastPublishedVersion = -1;
    private AudioClip micClip;
    private string micDevice;
    private bool ownsMic;
    private int micLastPos;

    public event Action<string> DictationUpdated;
    public event Action<string> DictationStatusUpdated;
    public string LastDictationError { get; private set; }

    private void Start()
    {
        salles = TrouverSalles();

        textToSpeechService = FindAnyObjectByType<TextToSpeechService>();
        if (textToSpeechService == null)
            textToSpeechService = TextToSpeechService.CreateForInterview(transform);

        if (textToSpeechService != null)
            _ = textToSpeechService.InitializeAsync();

        PreloadSherpa();
    }

    private void PreloadSherpa()
    {
        if (!SherpaSpeechRecognizer.IsModelInstalled())
        {
            Debug.LogWarning("[STT] Modèle Sherpa introuvable dans " + SherpaSpeechRecognizer.GetModelDirectory()
                + " : la dictée Windows sera utilisée.");
            return;
        }

        sherpa = new SherpaSpeechRecognizer();
        _ = sherpa.LoadAsync();
    }

    private void Update()
    {
        if (sherpaPendingStart)
            TryStartPendingSherpa();

        if (!sherpaActive || sherpa == null)
            return;

        PumpMicrophone();

        int version = sherpa.Version;
        if (version != lastPublishedVersion)
        {
            lastPublishedVersion = version;
            DictationUpdated?.Invoke(sherpa.CurrentText);
        }
    }

    private S_Controler TrouverSalles()
    {
        if (salles == null)
            salles = GetComponent<S_Controler>();
        if (salles == null)
            salles = FindAnyObjectByType<S_Controler>();
        return salles;
    }

    // S_Controler n'est pas modifie : on lit son tableau prive "intervs" par reflexion.
    private static readonly System.Reflection.FieldInfo champIntervs = typeof(S_Controler).GetField(
        "intervs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    private static GameObject[] LireIntervieweursPresents(S_Controler source)
    {
        if (champIntervs == null)
        {
            Debug.LogError("[Entrevue] Champ 'intervs' introuvable dans S_Controler (renomme ?).");
            return Array.Empty<GameObject>();
        }

        var presents = new List<GameObject>();
        if (champIntervs.GetValue(source) is GameObject[] valeur)
        {
            foreach (GameObject g in valeur)
            {
                if (g != null && !presents.Contains(g))
                    presents.Add(g);
            }
        }
        return presents.ToArray();
    }

    // Ne tire plus de salle (S_Controler le fait) : récupère les intervieweurs présents et leurs voix.
    // Gardé sous ce nom pour EntrevueQuestions, qui l'appelle au début de l'entrevue.
    public void InitEntrevue()
    {
        SynchroniserIntervieweurs();
    }

    private void SynchroniserIntervieweurs()
    {
        interviewerVoices.Clear();

        S_Controler source = TrouverSalles();
        if (source == null)
        {
            intervs = Array.Empty<GameObject>();
            Debug.LogError("[Entrevue] S_Controler introuvable : aucun intervieweur.");
            return;
        }

        GameObject[] presents = LireIntervieweursPresents(source);

        // S_Controler n'a pas encore choisi ses intervieweurs (son Start() n'a pas encore tourné,
        // ou il a planté : regarder la Console). Avant, on cachait alors TOUT LE MONDE :
        // c'est pour ça que les personnages disparaissaient. Maintenant on ne cache personne.
        if (presents.Length == 0)
        {
            Debug.LogWarning("[Entrevue] S_Controler n'a encore placé aucun intervieweur : personne n'est caché.");
            if (intervs.Length == 0)
                return;
            presents = intervs;   // on garde ceux de la dernière fois
        }
        intervs = presents;

        // S_Controler2 ne cache et ne montre AUCUN personnage : c'est le travail de S_Controler (Alexandre).
        // (Avant, on cachait ici les intervieweurs "non choisis", et ça faisait disparaître tout le monde.)
        var noms = new List<string>();
        foreach (GameObject g in intervs)
            if (g != null) noms.Add(g.name + (g.activeInHierarchy ? "" : " (INACTIF)"));
        Debug.Log("[Entrevue] Intervieweurs présents (lus dans S_Controler) : " + string.Join(", ", noms));

        foreach (GameObject interviewer in intervs)
        {
            if (interviewer == null) continue;

            // Le genre est écrit sur le personnage lui-même (composant IntervieweurVoix)
            IntervieweurVoix fiche = interviewer.GetComponent<IntervieweurVoix>();
            InterviewerGender gender = fiche != null ? fiche.Genre : InterviewerGender.Unassigned;

            if (gender == InterviewerGender.Female)
                interviewerVoices[interviewer] = InterviewerVoiceProfile.Amy;
            else
            {
                // Pas de genre : on donne quand même une voix pour que la question soit lue
                interviewerVoices[interviewer] = InterviewerVoiceProfile.Ryan;
                if (gender != InterviewerGender.Male)
                    Debug.LogWarning($"[TTS] '{interviewer.name}' n'a pas de genre : ajoutez-lui le composant IntervieweurVoix. Voix d'homme par défaut.");
            }
        }
    }

    public GameObject ChooseRandomInterviewer()
    {
        // Toujours la salle actuelle de S_Controler (elle change à chaque tentative)
        SynchroniserIntervieweurs();

        if (intervs == null || intervs.Length == 0)
            return null;

        var attendees = new List<GameObject>();
        foreach (GameObject interviewer in intervs)
        {
            if (interviewer != null)
                attendees.Add(interviewer);
        }

        return attendees.Count == 0
            ? null
            : attendees[UnityEngine.Random.Range(0, attendees.Count)];
    }

    public bool TryGetVoiceProfile(
        GameObject interviewer,
        out InterviewerVoiceProfile voiceProfile)
    {
        voiceProfile = default;
        return interviewer != null
            && interviewerVoices != null
            && interviewerVoices.TryGetValue(interviewer, out voiceProfile);
    }

    public async Task SpeakForInterviewerAsync(
        GameObject interviewer,
        string text,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        if (!TryGetVoiceProfile(interviewer, out InterviewerVoiceProfile voiceProfile))
        {
            throw new InvalidOperationException(
                "Aucun profil vocal n'est associé à cet intervieweur. Configurez son genre dans l'inspecteur.");
        }

        if (textToSpeechService == null)
            textToSpeechService = FindAnyObjectByType<TextToSpeechService>();

        if (textToSpeechService == null)
            throw new InvalidOperationException("Aucun TextToSpeechService n'est disponible dans la scène d'entrevue.");

        // L'intervieweur qui lit la question s'anime (IntervieweurAnime), les autres le regardent
        IntervieweurAnime.Parole(interviewer, true);
        try
        {
            await textToSpeechService.SpeakToCompletionAsync(text, voiceProfile, cancellationToken);
        }
        finally
        {
            IntervieweurAnime.Parole(interviewer, false);
        }
    }

    public void StopInterviewSpeech()
    {
        IntervieweurAnime.Silence();

        if (textToSpeechService == null)
            textToSpeechService = FindAnyObjectByType<TextToSpeechService>();

        textToSpeechService?.StopActivePlayback();
    }

    public bool StartAnswerDictation()
    {
        if (sherpa != null)
            return StartSherpaDictation();

        if (dictationStopTask != null && !dictationStopTask.IsCompleted)
            return false;

        if (dictationRecog != null && dictationRecog.Status == SpeechSystemStatus.Running)
            return true;

        LastDictationError = null;
        dictationTranscript.Clear();
        dictationHypothesis = string.Empty;
        dictationEnded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            EnsureDictationRecognizer();
            dictationActive = true;
            dictationRecog.Start();
            if (dictationRecog.Status == SpeechSystemStatus.Running)
            {
                DictationStatusUpdated?.Invoke("Reconnaissance vocale active.");
                return true;
            }

            dictationActive = false;
            if (string.IsNullOrWhiteSpace(LastDictationError))
                SetDictationError("La reconnaissance vocale n'a pas pu démarrer.");
            return false;
        }
        catch (Exception ex)
        {
            dictationActive = false;
            SetDictationError("Impossible de démarrer la reconnaissance vocale : " + ex.Message);
            DisposeDictationRecognizer();
            return false;
        }
    }

    private void EnsureDictationRecognizer()
    {
        if (dictationRecog != null)
            return;

        dictationRecog = new DictationRecognizer();
        dictationRecog.DictationHypothesis += OnDictationHypothesis;
        dictationRecog.DictationResult += OnDictationResult;
        dictationRecog.DictationComplete += OnDictationComplete;
        dictationRecog.DictationError += OnDictationError;
    }

    private void OnDictationHypothesis(string text)
    {
        if (!dictationActive) return;
        dictationHypothesis = text ?? string.Empty;
        PublishDictationText();
    }

    private void OnDictationResult(string text, ConfidenceLevel confidence)
    {
        if (!dictationActive || string.IsNullOrWhiteSpace(text)) return;
        if (dictationTranscript.Length > 0)
            dictationTranscript.Append(' ');
        dictationTranscript.Append(text.Trim());
        dictationHypothesis = string.Empty;
        PublishDictationText();
    }

    private void OnDictationComplete(DictationCompletionCause cause)
    {
        dictationActive = false;
        dictationHypothesis = string.Empty;
        dictationEnded?.TrySetResult(true);

        string completion = cause.ToString();
        if (completion != "Complete" && completion != "Canceled")
            SetDictationError("La reconnaissance vocale s'est arrêtée : " + completion + ".");
        else
            DictationStatusUpdated?.Invoke("Reconnaissance vocale arrêtée.");
    }

    private void OnDictationError(string error, int hresult)
    {
        dictationActive = false;
        string code = hresult == 0 ? string.Empty : $" (code 0x{hresult:X8})";
        SetDictationError((string.IsNullOrWhiteSpace(error) ? "Erreur de reconnaissance vocale" : error) + code);
        dictationEnded?.TrySetResult(true);
    }

    private void PublishDictationText()
    {
        string text = dictationTranscript.ToString();
        if (!string.IsNullOrWhiteSpace(dictationHypothesis))
            text = string.IsNullOrWhiteSpace(text)
                ? dictationHypothesis
                : text + " " + dictationHypothesis;
        DictationUpdated?.Invoke(text);
    }

    // ---------------- Dictée avec Sherpa-ONNX ----------------

    private bool StartSherpaDictation()
    {
        if (sherpaStopTask != null && !sherpaStopTask.IsCompleted)
            return false;

        if (sherpaActive || sherpaPendingStart)
            return true;

        LastDictationError = null;

        if (sherpa.LoadError != null)
            return FallbackToWindowsDictation("Le modèle Sherpa n'a pas pu être chargé : " + sherpa.LoadError);

        if (!sherpa.IsLoaded)
        {
            // Le modèle finit de charger (surtout la 1re fois) : on démarre dès qu'il est prêt
            sherpaPendingStart = true;
            DictationStatusUpdated?.Invoke("Loading speech recognition...");
            return true;
        }

        return BeginSherpaSession();
    }

    private void TryStartPendingSherpa()
    {
        if (sherpa == null)
        {
            sherpaPendingStart = false;
            return;
        }

        if (sherpa.LoadError != null)
        {
            sherpaPendingStart = false;
            if (FallbackToWindowsDictation("Le modèle Sherpa n'a pas pu être chargé : " + sherpa.LoadError))
                return;
            return;
        }

        if (!sherpa.IsLoaded)
            return;

        sherpaPendingStart = false;
        BeginSherpaSession();
    }

    private bool FallbackToWindowsDictation(string reason)
    {
        Debug.LogWarning("[STT] " + reason + " -> dictée Windows.");
        sherpa?.Dispose();
        sherpa = null;
        return StartAnswerDictation();
    }

    private bool BeginSherpaSession()
    {
        if (!AcquireMic())
        {
            SetDictationError("No microphone available.");
            return false;
        }

        try
        {
            sherpa.BeginSession();
        }
        catch (Exception ex)
        {
            ReleaseMic();
            SetDictationError("Could not start speech recognition: " + ex.Message);
            return false;
        }

        lastSherpaText = string.Empty;
        lastPublishedVersion = -1;
        micLastPos = Mathf.Max(0, Microphone.GetPosition(micDevice));
        sherpaActive = true;
        DictationStatusUpdated?.Invoke("Speech recognition active.");
        return true;
    }

    private async Task<string> StopSherpaAsync()
    {
        sherpaPendingStart = false;

        if (!sherpaActive || sherpa == null)
            return lastSherpaText;

        PumpMicrophone();       // dernier bout de son avant d'arrêter
        sherpaActive = false;

        string text = await sherpa.EndSessionAsync();
        ReleaseMic();

        lastSherpaText = text ?? string.Empty;
        DictationUpdated?.Invoke(lastSherpaText);
        DictationStatusUpdated?.Invoke("Speech recognition stopped.");
        return lastSherpaText;
    }

    // On réutilise le micro déjà ouvert par EntrevueController (un seul programme peut l'utiliser)
    private bool AcquireMic()
    {
        ownsMic = false;
        micClip = null;
        micDevice = null;

        EntrevueController entrevue = FindAnyObjectByType<EntrevueController>();
        if (entrevue != null && entrevue.MicClip != null
            && !string.IsNullOrEmpty(entrevue.MicDevice)
            && Microphone.IsRecording(entrevue.MicDevice))
        {
            micClip = entrevue.MicClip;
            micDevice = entrevue.MicDevice;
            return true;
        }

        if (Microphone.devices.Length == 0)
            return false;

        string device = Microphone.devices[0];
        if (Microphone.IsRecording(device))
            return false;   // quelqu'un d'autre l'utilise et on n'a pas accès à son son

        micClip = Microphone.Start(device, true, 10, 44100);
        micDevice = device;
        ownsMic = true;
        return micClip != null;
    }

    private void ReleaseMic()
    {
        if (ownsMic && micDevice != null && Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);

        ownsMic = false;
        micClip = null;
        micDevice = null;
    }

    // Lit le nouveau son du micro depuis le dernier passage et l'envoie à Sherpa
    private void PumpMicrophone()
    {
        if (sherpa == null || micClip == null || micDevice == null)
            return;

        int position = Microphone.GetPosition(micDevice);
        if (position < 0)
            return;

        int total = micClip.samples;
        int available = position >= micLastPos ? position - micLastPos : total - micLastPos + position;
        if (available <= 0)
            return;
        if (available > total)
            available = total;

        float[] mono = new float[available];
        int firstPart = Mathf.Min(available, total - micLastPos);
        ReadMono(micLastPos, firstPart, mono, 0);
        if (firstPart < available)
            ReadMono(0, available - firstPart, mono, firstPart);

        micLastPos = position;
        sherpa.Feed(mono, micClip.frequency);
    }

    private void ReadMono(int start, int count, float[] destination, int destinationOffset)
    {
        if (count <= 0)
            return;

        int channels = Mathf.Max(1, micClip.channels);
        float[] raw = new float[count * channels];
        micClip.GetData(raw, start);

        for (int i = 0; i < count; i++)
        {
            float sum = 0f;
            for (int c = 0; c < channels; c++)
                sum += raw[i * channels + c];
            destination[destinationOffset + i] = sum / channels;
        }
    }

    private void SetDictationError(string message)
    {
        LastDictationError = message;
        Debug.LogWarning("[Dictée] " + message);
        DictationStatusUpdated?.Invoke(message);
    }

    public Task<string> StopAnswerDictationAsync()
    {
        if (sherpa != null)
        {
            if (sherpaStopTask == null || sherpaStopTask.IsCompleted)
                sherpaStopTask = StopSherpaAsync();
            return sherpaStopTask;
        }

        if (dictationStopTask != null && !dictationStopTask.IsCompleted)
            return dictationStopTask;

        dictationStopTask = StopAnswerDictationCoreAsync();
        return dictationStopTask;
    }

    private async Task<string> StopAnswerDictationCoreAsync()
    {
        DictationRecognizer recognizer = dictationRecog;
        if (recognizer == null || recognizer.Status != SpeechSystemStatus.Running)
        {
            dictationActive = false;
            return dictationTranscript.ToString();
        }

        TaskCompletionSource<bool> completion = dictationEnded;
        try
        {
            recognizer.Stop();
            if (completion != null)
            {
                Task timeout = Task.Delay(TimeSpan.FromSeconds(3));
                if (await Task.WhenAny(completion.Task, timeout) != completion.Task)
                {
                    SetDictationError("La reconnaissance vocale n'a pas confirmé son arrêt à temps.");
                    await Task.Yield();
                    DisposeDictationRecognizer();
                }
            }
        }
        catch (Exception ex)
        {
            SetDictationError("Erreur pendant l'arrêt de la reconnaissance vocale : " + ex.Message);
            DisposeDictationRecognizer();
        }
        finally
        {
            dictationActive = false;
        }

        return dictationTranscript.ToString();
    }

    private void DisposeDictationRecognizer()
    {
        if (dictationRecog == null)
            return;

        dictationRecog.DictationHypothesis -= OnDictationHypothesis;
        dictationRecog.DictationResult -= OnDictationResult;
        dictationRecog.DictationComplete -= OnDictationComplete;
        dictationRecog.DictationError -= OnDictationError;
        try
        {
            if (dictationRecog.Status == SpeechSystemStatus.Running)
                dictationRecog.Stop();
        }
        catch
        {
            // disposal below releases the native recognizer
        }

        dictationRecog.Dispose();
        dictationRecog = null;
    }

    private void OnDestroy()
    {
        sherpaActive = false;
        sherpaPendingStart = false;
        ReleaseMic();
        sherpa?.Dispose();
        sherpa = null;

        dictationActive = false;
        dictationEnded?.TrySetResult(true);
        DisposeDictationRecognizer();
    }
}
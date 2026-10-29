using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Windows.Speech;

public class S_Controler2 : MonoBehaviour
{
    [SerializeField] private GameObject[] interviewers;
    [SerializeField] private InterviewerGender[] interviewerGenders = new InterviewerGender[5];

    private DictationRecognizer dictationRecog;
    private int numSalle;
    private int nbIntervs;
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

    private struct SalleInterview
    {
        public Camera cameraITV;
        public int max_intervs;
        public Vector3[] pos_interv;
    }

    private static SalleInterview[] salleInt;

    private struct SalleAttente
    {
        public Camera cameraAtt;
        public float pos_att;
    }

    private SalleAttente[] salleAtt;

    private void Start()
    {
        ParamsSalles();

        textToSpeechService = FindAnyObjectByType<TextToSpeechService>();
        if (textToSpeechService == null)
            textToSpeechService = TextToSpeechService.CreateForInterview(transform);

        if (textToSpeechService != null)
            _ = textToSpeechService.InitializeAsync();

        PreloadSherpa();

        InitEntrevue();   // place les interviewers dès le chargement de la scène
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

    private void ParamsSalles()
    {
        salleInt = new SalleInterview[2];

        salleInt[0].max_intervs = 3;
        salleInt[0].pos_interv = new[]
        {
            new Vector3(94.692f, 9.615f, 42.791f),
            new Vector3(95.614f, 9.631f, 42.791f),
            new Vector3(96.665f, 9.631f, 42.791f)
        };
        salleInt[0].cameraITV = FindCamera("Cam_Conference");

        salleInt[1].max_intervs = 2;
        salleInt[1].pos_interv = new[]
        {
            new Vector3(86.308f, 0.507f, 56.537f),
            new Vector3(86.308f, 0.507f, 57.849f)
        };
        salleInt[1].cameraITV = FindCamera("Cam_Bureau");

        salleAtt = new SalleAttente[5];
        salleAtt[0].cameraAtt = FindCamera("Cam_AttConf");
        salleAtt[1].cameraAtt = FindCamera("Cam_AttBure");
    }

    private static Camera FindCamera(string cameraName)
    {
        GameObject cameraObject = GameObject.Find(cameraName);
        if (cameraObject != null && cameraObject.TryGetComponent(out Camera camera))
            return camera;

        Debug.LogWarning($"[Entrevue] Caméra '{cameraName}' introuvable ou sans composant Camera.");
        return null;
    }

    public void InitEntrevue()
    {
        if (salleInt == null || salleInt.Length == 0)
            ParamsSalles();

        interviewerVoices.Clear();
        List<GameObject> candidates = GetDistinctConfiguredInterviewers();
        foreach (GameObject interviewer in candidates)
            interviewer.SetActive(false);

        if (candidates.Count == 0)
        {
            intervs = Array.Empty<GameObject>();
            nbIntervs = 0;
            Debug.LogError("[Entrevue] Aucun intervieweur valide n'est configuré dans l'inspecteur.");
            return;
        }

        numSalle = UnityEngine.Random.Range(0, salleInt.Length);
        SalleInterview salle = salleInt[numSalle];
        int capacite = Mathf.Min(salle.max_intervs, salle.pos_interv?.Length ?? 0, candidates.Count);
        if (capacite <= 0 || salle.cameraITV == null)
        {
            intervs = Array.Empty<GameObject>();
            nbIntervs = 0;
            Debug.LogError($"[Entrevue] La salle {numSalle} est incomplète (caméra ou places manquantes).");
            return;
        }

        nbIntervs = UnityEngine.Random.Range(1, capacite + 1);
        // Mélanger puis prendre les premières références garantit des GameObjects distincts.
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }

        intervs = candidates.GetRange(0, nbIntervs).ToArray();
        for (int i = 0; i < intervs.Length; i++)
        {
            GameObject interviewer = intervs[i];
            int interviewerIndex = Array.IndexOf(interviewers, interviewer);
            InterviewerGender gender = interviewerIndex >= 0
                && interviewerGenders != null
                && interviewerIndex < interviewerGenders.Length
                    ? interviewerGenders[interviewerIndex]
                    : InterviewerGender.Unassigned;

            if (gender == InterviewerGender.Female)
                interviewerVoices[interviewer] = InterviewerVoiceProfile.Amy;
            else if (gender == InterviewerGender.Male)
                interviewerVoices[interviewer] = InterviewerVoiceProfile.Ryan;
            else
                Debug.LogError(
                    $"[TTS] Genre non configuré pour l'intervieweur Inspector à l'index {interviewerIndex}. " +
                    "Configurez interviewerGenders dans l'inspecteur.");

            interviewer.SetActive(true);
            interviewer.transform.position = salle.pos_interv[i];
            interviewer.transform.LookAt(salle.cameraITV.transform.position);
        }
    }

    private List<GameObject> GetDistinctConfiguredInterviewers()
    {
        var candidates = new List<GameObject>();
        if (interviewers == null)
            return candidates;

        foreach (GameObject interviewer in interviewers)
        {
            if (interviewer != null && !candidates.Contains(interviewer))
                candidates.Add(interviewer);
        }
        return candidates;
    }

    public GameObject ChooseRandomInterviewer()
    {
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

        await textToSpeechService.SpeakToCompletionAsync(text, voiceProfile, cancellationToken);
    }

    public void StopInterviewSpeech()
    {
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

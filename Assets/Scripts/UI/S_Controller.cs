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

    private void SetDictationError(string message)
    {
        LastDictationError = message;
        Debug.LogWarning("[Dictée] " + message);
        DictationStatusUpdated?.Invoke(message);
    }

    public Task<string> StopAnswerDictationAsync()
    {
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
        { // disposal below releases the native recognizer  }

            dictationRecog.Dispose();
            dictationRecog = null;
        }
    }

    private void OnDestroy()
    {
        dictationActive = false;
        dictationEnded?.TrySetResult(true);
        DisposeDictationRecognizer();
    }
}

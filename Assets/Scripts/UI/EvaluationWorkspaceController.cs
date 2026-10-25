using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Video;

public class EvaluationWorkspaceController : MonoBehaviour
{
    [Serializable]
    private sealed class GradingDetails
    {
        public bool rubricProvided;
        public string feedback;
        public int presence;
        public int communication;
        public int relevance;
        public int knowledge;
        public int structure;
        public bool eyeContact;
        public bool activeListening;
        public bool relevantExamples;
        public bool clearStructure;
        public bool professionalism;
        public bool reflection;
    }

    private readonly string[] rubricSliderNames =
    {
        "eval-rubric-presence-slider",
        "eval-rubric-communication-slider",
        "eval-rubric-relevance-slider",
        "eval-rubric-knowledge-slider",
        "eval-rubric-structure-slider"
    };

    private readonly string[] rubricInputNames =
    {
        "eval-rubric-presence-input",
        "eval-rubric-communication-input",
        "eval-rubric-relevance-input",
        "eval-rubric-knowledge-input",
        "eval-rubric-structure-input"
    };

    private readonly string[] observationNames =
    {
        "eval-observation-eye-contact",
        "eval-observation-active-listening",
        "eval-observation-examples",
        "eval-observation-structure",
        "eval-observation-professionalism",
        "eval-observation-reflection"
    };

    private readonly int[] rubricMaximums = { 25, 25, 20, 20, 10 };

    private Label studentNameLabel;
    private Label videoPlaceholder;
    private Label gradeHintLabel;
    private Label saveStatusLabel;
    private VisualElement triggersContainer;
    private VisualElement videoScreen;
    private TextField gradeField;
    private TextField commentField;
    private Button saveBtn;
    private Button backToStudentsBtn;
    private Button playVideoBtn;
    private Button pauseVideoBtn;
    private SliderInt[] rubricSliders;
    private IntegerField[] rubricInputs;
    private Toggle[] observationToggles;
    private EventCallback<ChangeEvent<int>>[] rubricSliderCallbacks;
    private EventCallback<ChangeEvent<int>>[] rubricInputCallbacks;
    private EventCallback<ChangeEvent<bool>>[] observationCallbacks;
    private EventCallback<ChangeEvent<string>> commentValueCallback;
    private NavigationController navigationController;
    private DashboardController dashboardController;
    private EvaluationController evaluationController;

    private string connectionString;
    private string saveButtonLabel;

    private int currentEvaluationId;
    private double persistedLegacyGrade;
    private VisualElement rootVisualElement;
    private GameObject videoPlayerObject;
    private VideoPlayer videoPlayer;
    private RenderTexture videoTexture;
    private bool isSaving;
    private bool isSyncingControls;
    private bool hasRubricScoreData;

    private bool isDestroyed;

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;

        UnbindUiCallbacks();
        DisposeVideoPlayer();
        rootVisualElement = root;
        navigationController = GetComponent<NavigationController>();
        dashboardController = GetComponent<DashboardController>();
        evaluationController = GetComponent<EvaluationController>();
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";

        studentNameLabel = root.Q<Label>("eval-student-name");
        triggersContainer = root.Q<VisualElement>("eval-detected-triggers");
        videoScreen = root.Q<VisualElement>("eval-video-screen");
        videoPlaceholder = root.Q<Label>("eval-video-placeholder");
        gradeField = root.Q<TextField>("eval-grade-field");
        commentField = root.Q<TextField>("eval-comment-field");
        gradeHintLabel = root.Q<Label>("eval-grade-hint");
        saveStatusLabel = root.Q<Label>("eval-save-status");
        saveBtn = root.Q<Button>("eval-save-button");
        backToStudentsBtn = root.Q<Button>("back-to-eval-students-button");
        playVideoBtn = root.Q<Button>("eval-video-play");
        pauseVideoBtn = root.Q<Button>("eval-video-pause");
        saveButtonLabel = saveBtn != null ? saveBtn.text : "Save evaluation";

        CacheAndBindRubricControls(root);
        if (gradeField != null)
            gradeField.isReadOnly = true;
        if (commentField != null)
        {
            commentValueCallback = _ =>
            {
                if (!isSyncingControls)
                    MarkUnsavedChanges();
            };
            commentField.RegisterValueChangedCallback(commentValueCallback);
        }

        if (saveBtn != null)
        {
            saveBtn.clicked -= HandleSaveEvaluation;
            saveBtn.clicked += HandleSaveEvaluation;
        }
        if (backToStudentsBtn != null)
        {
            backToStudentsBtn.clicked -= HandleBackToStudents;
            backToStudentsBtn.clicked += HandleBackToStudents;
        }
        if (playVideoBtn != null)
        {
            playVideoBtn.clicked -= HandlePlayVideo;
            playVideoBtn.clicked += HandlePlayVideo;
            playVideoBtn.SetEnabled(false);
        }
        if (pauseVideoBtn != null)
        {
            pauseVideoBtn.clicked -= HandlePauseVideo;
            pauseVideoBtn.clicked += HandlePauseVideo;
            pauseVideoBtn.SetEnabled(false);
        }

        CreateVideoPlayer();
    }

    private void CacheAndBindRubricControls(VisualElement root)
    {
        rubricSliders = new SliderInt[rubricSliderNames.Length];
        rubricInputs = new IntegerField[rubricInputNames.Length];
        observationToggles = new Toggle[observationNames.Length];
        rubricSliderCallbacks = new EventCallback<ChangeEvent<int>>[rubricSliderNames.Length];
        rubricInputCallbacks = new EventCallback<ChangeEvent<int>>[rubricInputNames.Length];
        observationCallbacks = new EventCallback<ChangeEvent<bool>>[observationNames.Length];

        for (int i = 0; i < rubricSliderNames.Length; i++)
        {
            int index = i;
            rubricSliders[i] = root.Q<SliderInt>(rubricSliderNames[i]);
            rubricInputs[i] = root.Q<IntegerField>(rubricInputNames[i]);

            if (rubricSliders[i] != null)
            {
                rubricSliders[i].lowValue = 0;
                rubricSliders[i].highValue = rubricMaximums[i];
                rubricSliderCallbacks[i] = evt =>
                {
                    if (isSyncingControls)
                        return;
                    SetRubricValue(index, evt.newValue);
                    MarkRubricChanged();
                };
                rubricSliders[i].RegisterValueChangedCallback(rubricSliderCallbacks[i]);
            }

            if (rubricInputs[i] != null)
            {
                rubricInputCallbacks[i] = evt =>
                {
                    if (isSyncingControls)
                        return;
                    SetRubricValue(index, evt.newValue);
                    MarkRubricChanged();
                };
                rubricInputs[i].RegisterValueChangedCallback(rubricInputCallbacks[i]);
            }
        }

        for (int i = 0; i < observationNames.Length; i++)
        {
            observationToggles[i] = root.Q<Toggle>(observationNames[i]);
            if (observationToggles[i] != null)
            {
                observationCallbacks[i] = _ =>
                {
                    if (isSyncingControls)
                        return;
                    MarkUnsavedChanges();
                };
                observationToggles[i].RegisterValueChangedCallback(observationCallbacks[i]);
            }
        }
    }

    private void CreateVideoPlayer()
    {
        if (videoScreen == null)
            return;

        videoTexture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32)
        {
            name = "EvaluationRecordingRenderTexture"
        };
        videoTexture.Create();
        videoScreen.style.backgroundImage = Background.FromRenderTexture(videoTexture);

        videoPlayerObject = new GameObject("EvaluationRecordingPlayer");
        videoPlayerObject.transform.SetParent(transform, false);
        videoPlayer = videoPlayerObject.AddComponent<VideoPlayer>();
        videoPlayer.playOnAwake = false;
        videoPlayer.isLooping = false;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.targetTexture = videoTexture;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        AudioSource audioSource = videoPlayerObject.AddComponent<AudioSource>();
        videoPlayer.SetTargetAudioSource(0, audioSource);
        videoPlayer.prepareCompleted += HandleVideoPrepared;
        videoPlayer.errorReceived += HandleVideoError;
    }

    public void InitializeWorkspaceForSubmission(int idEvaluation)
    {
        currentEvaluationId = idEvaluation;

        persistedLegacyGrade = 0;
        hasRubricScoreData = false;

        if (triggersContainer != null)
            triggersContainer.Clear();
        if (studentNameLabel != null)
            studentNameLabel.text = "Candidate: —";
        SetCommentValue(string.Empty);
        if (saveBtn != null)
            saveBtn.text = saveButtonLabel;
        SetSaveStatus(string.Empty, null);
        SetGradeHint(string.Empty);
        SetRubricControlsEnabled(true);
        SyncRubricControls(new int[rubricMaximums.Length]);
        SyncObservationControls(new bool[observationNames.Length]);
        SetTotalScore(0);
        StopCurrentVideo("Loading interview recording…");

        if (string.IsNullOrWhiteSpace(connectionString))
            return;

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                EnsureGradingDetailsColumn(connection);

                const string evaluationSql = @"
                    SELECT nomEtudiant, prenomEtudiant, noteAjustee,
                           commentaireEnseignant, gradingDetails, cheminVideo
                    FROM EvaluationEtudiant
                    WHERE idEvaluation = @id AND idEnseignant = @teacher;";

                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = evaluationSql;
                    command.Parameters.AddWithValue("@id", idEvaluation);
                    command.Parameters.AddWithValue("@teacher", TeacherSession.CurrentTeacherId);
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            if (studentNameLabel != null)
                                studentNameLabel.text = $"Candidate: {ReadText(reader, 1)} {ReadText(reader, 0)}";
                            persistedLegacyGrade = reader.IsDBNull(2)
                                ? 0
                                : Convert.ToDouble(reader.GetValue(2), CultureInfo.InvariantCulture);
                            SetCommentValue(ReadText(reader, 3));
                            LoadGradingDetails(ReadText(reader, 4));
                            ConfigureVideo(ReadText(reader, 5));
                        }
                        else
                        {
                            SetSaveStatus("This submission could not be found.", false);
                            StopCurrentVideo("Recording unavailable");
                        }
                    }
                }

                LoadDetectedTriggers(connection, idEvaluation);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError($"[EVALUATION] Could not load submission #{idEvaluation}: {exception.Message}");
            SetSaveStatus("The submission could not be loaded. Please try again.", false);
            StopCurrentVideo("Recording unavailable");
        }
    }

    private static string ReadText(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? string.Empty : Convert.ToString(reader.GetValue(ordinal));
    }

    private void EnsureGradingDetailsColumn(SqliteConnection connection)
    {
        bool hasColumn = false;
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(EvaluationEtudiant);";
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(ReadText(reader, 1), "gradingDetails", StringComparison.OrdinalIgnoreCase))
                    {
                        hasColumn = true;
                        break;
                    }
                }
            }
        }

        if (!hasColumn)
        {
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "ALTER TABLE EvaluationEtudiant ADD COLUMN gradingDetails TEXT;";
                command.ExecuteNonQuery();
            }
        }
    }

    private void LoadGradingDetails(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            SetTotalScore(persistedLegacyGrade);
            SetGradeHint(persistedLegacyGrade > 0
                ? "This submission has an existing score without a saved rubric breakdown. The total will update as you complete the rubric."
                : "Scores update automatically as you complete the rubric.");
            return;
        }

        try
        {
            GradingDetails details = JsonUtility.FromJson<GradingDetails>(json);
            if (details == null)
                throw new FormatException("The saved grading details are empty.");

            hasRubricScoreData = details.rubricProvided;
            if (commentField != null &&
                string.IsNullOrWhiteSpace(commentField.value) &&
                !string.IsNullOrWhiteSpace(details.feedback))
            {
                SetCommentValue(details.feedback);
            }
            SyncRubricControls(new[]
            {
                details.presence,
                details.communication,
                details.relevance,
                details.knowledge,
                details.structure
            });
            SyncObservationControls(new[]
            {
                details.eyeContact,
                details.activeListening,
                details.relevantExamples,
                details.clearStructure,
                details.professionalism,
                details.reflection
            });

            if (hasRubricScoreData)
            {
                UpdateTotalScore();
                SetGradeHint("Rubric breakdown loaded. Adjust any score to update the total.");
            }
            else
            {
                SetTotalScore(persistedLegacyGrade);
                SetGradeHint("Existing score retained. Complete the rubric to calculate a new total.");
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[EVALUATION] Could not read grading details: {exception.Message}");
            SetTotalScore(persistedLegacyGrade);
            SetGradeHint("Existing score retained. Complete the rubric to calculate a new total.");
        }
    }

    private void LoadDetectedTriggers(SqliteConnection connection, int idEvaluation)
    {
        if (triggersContainer == null)
            return;

        const string sql = @"SELECT t.motCleDetecte, t.pointsGagnes FROM TriggersDeclenchesEtudiant t WHERE t.idEvaluation = @id AND EXISTS (SELECT 1 FROM EvaluationEtudiant e WHERE e.idEvaluation = t.idEvaluation AND e.idEnseignant = @teacher);";
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.Parameters.AddWithValue("@id", idEvaluation);
                    command.Parameters.AddWithValue("@teacher", TeacherSession.CurrentTeacherId);
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                bool hasTriggers = false;
                while (reader.Read())
                {
                    hasTriggers = true;
                    Label badge = new Label($"✓ {ReadText(reader, 0)} (+{Convert.ToInt32(reader.GetValue(1))} pts)");
                    badge.AddToClassList("eval-trigger-badge");
                    triggersContainer.Add(badge);
                }

                if (!hasTriggers)
                {
                    Label emptyLabel = new Label("No criteria were detected for this submission.");
                    emptyLabel.AddToClassList("eval-trigger-empty");
                    triggersContainer.Add(emptyLabel);
                }
            }
        }
    }

    private void SetRubricValue(int index, int value)
    {
        int boundedValue = Mathf.Clamp(value, 0, rubricMaximums[index]);
        isSyncingControls = true;
        if (rubricSliders[index] != null && rubricSliders[index].value != boundedValue)
            rubricSliders[index].value = boundedValue;
        if (rubricInputs[index] != null && rubricInputs[index].value != boundedValue)
            rubricInputs[index].value = boundedValue;
        isSyncingControls = false;
    }

    private void SyncRubricControls(int[] values)
    {
        isSyncingControls = true;
        for (int i = 0; i < rubricMaximums.Length; i++)
        {
            int value = values != null && i < values.Length
                ? Mathf.Clamp(values[i], 0, rubricMaximums[i])
                : 0;
            if (rubricSliders != null && rubricSliders[i] != null)
                rubricSliders[i].value = value;
            if (rubricInputs != null && rubricInputs[i] != null)
                rubricInputs[i].value = value;
        }
        isSyncingControls = false;
    }

    private void SyncObservationControls(bool[] values)
    {
        isSyncingControls = true;
        for (int i = 0; i < observationNames.Length; i++)
        {
            if (observationToggles != null && observationToggles[i] != null)
                observationToggles[i].value = values != null && i < values.Length && values[i];
        }
        isSyncingControls = false;
    }

    private void MarkRubricChanged()
    {
        hasRubricScoreData = true;
        UpdateTotalScore();
        SetGradeHint("Total calculated from the five rubric categories.");
        MarkUnsavedChanges();
    }

    private void MarkUnsavedChanges()
    {
        SetSaveStatus(string.Empty, null);
        if (saveBtn != null && !isSaving)
            saveBtn.text = saveButtonLabel;
    }

    private void SetCommentValue(string value)
    {
        if (commentField == null)
            return;

        isSyncingControls = true;
        commentField.value = value ?? string.Empty;
        isSyncingControls = false;
    }

    private void UpdateTotalScore()
    {
        int total = 0;
        if (rubricInputs != null)
        {
            for (int i = 0; i < rubricInputs.Length; i++)
            {
                if (rubricInputs[i] != null)
                    total += Mathf.Clamp(rubricInputs[i].value, 0, rubricMaximums[i]);
            }
        }
        SetTotalScore(total);
    }

    private void SetTotalScore(double score)
    {
        if (double.IsNaN(score) || double.IsInfinity(score))
            score = 0;

        score = Math.Max(0d, Math.Min(100d, score));
        if (gradeField != null)
            gradeField.value = score.ToString("0.#", CultureInfo.InvariantCulture);
    }

    private void SetGradeHint(string message)
    {
        if (gradeHintLabel != null)
            gradeHintLabel.text = message ?? string.Empty;
    }

    private void SetSaveStatus(string message, bool? success)
    {
        if (saveStatusLabel == null)
            return;

        saveStatusLabel.text = message ?? string.Empty;
        saveStatusLabel.EnableInClassList("is-success", success == true);
        saveStatusLabel.EnableInClassList("is-error", success == false);
    }

    private void ConfigureVideo(string path)
    {
        if (videoPlayer == null || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StopCurrentVideo("No interview recording is available for this submission.");
            return;
        }

        videoPlayer.Stop();
        videoPlayer.url = new Uri(path).AbsoluteUri;
        if (videoPlaceholder != null)
        {
            videoPlaceholder.style.display = DisplayStyle.Flex;
            videoPlaceholder.text = "Preparing interview recording…";
        }
        if (playVideoBtn != null)
            playVideoBtn.SetEnabled(false);
        if (pauseVideoBtn != null)
            pauseVideoBtn.SetEnabled(false);
        videoPlayer.Prepare();
    }

    private void StopCurrentVideo(string message)
    {
        if (videoPlayer != null)
            videoPlayer.Stop();
        if (videoTexture != null && videoTexture.IsCreated())
        {
            videoTexture.Release();
            videoTexture.Create();
        }
        if (videoPlaceholder != null)
        {
            videoPlaceholder.style.display = DisplayStyle.Flex;
            videoPlaceholder.text = message ?? string.Empty;
        }
        if (playVideoBtn != null)
            playVideoBtn.SetEnabled(false);
        if (pauseVideoBtn != null)
            pauseVideoBtn.SetEnabled(false);
    }

    private void HandleVideoPrepared(VideoPlayer source)
    {
        if (videoPlaceholder != null)
        {
            videoPlaceholder.text = string.Empty;
            videoPlaceholder.style.display = DisplayStyle.None;
        }
        if (playVideoBtn != null)
            playVideoBtn.SetEnabled(true);
        if (pauseVideoBtn != null)
            pauseVideoBtn.SetEnabled(true);
    }

    private void HandleVideoError(VideoPlayer source, string message)
    {
        Debug.LogWarning($"[EVALUATION VIDEO] Could not prepare recording: {message}");
        if (videoPlaceholder != null)
            videoPlaceholder.text = "This recording could not be played.";
        if (playVideoBtn != null)
            playVideoBtn.SetEnabled(false);
        if (pauseVideoBtn != null)
            pauseVideoBtn.SetEnabled(false);
    }

    private void HandlePlayVideo()
    {
        if (videoPlayer != null && videoPlayer.isPrepared)
            videoPlayer.Play();
    }

    private void HandlePauseVideo()
    {
        if (videoPlayer != null && videoPlayer.isPlaying)
            videoPlayer.Pause();
    }

    private async void HandleSaveEvaluation()
    {
        if (isSaving || saveBtn == null || gradeField == null || commentField == null || currentEvaluationId <= 0)
            return;

        if (!double.TryParse(gradeField.value, NumberStyles.Number, CultureInfo.InvariantCulture, out double grade) ||
            double.IsNaN(grade) || double.IsInfinity(grade) || grade < 0 || grade > 100)
        {
            SetSaveStatus("The total score must be between 0 and 100.", false);
            return;
        }

        string comment = commentField.value ?? string.Empty;
        string detailsJson = BuildGradingDetailsJson();
        int evaluationId = currentEvaluationId;

        isSaving = true;
        SetGradingControlsEnabled(false);
        saveBtn.text = "Saving…";
        SetSaveStatus("Saving evaluation…", null);

        bool saved = false;
        string error = null;
        try
        {
            saved = await Task.Run(() => PersistEvaluation(evaluationId, grade, comment, detailsJson, out error));
        }
        catch (Exception exception)
        {
            error = exception.Message;
        }

        if (isDestroyed)
            return;

        isSaving = false;
        SetGradingControlsEnabled(true);
        if (saved)
        {
            persistedLegacyGrade = grade;
            saveBtn.text = "Evaluation saved";
            SetSaveStatus("Evaluation saved successfully.", true);
            dashboardController?.RefreshDashboardStats();
        }
        else
        {
            saveBtn.text = "Try again";
            SetSaveStatus("Could not save this evaluation. Please try again.", false);
            if (!string.IsNullOrWhiteSpace(error))
                Debug.LogError($"[EVALUATION] Could not save submission #{evaluationId}: {error}");
        }
    }

    private string BuildGradingDetailsJson()
    {
        GradingDetails details = new GradingDetails
        {
            rubricProvided = hasRubricScoreData,
            feedback = commentField != null ? commentField.value ?? string.Empty : string.Empty,
            presence = GetRubricValue(0),
            communication = GetRubricValue(1),
            relevance = GetRubricValue(2),
            knowledge = GetRubricValue(3),
            structure = GetRubricValue(4),
            eyeContact = GetObservationValue(0),
            activeListening = GetObservationValue(1),
            relevantExamples = GetObservationValue(2),
            clearStructure = GetObservationValue(3),
            professionalism = GetObservationValue(4),
            reflection = GetObservationValue(5)
        };
        return JsonUtility.ToJson(details);
    }

    private int GetRubricValue(int index)
    {
        return rubricInputs != null && rubricInputs[index] != null
            ? Mathf.Clamp(rubricInputs[index].value, 0, rubricMaximums[index])
            : 0;
    }

    private bool GetObservationValue(int index)
    {
        return observationToggles != null && observationToggles[index] != null && observationToggles[index].value;
    }

    private bool PersistEvaluation(int id, double grade, string comment, string details, out string error)
    {
        error = null;
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                EnsureGradingDetailsColumn(connection);
                const string sql = @"
                    UPDATE EvaluationEtudiant
                    SET noteAjustee = @note,
                        commentaireEnseignant = @comment,
                        gradingDetails = @details,
                        estCorrige = 1
                    WHERE idEvaluation = @id AND idEnseignant = @teacher;";

                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@note", grade);
                    command.Parameters.AddWithValue("@comment", comment ?? string.Empty);
                    command.Parameters.AddWithValue("@details", (object)details ?? DBNull.Value);
                    command.Parameters.AddWithValue("@id", id);
                    command.Parameters.AddWithValue("@teacher", TeacherSession.CurrentTeacherId);
                    return command.ExecuteNonQuery() > 0;
                }
            }
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private void SetGradingControlsEnabled(bool enabled)
    {
        SetRubricControlsEnabled(enabled);
        if (commentField != null)
            commentField.SetEnabled(enabled);
        if (backToStudentsBtn != null)
            backToStudentsBtn.SetEnabled(enabled);
        if (saveBtn != null)
            saveBtn.SetEnabled(enabled);
    }

    private void SetRubricControlsEnabled(bool enabled)
    {
        if (rubricSliders != null)
        {
            foreach (SliderInt slider in rubricSliders)
            {
                if (slider != null)
                    slider.SetEnabled(enabled);
            }
        }
        if (rubricInputs != null)
        {
            foreach (IntegerField input in rubricInputs)
            {
                if (input != null)
                    input.SetEnabled(enabled);
            }
        }
        if (observationToggles != null)
        {
            foreach (Toggle toggle in observationToggles)
            {
                if (toggle != null)
                    toggle.SetEnabled(enabled);
            }
        }
    }

    private void HandleBackToStudents()
    {
        string levelName = navigationController != null
            ? navigationController.CurrentEvaluationLevelName
            : null;

        if (string.IsNullOrWhiteSpace(levelName))
            navigationController?.ShowEvaluationsPage();
        else
        {
            navigationController.ShowEvaluationStudentsList(levelName);
            evaluationController?.RefreshCurrentLevel();
        }
    }

    private void UnbindUiCallbacks()
    {
        if (rubricSliders != null && rubricSliderCallbacks != null)
        {
            for (int i = 0; i < rubricSliders.Length && i < rubricSliderCallbacks.Length; i++)
            {
                if (rubricSliders[i] != null && rubricSliderCallbacks[i] != null)
                    rubricSliders[i].UnregisterValueChangedCallback(rubricSliderCallbacks[i]);
            }
        }

        if (rubricInputs != null && rubricInputCallbacks != null)
        {
            for (int i = 0; i < rubricInputs.Length && i < rubricInputCallbacks.Length; i++)
            {
                if (rubricInputs[i] != null && rubricInputCallbacks[i] != null)
                    rubricInputs[i].UnregisterValueChangedCallback(rubricInputCallbacks[i]);
            }
        }

        if (observationToggles != null && observationCallbacks != null)
        {
            for (int i = 0; i < observationToggles.Length && i < observationCallbacks.Length; i++)
            {
                if (observationToggles[i] != null && observationCallbacks[i] != null)
                    observationToggles[i].UnregisterValueChangedCallback(observationCallbacks[i]);
            }
        }

        if (commentField != null && commentValueCallback != null)
            commentField.UnregisterValueChangedCallback(commentValueCallback);

        if (saveBtn != null)
            saveBtn.clicked -= HandleSaveEvaluation;
        if (backToStudentsBtn != null)
            backToStudentsBtn.clicked -= HandleBackToStudents;
        if (playVideoBtn != null)
            playVideoBtn.clicked -= HandlePlayVideo;
        if (pauseVideoBtn != null)
            pauseVideoBtn.clicked -= HandlePauseVideo;
    }

    private void DisposeVideoPlayer()
    {
        if (videoPlayer != null)
        {
            videoPlayer.prepareCompleted -= HandleVideoPrepared;
            videoPlayer.errorReceived -= HandleVideoError;
            videoPlayer.Stop();
            videoPlayer.targetTexture = null;
            videoPlayer = null;
        }

        if (videoTexture != null)
        {
            videoTexture.Release();
            Destroy(videoTexture);
            videoTexture = null;
        }

        if (videoPlayerObject != null)
        {
            Destroy(videoPlayerObject);
            videoPlayerObject = null;
        }
    }

    private void OnDestroy()
    {
        isDestroyed = true;
        UnbindUiCallbacks();
        DisposeVideoPlayer();
    }
}

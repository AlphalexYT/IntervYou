using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Video;

/// <summary>
/// Grading screen of one submission: video and detected keywords on the left, the evaluation grid on the right
/// (score 1-5 per criterion with the grid's descriptor, optional comment per criterion), feedback
/// ("What went well" / "What to improve"), teacher observations, Save and Export PDF.
/// The grid comes from StreamingAssets/evaluation_rubric.json; saving goes through EvaluationGradingService,
/// which validates the grading and computes the total. Leaving with unsaved changes asks Save / Discard / Stay.
/// </summary>
public class EvaluationWorkspaceController : MonoBehaviour
{
    private Label studentNameLabel;
    private Label metaLabel;
    private Label videoPlaceholder;
    private Label totalLabel;
    private Label bandLabel;
    private Label previousBanner;
    private Label statusLabel;
    private VisualElement triggersContainer;
    private VisualElement rubricContainer;
    private VisualElement observationsContainer;
    private VisualElement dialogLayer;
    private VisualElement videoScreen;
    private ProgressBar videoProgressBar;
    private EventCallback<GeometryChangedEvent> videoScreenGeometryCallback;
    private TextField wentWellField;
    private TextField toImproveField;
    private Button saveBtn;
    private Button exportBtn;
    private Button backToStudentsBtn;
    private Button playVideoBtn;
    private Button pauseVideoBtn;
    private Button theaterBtn;
    private Label videoTimeLabel;
    private VisualElement gridElement;
    private bool theaterMode;
    private NavigationController navigationController;
    private DashboardController dashboardController;
    private EvaluationController evaluationController;

    // Created in Initialize: Unity does not allow Application.persistentDataPath in a MonoBehaviour constructor.
    private EvaluationGradingService gradingService;
    private EvaluationRubric rubric;
    private string rubricError;
    private GradingSubmission submission;

    // Current (not yet saved) grading.
    private readonly Dictionary<string, int> scores = new Dictionary<string, int>();
    private readonly Dictionary<string, string> comments = new Dictionary<string, string>();
    private readonly HashSet<string> openComments = new HashSet<string>();
    private readonly HashSet<string> collapsedSections = new HashSet<string>();
    private readonly Dictionary<string, Toggle> observationToggles = new Dictionary<string, Toggle>();
    private bool isDirty;
    private bool isLoading;

    /// <summary>Chooses where the PDF is written (default: the system "Save as" dialog). Returns null when cancelled.</summary>
    internal Func<string, string> ChooseExportPath = suggestedName =>
        SFB.StandaloneFileBrowser.SaveFilePanel("Export the evaluation as PDF",
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), suggestedName, "pdf");

    private int currentEvaluationId;
    private VisualElement rootVisualElement;
    private GameObject videoPlayerObject;
    private VideoPlayer videoPlayer;
    private RenderTexture videoTexture;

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
        gradingService = new EvaluationGradingService();

        VisualElement page = root.Q<VisualElement>("eval-workspace-page");
        VisualElement scope = page ?? root;
        TemplateContainer template = page?.Q<TemplateContainer>();
        if (template != null)
        {
            // The dialog layer is positioned over the whole page.
            template.style.flexGrow = 1;
            template.style.minHeight = 0;
            template.style.position = Position.Relative;
        }

        studentNameLabel = scope.Q<Label>("lbl-workspace-student-name");
        metaLabel = scope.Q<Label>("eval-meta");
        triggersContainer = scope.Q<VisualElement>("eval-detected-triggers");
        rubricContainer = scope.Q<VisualElement>("eval-rubric");
        observationsContainer = scope.Q<VisualElement>("eval-observations");
        dialogLayer = scope.Q<VisualElement>("eval-dialog-layer");
        totalLabel = scope.Q<Label>("eval-total-score-display");
        bandLabel = scope.Q<Label>("lbl-scoring-guide-feedback");
        previousBanner = scope.Q<Label>("eval-previous-banner");
        statusLabel = scope.Q<Label>("eval-save-status");
        wentWellField = scope.Q<TextField>("eval-went-well-field");
        toImproveField = scope.Q<TextField>("eval-to-improve-field");
        saveBtn = scope.Q<Button>("eval-save-button");
        exportBtn = scope.Q<Button>("eval-export-button");
        backToStudentsBtn = scope.Q<Button>("back-to-eval-students-button");
        videoScreen = scope.Q<VisualElement>("eval-video-screen");
        videoProgressBar = scope.Q<ProgressBar>("eval-video-progress");
        videoPlaceholder = scope.Q<Label>("eval-video-placeholder");
        playVideoBtn = scope.Q<Button>("eval-video-play");
        pauseVideoBtn = scope.Q<Button>("eval-video-pause");
        theaterBtn = scope.Q<Button>("eval-video-theater");
        videoTimeLabel = scope.Q<Label>("eval-video-time");
        gridElement = scope.Q<VisualElement>("eval-grid");
        if (theaterBtn != null)
            theaterBtn.clicked += ToggleTheaterMode;
        if (rubricContainer == null || studentNameLabel == null)
            Debug.LogError("[EVALUATION UI] The grading workspace UXML is incomplete (eval-rubric or lbl-workspace-student-name missing).");

        if (videoScreen != null)
        {
            videoScreenGeometryCallback = _ => UpdateVideoScreenAspectRatio();
            videoScreen.RegisterCallback(videoScreenGeometryCallback);
        }
        if (videoProgressBar != null)
            videoProgressBar.value = 0f;

        if (!EvaluationRubricCatalog.TryLoad(out rubric, out rubricError))
        {
            rubric = null;
            Debug.LogError("[EVALUATION] " + rubricError);
        }

        BuildObservations();
        wentWellField?.RegisterValueChangedCallback(OnFeedbackChanged);
        toImproveField?.RegisterValueChangedCallback(OnFeedbackChanged);
        if (wentWellField != null)
            wentWellField.textEdition.placeholder = "Clear answers with good examples.";
        if (toImproveField != null)
            toImproveField.textEdition.placeholder = "Use the STAR structure and finish with the result.";

        if (saveBtn != null)
            saveBtn.clicked += HandleSaveEvaluation;
        if (exportBtn != null)
            exportBtn.clicked += HandleExportPdf;
        if (backToStudentsBtn != null)
            backToStudentsBtn.clicked += HandleBackToStudents;
        if (playVideoBtn != null)
        {
            playVideoBtn.clicked += HandlePlayVideo;
            playVideoBtn.SetEnabled(false);
        }
        if (pauseVideoBtn != null)
        {
            pauseVideoBtn.clicked += HandlePauseVideo;
            pauseVideoBtn.SetEnabled(false);
        }

        navigationController?.AddLeaveGuard(GuardNavigation);
        CreateVideoPlayer();
    }

    // ---------------- Loading a submission ----------------

    public void InitializeWorkspaceForSubmission(int idEvaluation)
    {
        InitializeWorkspaceForSubmission(idEvaluation, null);
    }

    public void InitializeWorkspaceForSubmission(int idEvaluation, string candidateName)
    {
        currentEvaluationId = idEvaluation;
        submission = null;
        isLoading = true;
        scores.Clear();
        comments.Clear();
        openComments.Clear();
        collapsedSections.Clear();
        SetStatus(string.Empty, null);
        HideDialog();
        triggersContainer?.Clear();
        StopCurrentVideo("Loading interview recording…");
        SetText(studentNameLabel, string.IsNullOrWhiteSpace(candidateName) ? "—" : candidateName.Trim());
        SetText(metaLabel, string.Empty);

        try
        {
            submission = rubric != null && gradingService != null ? gradingService.Load(idEvaluation, rubric) : null;
        }
        catch (Exception exception)
        {
            Debug.LogError("[EVALUATION] Could not load submission #" + idEvaluation + ": " + exception.Message);
        }

        if (submission == null)
        {
            isLoading = false;
            RenderRubric();
            SetStatus(rubric == null ? "The evaluation grid could not be loaded. Grading is unavailable." : "This submission could not be loaded.", false);
            StopCurrentVideo("Recording unavailable");
            return;
        }

        SetText(studentNameLabel, string.IsNullOrWhiteSpace(submission.FullName) ? candidateName : submission.FullName);
        List<string> meta = new List<string>();
        if (!string.IsNullOrWhiteSpace(submission.QuestionnaireTitle)) meta.Add(submission.QuestionnaireTitle);
        if (!string.IsNullOrWhiteSpace(submission.LevelName)) meta.Add(submission.LevelName);
        if (!string.IsNullOrWhiteSpace(submission.GroupName)) meta.Add(submission.GroupName);
        if (!string.IsNullOrWhiteSpace(submission.SubmittedAt)) meta.Add("submitted " + submission.SubmittedAt);
        SetText(metaLabel, string.Join("  ·  ", meta));

        ApplyRecord(submission.Record);
        RenderKeywords();
        RenderQuestions();
        ConfigureVideo(submission.VideoPath);
        isLoading = false;
        isDirty = false;
        RenderRubric();
        if (submission.Record != null)
            SetStatus("Saved evaluation loaded (graded " + submission.Record.gradedAt + ").", true);
    }

    private void ApplyRecord(SubmissionGradingRecord record)
    {
        scores.Clear();
        comments.Clear();
        if (record != null)
        {
            foreach (CriterionGradingRecord grade in record.criteria)
            {
                if (grade == null || string.IsNullOrEmpty(grade.id))
                    continue;
                scores[grade.id] = grade.score;
                if (!string.IsNullOrEmpty(grade.comment))
                    comments[grade.id] = grade.comment;
            }
        }
        wentWellField?.SetValueWithoutNotify(record?.wentWell ?? string.Empty);
        toImproveField?.SetValueWithoutNotify(record?.toImprove ?? string.Empty);
        foreach (KeyValuePair<string, Toggle> pair in observationToggles)
            pair.Value.SetValueWithoutNotify(record != null && record.observations.Contains(pair.Key));

        if (previousBanner != null)
        {
            bool previous = submission != null && submission.HasPreviousGrading && record == null;
            previousBanner.text = previous
                ? "This submission was graded with the previous 5-category grid (" + FormatScore(submission.PersistedGrade) +
                  " / 100). That grading is kept. Score the " + rubric.CriterionCount + " criteria to grade it with the current grid."
                : string.Empty;
            previousBanner.style.display = previous ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    private void RenderKeywords()
    {
        if (triggersContainer == null)
            return;
        triggersContainer.Clear();
        if (submission.Keywords.Count == 0)
        {
            Label empty = new Label("No keyword was detected for this submission.");
            empty.AddToClassList("eg-keywords-empty");
            triggersContainer.Add(empty);
            return;
        }
        foreach (KeyValuePair<string, int> keyword in submission.Keywords)
        {
            Label chip = new Label(keyword.Key + "  +" + keyword.Value);
            chip.AddToClassList("eg-keyword");
            triggersContainer.Add(chip);
        }
    }

    // ---------------- Questions panel (student export format 2) ----------------

    private VisualElement questionsPanel;

    // Under the keywords: when each question starts in the video (click to jump there),
    // the answer recognized by the app and how many times the student asked to repeat it.
    private void RenderQuestions()
    {
        if (triggersContainer == null || triggersContainer.parent == null)
            return;
        if (questionsPanel == null)
        {
            questionsPanel = new VisualElement { name = "eval-questions" };
            questionsPanel.AddToClassList("eg-questions");
            VisualElement parent = triggersContainer.parent;
            parent.Insert(parent.IndexOf(triggersContainer) + 1, questionsPanel);
        }
        questionsPanel.Clear();

        Label title = new Label("Questions in the video");
        title.AddToClassList("eg-side-title");
        questionsPanel.Add(title);

        S_DetailsEntrevue details = submission != null ? submission.Details : null;
        if (details == null || details.Questions == null || details.Questions.Count == 0)
        {
            Label empty = new Label("This submission was made with an older version of the app: no question timeline.");
            empty.AddToClassList("eg-keywords-empty");
            questionsPanel.Add(empty);
            return;
        }

        int repeats = 0;
        foreach (S_QuestionPosee q in details.Questions) repeats += Mathf.Max(0, q.NbRepetitions);
        string summary = "Duration " + FormatTime(details.DureeSecondes) + "  ·  " + details.Questions.Count + " question"
            + (details.Questions.Count > 1 ? "s" : "") + "  ·  " + (repeats == 0 ? "no repeat asked" : repeats + " repeat" + (repeats > 1 ? "s" : "") + " asked");
        if (details.NbTentatives > 1)
            summary += "  ·  attempt " + details.NbTentatives + " (" + (details.NbTentatives - 1) + " practice before)";
        Label summaryLabel = new Label(summary);
        summaryLabel.AddToClassList("eg-questions-summary");
        questionsPanel.Add(summaryLabel);

        foreach (S_QuestionPosee q in details.Questions)
        {
            float start = Mathf.Max(0f, q.SecondeDebut);
            VisualElement row = new VisualElement();
            row.AddToClassList("eg-question-row");

            Button time = new Button(() => SeekVideo(start)) { text = FormatTime(start), tooltip = "Play the video from this question" };
            time.AddToClassList("eg-question-time");
            row.Add(time);

            VisualElement body = new VisualElement();
            body.AddToClassList("eg-question-body");
            Label text = new Label((q.EstSuivi ? "[Follow-up] " : "") + q.Texte);
            text.AddToClassList("eg-question-text");
            body.Add(text);
            if (q.NbRepetitions > 0)
            {
                Label repeated = new Label("Repeated " + q.NbRepetitions + (q.NbRepetitions > 1 ? " times" : " time"));
                repeated.AddToClassList("eg-question-tag");
                body.Add(repeated);
            }
            Label answer = new Label(string.IsNullOrWhiteSpace(q.Reponse)
                ? "No answer recognized by the app. Listen to the video."
                : "Recognized answer: " + q.Reponse);
            answer.AddToClassList("eg-question-answer");
            body.Add(answer);
            row.Add(body);
            questionsPanel.Add(row);
        }
    }

    private void SeekVideo(float seconds)
    {
        if (videoPlayer == null || !videoPlayer.isPrepared)
            return;
        double target = videoPlayer.length > 0d ? Mathf.Clamp(seconds, 0f, (float)videoPlayer.length - 0.1f) : seconds;
        videoPlayer.time = target;
        videoPlayer.Play();
    }

    // ---------------- Grid ----------------

    private void RenderRubric()
    {
        if (rubricContainer == null)
            return;
        rubricContainer.Clear();

        if (rubric == null)
        {
            Label error = new Label("The evaluation grid could not be loaded: " + rubricError);
            error.AddToClassList("eg-empty");
            rubricContainer.Add(error);
            UpdateTotal();
            return;
        }

        for (int s = 0; s < rubric.sections.Count; s++)
        {
            EvaluationRubric.Section section = rubric.sections[s];
            bool collapsed = collapsedSections.Contains(section.id);
            VisualElement sectionElement = new VisualElement { name = "eg-section-" + section.id };
            sectionElement.AddToClassList("eg-section");
            if (s == 0)
                sectionElement.AddToClassList("eg-section--first");

            VisualElement head = new VisualElement { name = "eg-section-head-" + section.id };
            head.AddToClassList("eg-section-head");
            Label arrow = new Label(collapsed ? "▸" : "▾");
            arrow.AddToClassList("eg-arrow");
            head.Add(arrow);
            Label title = new Label((s + 1) + ". " + section.title);
            title.AddToClassList("eg-section-title");
            head.Add(title);
            Label subtotal = new Label(SectionTotal(section) + " / " + rubric.SectionMax(section)) { name = "eg-section-total-" + section.id };
            subtotal.AddToClassList("eg-section-total");
            head.Add(subtotal);
            string sectionId = section.id;
            head.RegisterCallback<ClickEvent>(evt =>
            {
                if (!collapsedSections.Remove(sectionId))
                    collapsedSections.Add(sectionId);
                RenderRubric();
            });
            sectionElement.Add(head);

            if (!collapsed)
                foreach (EvaluationRubric.Criterion criterion in section.criteria)
                    sectionElement.Add(BuildCriterion(criterion));
            rubricContainer.Add(sectionElement);
        }
        UpdateTotal();
    }

    private VisualElement BuildCriterion(EvaluationRubric.Criterion criterion)
    {
        VisualElement element = new VisualElement { name = "eg-criterion-" + criterion.id };
        element.AddToClassList("eg-criterion");

        VisualElement row = new VisualElement();
        row.AddToClassList("eg-criterion-row");
        Label name = new Label(criterion.name);
        name.AddToClassList("eg-criterion-name");
        row.Add(name);

        bool hasScore = scores.TryGetValue(criterion.id, out int current);
        VisualElement buttons = new VisualElement();
        buttons.AddToClassList("eg-scores");
        for (int score = rubric.maxScore; score >= rubric.minScore; score--)
        {
            int value = score;
            Button button = new Button(() => SetScore(criterion.id, value))
            {
                text = value.ToString(CultureInfo.InvariantCulture),
                name = "eg-score-" + criterion.id + "-" + value,
                tooltip = rubric.LevelLabel(value) + ": " + rubric.LevelDescriptor(criterion, value)
            };
            button.AddToClassList("eg-score");
            if (hasScore && current == value)
                button.AddToClassList("eg-score--on");
            buttons.Add(button);
        }
        row.Add(buttons);
        element.Add(row);

        Label description = new Label(hasScore
            ? "<b>" + rubric.LevelLabel(current) + "</b> — " + rubric.LevelDescriptor(criterion, current)
            : "Choose a score from " + rubric.maxScore + " (excellent) to " + rubric.minScore + ".");
        description.enableRichText = true;
        description.AddToClassList("eg-desc");
        element.Add(description);

        string criterionId = criterion.id;
        if (openComments.Contains(criterionId) || comments.ContainsKey(criterionId))
        {
            TextField comment = new TextField { multiline = true, name = "eg-comment-" + criterionId, maxLength = EvaluationGradingService.MaxCriterionCommentLength };
            comment.AddToClassList("eg-input");
            comment.AddToClassList("eg-input--multiline");
            comment.AddToClassList("eg-input--comment");
            comment.textEdition.placeholder = "Comment on this criterion (optional)";
            comment.SetValueWithoutNotify(comments.TryGetValue(criterionId, out string text) ? text : string.Empty);
            comment.RegisterValueChangedCallback(evt =>
            {
                if (string.IsNullOrEmpty(evt.newValue))
                    comments.Remove(criterionId);
                else
                    comments[criterionId] = evt.newValue;
                MarkDirty();
            });
            element.Add(comment);
        }
        else
        {
            Button add = new Button(() =>
            {
                openComments.Add(criterionId);
                RenderRubric();
                TextField field = rubricContainer.Q<TextField>("eg-comment-" + criterionId);
                field?.schedule.Execute(() => field.Focus()).ExecuteLater(30);
            })
            { text = "+ Add a comment", name = "eg-add-comment-" + criterionId };
            add.AddToClassList("eg-add-comment");
            element.Add(add);
        }
        return element;
    }

    private void SetScore(string criterionId, int value)
    {
        if (submission == null)
            return;
        scores[criterionId] = value;
        MarkDirty();
        RenderRubric();
    }

    private int SectionTotal(EvaluationRubric.Section section)
    {
        int total = 0;
        foreach (EvaluationRubric.Criterion criterion in section.criteria)
            if (scores.TryGetValue(criterion.id, out int score))
                total += score;
        return total;
    }

    private void UpdateTotal()
    {
        if (rubric == null)
        {
            SetText(totalLabel, "—");
            SetText(bandLabel, string.Empty);
            return;
        }

        int total = 0;
        foreach (int score in scores.Values)
            total += score;
        int scored = scores.Count;

        if (scored == 0 && submission != null && submission.HasPreviousGrading && submission.Record == null)
        {
            SetText(totalLabel, FormatScore(submission.PersistedGrade) + " / 100");
            SetText(bandLabel, "Previous grading (5 categories)");
            return;
        }

        SetText(totalLabel, total + " / " + rubric.MaxTotal);
        if (scored == 0)
            SetText(bandLabel, "Not graded yet");
        else if (scored < rubric.CriterionCount)
            SetText(bandLabel, scored + " of " + rubric.CriterionCount + " criteria scored");
        else
            SetText(bandLabel, rubric.GuideText(total));
    }

    private void BuildObservations()
    {
        observationToggles.Clear();
        if (observationsContainer == null)
            return;
        observationsContainer.Clear();
        if (rubric == null)
            return;
        foreach (EvaluationRubric.Observation observation in rubric.observations)
        {
            Toggle toggle = new Toggle(observation.text) { name = "eg-observation-" + observation.id };
            toggle.AddToClassList("eg-observation");
            toggle.RegisterValueChangedCallback(_ => MarkDirty());
            observationsContainer.Add(toggle);
            observationToggles[observation.id] = toggle;
        }
    }

    private void OnFeedbackChanged(ChangeEvent<string> evt) => MarkDirty();

    private void MarkDirty()
    {
        if (isLoading || submission == null)
            return;
        isDirty = true;
        SetStatus("Unsaved changes", null);
    }

    // ---------------- Save / export ----------------

    private void HandleSaveEvaluation() => Save();

    private bool Save()
    {
        if (submission == null || rubric == null || gradingService == null)
            return false;

        List<string> observed = new List<string>();
        foreach (KeyValuePair<string, Toggle> pair in observationToggles)
            if (pair.Value.value)
                observed.Add(pair.Key);

        GradingSaveResult result = gradingService.Save(currentEvaluationId, rubric, scores, comments,
            wentWellField?.value, toImproveField?.value, observed);
        if (!result.Success)
        {
            SetStatus(result.Error, false);
            return false;
        }

        // Reload what was saved so the screen and the PDF always show the stored evaluation.
        GradingSubmission saved = gradingService.Load(currentEvaluationId, rubric);
        if (saved != null)
        {
            submission = saved;
            isLoading = true;
            ApplyRecord(submission.Record);
            isLoading = false;
        }
        isDirty = false;
        RenderRubric();
        SetStatus("Evaluation saved · " + result.Total + " / " + rubric.MaxTotal, true);
        dashboardController?.RefreshDashboardStats();
        return true;
    }

    private void HandleExportPdf()
    {
        if (submission == null || rubric == null)
            return;
        if (submission.Record == null)
        {
            SetStatus("Save a complete evaluation before exporting.", false);
            return;
        }
        if (isDirty)
        {
            SetStatus("Save your changes before exporting, so the PDF matches the saved evaluation.", false);
            return;
        }

        string path;
        try
        {
            path = ChooseExportPath?.Invoke(EvaluationPdfReport.SuggestedFileName(submission));
        }
        catch (Exception exception)
        {
            Debug.LogError("[EVALUATION] Could not open the save dialog: " + exception.Message);
            SetStatus("The save dialog could not be opened.", false);
            return;
        }
        if (string.IsNullOrWhiteSpace(path))
        {
            SetStatus("Export cancelled.", null);
            return;
        }
        if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            path += ".pdf";

        try
        {
            File.WriteAllBytes(path, EvaluationPdfReport.Build(submission, rubric, submission.Record));
            SetStatus("PDF saved: " + path, true);
        }
        catch (Exception exception)
        {
            Debug.LogError("[EVALUATION] Could not write the PDF: " + exception.Message);
            SetStatus("The PDF could not be saved there. Choose another folder.", false);
        }
    }

    // ---------------- Leaving with unsaved changes ----------------

    private bool IsVisible
    {
        get
        {
            VisualElement page = rootVisualElement?.Q<VisualElement>("eval-workspace-page");
            return page != null && page.panel != null && page.resolvedStyle.display == DisplayStyle.Flex;
        }
    }

    private bool GuardNavigation(Action proceed)
    {
        if (!isDirty || !IsVisible)
            return false;
        ShowUnsavedDialog(proceed);
        return true;
    }

    private void HandleBackToStudents()
    {
        if (isDirty)
        {
            ShowUnsavedDialog(LeaveToStudents);
            return;
        }
        LeaveToStudents();
    }

    private void LeaveToStudents()
    {
        if (navigationController == null)
        {
            Debug.LogError("[EVALUATION] Cannot return to candidates because NavigationController is unavailable.");
            return;
        }
        StopCurrentVideo("Select a candidate to continue.");
        navigationController.ShowEvaluationStudentsList(navigationController.CurrentEvaluationLevelName);
        evaluationController?.RefreshCurrentLevel();
    }

    private void ShowUnsavedDialog(Action proceed)
    {
        if (dialogLayer == null)
        {
            proceed?.Invoke();
            return;
        }
        dialogLayer.Clear();
        VisualElement dialog = new VisualElement { name = "eg-dialog" };
        dialog.AddToClassList("eg-dialog");
        Label title = new Label("Unsaved changes");
        title.AddToClassList("eg-dialog-title");
        dialog.Add(title);
        Label text = new Label("This evaluation has changes that are not saved yet.");
        text.AddToClassList("eg-dialog-text");
        dialog.Add(text);
        VisualElement actions = new VisualElement();
        actions.AddToClassList("eg-dialog-actions");
        actions.Add(DialogButton("Stay", "eg-dialog-stay", false, HideDialog));
        actions.Add(DialogButton("Discard", "eg-dialog-discard", false, () =>
        {
            HideDialog();
            isDirty = false;
            proceed?.Invoke();
        }));
        actions.Add(DialogButton("Save", "eg-dialog-save", true, () =>
        {
            HideDialog();
            if (Save())
                proceed?.Invoke();
        }));
        dialog.Add(actions);
        dialogLayer.Add(dialog);
        dialogLayer.style.display = DisplayStyle.Flex;
        dialogLayer.BringToFront();
    }

    private static Button DialogButton(string text, string name, bool primary, Action onClick)
    {
        Button button = new Button(onClick) { text = text, name = name };
        button.AddToClassList("eg-btn");
        if (primary)
            button.AddToClassList("eg-btn--primary");
        return button;
    }

    private void HideDialog()
    {
        if (dialogLayer == null)
            return;
        dialogLayer.Clear();
        dialogLayer.style.display = DisplayStyle.None;
    }

    // ---------------- Small helpers ----------------

    private void SetStatus(string message, bool? success)
    {
        if (statusLabel == null)
            return;
        statusLabel.text = message ?? string.Empty;
        statusLabel.EnableInClassList("eg-status--ok", success == true);
        statusLabel.EnableInClassList("eg-status--error", success == false);
    }

    private static void SetText(Label label, string text)
    {
        if (label != null)
            label.text = text ?? string.Empty;
    }

    private static string FormatScore(double score) => score.ToString("0.#", CultureInfo.InvariantCulture);

    // ---------------- Video (unchanged behaviour) ----------------

    private void Update()
    {
        UpdateVideoProgress();
    }

    private void UpdateVideoScreenAspectRatio()
    {
        if (videoScreen == null)
            return;
        float width = videoScreen.contentRect.width;
        if (width <= 0f || float.IsNaN(width) || float.IsInfinity(width))
            return;
        videoScreen.style.height = width * 9f / 16f;
    }

    private void UpdateVideoProgress()
    {
        bool ready = videoPlayer != null && videoPlayer.isPrepared && videoPlayer.length > 0d;
        if (videoProgressBar != null)
            videoProgressBar.value = ready ? Mathf.Clamp01((float)(videoPlayer.time / videoPlayer.length)) * 100f : 0f;
        if (videoTimeLabel != null)
        {
            string text = ready ? FormatTime(videoPlayer.time) + " / " + FormatTime(videoPlayer.length) : "0:00 / 0:00";
            if (videoTimeLabel.text != text)
                videoTimeLabel.text = text;
        }
    }

    private static string FormatTime(double seconds)
    {
        int total = Mathf.Max(0, Mathf.FloorToInt((float)seconds));
        return (total / 60) + ":" + (total % 60).ToString("00", CultureInfo.InvariantCulture);
    }

    // "Large video": the video takes the full width above the grid; "Side by side" goes back.
    private void ToggleTheaterMode()
    {
        theaterMode = !theaterMode;
        gridElement?.EnableInClassList("eg-grid--theater", theaterMode);
        if (theaterBtn != null)
            theaterBtn.text = theaterMode ? "Side by side" : "Large video";
    }

    private void CreateVideoPlayer()
    {
        if (videoScreen == null)
            return;

        videoTexture = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32)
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

    private void ConfigureVideo(string path)
    {
        if (videoPlayer == null || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StopCurrentVideo("No interview recording is available for this submission.");
            return;
        }

        videoPlayer.Stop();
        if (videoProgressBar != null)
            videoProgressBar.value = 0f;
        videoPlayer.url = new Uri(path).AbsoluteUri;
        if (videoPlaceholder != null)
        {
            videoPlaceholder.style.display = DisplayStyle.Flex;
            videoPlaceholder.text = "Preparing interview recording…";
        }
        playVideoBtn?.SetEnabled(false);
        pauseVideoBtn?.SetEnabled(false);
        videoPlayer.Prepare();
    }

    private void StopCurrentVideo(string message)
    {
        if (videoPlayer != null)
            videoPlayer.Stop();
        if (videoProgressBar != null)
            videoProgressBar.value = 0f;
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
        playVideoBtn?.SetEnabled(false);
        pauseVideoBtn?.SetEnabled(false);
    }

    private void HandleVideoPrepared(VideoPlayer source)
    {
        if (videoPlaceholder != null)
        {
            videoPlaceholder.text = string.Empty;
            videoPlaceholder.style.display = DisplayStyle.None;
        }
        playVideoBtn?.SetEnabled(true);
        pauseVideoBtn?.SetEnabled(true);
    }

    private void HandleVideoError(VideoPlayer source, string message)
    {
        Debug.LogWarning("[EVALUATION VIDEO] Could not prepare recording: " + message);
        if (videoPlaceholder != null)
            videoPlaceholder.text = "This recording could not be played.";
        playVideoBtn?.SetEnabled(false);
        pauseVideoBtn?.SetEnabled(false);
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

    private void UnbindUiCallbacks()
    {
        wentWellField?.UnregisterValueChangedCallback(OnFeedbackChanged);
        toImproveField?.UnregisterValueChangedCallback(OnFeedbackChanged);
        if (videoScreen != null && videoScreenGeometryCallback != null)
            videoScreen.UnregisterCallback(videoScreenGeometryCallback);
        videoScreenGeometryCallback = null;
        if (saveBtn != null)
            saveBtn.clicked -= HandleSaveEvaluation;
        if (exportBtn != null)
            exportBtn.clicked -= HandleExportPdf;
        if (backToStudentsBtn != null)
            backToStudentsBtn.clicked -= HandleBackToStudents;
        if (playVideoBtn != null)
            playVideoBtn.clicked -= HandlePlayVideo;
        if (pauseVideoBtn != null)
            pauseVideoBtn.clicked -= HandlePauseVideo;
        if (theaterBtn != null)
            theaterBtn.clicked -= ToggleTheaterMode;
        navigationController?.RemoveLeaveGuard(GuardNavigation);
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
        UnbindUiCallbacks();
        DisposeVideoPlayer();
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Video;

// Grading screen of one submission (eval-workspace-page of EvaluationsView.uxml):
//  left : the video, the keywords detected during the interview, the questions with their time in the video;
//  right: the grid (score per criterion + optional comment), feedback, observations, Save and Export PDF.
// The grid comes from evaluation_rubric.json (EvaluationRubric); saving goes through EvaluationGradingService.
public class EvaluationWorkspaceController : MonoBehaviour
{
    private VisualElement page, keywordsBox, questionsBox, rubricBox, observationsBox, dialogLayer, videoScreen, grid;
    private Label nameLabel, metaLabel, totalLabel, guideLabel, statusLabel, videoMessage, videoTime;
    private TextField wentWellField, toImproveField;
    private ProgressBar videoProgress;
    private Button playButton, pauseButton, theaterButton;

    private readonly EvaluationGradingService service = new EvaluationGradingService();
    private EvaluationRubric rubric;
    private GradingSubmission submission;

    // Grading being edited (saved only with Save)
    private readonly Dictionary<string, int> scores = new Dictionary<string, int>();
    private readonly Dictionary<string, string> comments = new Dictionary<string, string>();
    private readonly HashSet<string> openComments = new HashSet<string>();
    private readonly Dictionary<string, Toggle> observationToggles = new Dictionary<string, Toggle>();
    private bool unsaved;

    private VideoPlayer videoPlayer;

    public void Initialize(VisualElement root)
    {
        page = root.Q("eval-workspace-page");
        page.Q<TemplateContainer>().style.flexGrow = 1;
        nameLabel = page.Q<Label>("lbl-workspace-student-name");
        metaLabel = page.Q<Label>("eval-meta");
        keywordsBox = page.Q("eval-detected-triggers");
        rubricBox = page.Q("eval-rubric");
        observationsBox = page.Q("eval-observations");
        dialogLayer = page.Q("eval-dialog-layer");
        totalLabel = page.Q<Label>("eval-total-score-display");
        guideLabel = page.Q<Label>("lbl-scoring-guide-feedback");
        statusLabel = page.Q<Label>("eval-save-status");
        wentWellField = page.Q<TextField>("eval-went-well-field");
        toImproveField = page.Q<TextField>("eval-to-improve-field");
        videoScreen = page.Q("eval-video-screen");
        videoProgress = page.Q<ProgressBar>("eval-video-progress");
        videoMessage = page.Q<Label>("eval-video-placeholder");
        videoTime = page.Q<Label>("eval-video-time");
        playButton = page.Q<Button>("eval-video-play");
        pauseButton = page.Q<Button>("eval-video-pause");
        theaterButton = page.Q<Button>("eval-video-theater");
        grid = page.Q("eval-grid");
        UI.Show(page.Q("eval-previous-banner"), false);

        // Questions panel, placed under the keywords
        questionsBox = UI.Box("eg-questions");
        keywordsBox.parent.Insert(keywordsBox.parent.IndexOf(keywordsBox) + 1, questionsBox);

        rubric = EvaluationRubric.Load();
        if (rubric != null)
            foreach (EvaluationRubric.Observation observation in rubric.observations)
            {
                Toggle toggle = new Toggle(observation.text);
                toggle.AddToClassList("eg-observation");
                toggle.RegisterValueChangedCallback(e => MarkUnsaved());
                observationsBox.Add(toggle);
                observationToggles[observation.id] = toggle;
            }

        wentWellField.RegisterValueChangedCallback(e => MarkUnsaved());
        toImproveField.RegisterValueChangedCallback(e => MarkUnsaved());
        page.Q<Button>("eval-save-button").clicked += () => Save();
        page.Q<Button>("eval-export-button").clicked += ExportPdf;
        page.Q<Button>("back-to-eval-students-button").clicked += () => AskBeforeLeaving(BackToList);
        playButton.clicked += () => videoPlayer.Play();
        pauseButton.clicked += () => videoPlayer.Pause();
        theaterButton.clicked += ToggleLargeVideo;
        videoScreen.RegisterCallback<GeometryChangedEvent>(e => videoScreen.style.height = videoScreen.contentRect.width * 9f / 16f);

        // Sidebar clicks with unsaved changes ask Save / Discard / Stay
        GetComponent<NavigationController>().AddLeaveGuard(leave =>
        {
            if (!unsaved || page.resolvedStyle.display != DisplayStyle.Flex)
                return false;
            AskBeforeLeaving(leave);
            return true;
        });
        CreateVideoPlayer();
    }

    // ---------------- Opening a submission ----------------

    public void InitializeWorkspaceForSubmission(int evaluationId, string studentName)
    {
        HideDialog();
        scores.Clear();
        comments.Clear();
        openComments.Clear();
        nameLabel.text = studentName;
        submission = rubric != null ? service.Load(evaluationId) : null;
        if (submission == null)
        {
            ShowStatus(rubric == null ? "The evaluation grid could not be loaded. Grading is unavailable." : "This submission could not be loaded.", false);
            ShowVideoMessage("Recording unavailable");
            return;
        }

        var meta = new List<string> { submission.QuestionnaireTitle, submission.LevelName };
        if (submission.GroupName != "") meta.Add(submission.GroupName);
        if (submission.SubmittedAt != "") meta.Add("submitted " + submission.SubmittedAt);
        metaLabel.text = string.Join("  ·  ", meta);

        // Previous grading, if any
        SubmissionGradingRecord record = submission.Record;
        if (record != null)
            foreach (CriterionGradingRecord grade in record.criteria)
            {
                scores[grade.id] = grade.score;
                if (grade.comment != "")
                    comments[grade.id] = grade.comment;
            }
        wentWellField.SetValueWithoutNotify(record?.wentWell ?? "");
        toImproveField.SetValueWithoutNotify(record?.toImprove ?? "");
        foreach (var pair in observationToggles)
            pair.Value.SetValueWithoutNotify(record != null && record.observations.Contains(pair.Key));

        DrawKeywords();
        DrawQuestions();
        DrawRubric();
        PlayVideo(submission.VideoPath);
        unsaved = false;
        ShowStatus(record != null ? "Saved evaluation loaded (graded " + record.gradedAt + ")." : "", true);
    }

    private void DrawKeywords()
    {
        keywordsBox.Clear();
        if (submission.Keywords.Count == 0)
            keywordsBox.Add(UI.Label("No keyword was detected for this submission.", "eg-keywords-empty"));
        foreach (var keyword in submission.Keywords)
            keywordsBox.Add(UI.Label(keyword.Key + "  +" + keyword.Value, "eg-keyword"));
    }

    // Each question with its time in the video (click = play from there), the recognized answer and the repeats.
    private void DrawQuestions()
    {
        questionsBox.Clear();
        questionsBox.Add(UI.Label("Questions in the video", "eg-side-title"));
        S_DetailsEntrevue details = submission.Details;
        if (details == null || details.Questions.Count == 0)
        {
            questionsBox.Add(UI.Label("No question timeline for this submission.", "eg-keywords-empty"));
            return;
        }

        string summary = "Duration " + FormatTime(details.DureeSecondes) + "  ·  " + UI.Count(details.Questions.Count, "question");
        if (details.NbTentatives > 1)
            summary += "  ·  attempt " + details.NbTentatives;
        questionsBox.Add(UI.Label(summary, "eg-questions-summary"));

        foreach (S_QuestionPosee q in details.Questions)
        {
            VisualElement row = UI.Box("eg-question-row");
            Button time = UI.Button(FormatTime(q.SecondeDebut), () => JumpTo(q.SecondeDebut), "eg-question-time");
            time.tooltip = "Play the video from this question";
            row.Add(time);
            VisualElement text = UI.Box("eg-question-body");
            text.Add(UI.Label((q.EstSuivi ? "[Follow-up] " : "") + q.Texte, "eg-question-text"));
            if (q.NbRepetitions > 0)
                text.Add(UI.Label("Repeated " + UI.Count(q.NbRepetitions, "time"), "eg-question-tag"));
            text.Add(UI.Label(string.IsNullOrWhiteSpace(q.Reponse) ? "No answer recognized. Listen to the video." : "Recognized answer: " + q.Reponse,
                "eg-question-answer"));
            row.Add(text);
            questionsBox.Add(row);
        }
    }

    // ---------------- Grid ----------------

    private void DrawRubric()
    {
        rubricBox.Clear();
        for (int s = 0; s < rubric.sections.Count; s++)
        {
            EvaluationRubric.Section section = rubric.sections[s];
            VisualElement box = UI.Box("eg-section");
            box.EnableInClassList("eg-section--first", s == 0);
            VisualElement head = UI.Box("eg-section-head");
            head.Add(UI.Label((s + 1) + ". " + section.title, "eg-section-title"));
            int sectionTotal = 0;
            section.criteria.ForEach(c => sectionTotal += scores.TryGetValue(c.id, out int score) ? score : 0);
            head.Add(UI.Label(sectionTotal + " / " + rubric.SectionMax(section), "eg-section-total"));
            box.Add(head);
            foreach (EvaluationRubric.Criterion criterion in section.criteria)
                box.Add(CriterionRow(criterion));
            rubricBox.Add(box);
        }

        int total = 0;
        foreach (int score in scores.Values)
            total += score;
        totalLabel.text = total + " / " + rubric.MaxTotal;
        guideLabel.text = scores.Count == 0 ? "Not graded yet"
            : scores.Count < rubric.CriterionCount ? scores.Count + " of " + rubric.CriterionCount + " criteria scored"
            : rubric.GuideText(total);
    }

    private VisualElement CriterionRow(EvaluationRubric.Criterion criterion)
    {
        VisualElement box = UI.Box("eg-criterion");
        VisualElement row = UI.Box("eg-criterion-row");
        row.Add(UI.Label(criterion.name, "eg-criterion-name"));

        bool scored = scores.TryGetValue(criterion.id, out int current);
        VisualElement buttons = UI.Box("eg-scores");
        for (int score = rubric.maxScore; score >= rubric.minScore; score--)
        {
            int value = score;
            Button button = UI.Button(value.ToString(), () =>
            {
                scores[criterion.id] = value;
                MarkUnsaved();
                DrawRubric();
            }, "eg-score");
            button.tooltip = rubric.LevelLabel(value) + ": " + rubric.LevelDescriptor(criterion, value);
            button.EnableInClassList("eg-score--on", scored && current == value);
            buttons.Add(button);
        }
        row.Add(buttons);
        box.Add(row);

        Label description = UI.Label(scored
            ? "<b>" + rubric.LevelLabel(current) + "</b> — " + rubric.LevelDescriptor(criterion, current)
            : "Choose a score from " + rubric.maxScore + " (excellent) to " + rubric.minScore + ".", "eg-desc");
        description.enableRichText = true;
        box.Add(description);

        // Optional comment on the criterion
        if (openComments.Contains(criterion.id) || comments.ContainsKey(criterion.id))
        {
            TextField comment = new TextField { multiline = true };
            comment.AddToClassList("eg-input");
            comment.AddToClassList("eg-input--comment");
            comment.SetValueWithoutNotify(comments.TryGetValue(criterion.id, out string text) ? text : "");
            comment.RegisterValueChangedCallback(e =>
            {
                comments[criterion.id] = e.newValue;
                MarkUnsaved();
            });
            box.Add(comment);
        }
        else
            box.Add(UI.Button("+ Add a comment", () =>
            {
                openComments.Add(criterion.id);
                DrawRubric();
            }, "eg-add-comment"));
        return box;
    }

    private void MarkUnsaved()
    {
        if (submission == null)
            return;
        unsaved = true;
        ShowStatus("Unsaved changes", null);
    }

    // ---------------- Save, PDF, leaving ----------------

    private bool Save()
    {
        if (submission == null)
            return false;
        var observed = new List<string>();
        foreach (var pair in observationToggles)
            if (pair.Value.value)
                observed.Add(pair.Key);

        string error = service.Save(submission.EvaluationId, rubric, scores, comments, wentWellField.value, toImproveField.value, observed);
        if (error != null)
        {
            ShowStatus(error, false);
            return false;
        }
        submission = service.Load(submission.EvaluationId); // the PDF always uses what is saved
        unsaved = false;
        ShowStatus("Evaluation saved · " + submission.Record.total + " / " + rubric.MaxTotal, true);
        GetComponent<DashboardController>().RefreshDashboardStats();
        return true;
    }

    private void ExportPdf()
    {
        if (submission?.Record == null || unsaved)
        {
            ShowStatus("Save the evaluation before exporting the PDF.", false);
            return;
        }
        string path = SFB.StandaloneFileBrowser.SaveFilePanel("Export the evaluation as PDF",
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), EvaluationPdfReport.SuggestedFileName(submission), "pdf");
        if (string.IsNullOrWhiteSpace(path))
            return;
        try
        {
            File.WriteAllBytes(path, EvaluationPdfReport.Build(submission, rubric, submission.Record));
            ShowStatus("PDF saved: " + path, true);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            ShowStatus("The PDF could not be saved there. Choose another folder.", false);
        }
    }

    private void BackToList()
    {
        videoPlayer.Stop();
        NavigationController navigation = GetComponent<NavigationController>();
        navigation.ShowEvaluationStudentsList(navigation.CurrentEvaluationLevelName);
        GetComponent<EvaluationController>().RefreshCurrentLevel();
    }

    // With unsaved changes: Stay / Discard / Save, then "leave" if the teacher goes on.
    private void AskBeforeLeaving(Action leave)
    {
        if (!unsaved)
        {
            leave();
            return;
        }
        dialogLayer.Clear();
        VisualElement dialog = UI.Box("eg-dialog");
        dialog.Add(UI.Label("Unsaved changes", "eg-dialog-title"));
        dialog.Add(UI.Label("This evaluation has changes that are not saved yet.", "eg-dialog-text"));
        VisualElement actions = UI.Box("eg-dialog-actions");
        actions.Add(UI.Button("Stay", HideDialog, "eg-btn"));
        actions.Add(UI.Button("Discard", () => { HideDialog(); unsaved = false; leave(); }, "eg-btn"));
        actions.Add(UI.Button("Save", () => { HideDialog(); if (Save()) leave(); }, "eg-btn", "eg-btn--primary"));
        dialog.Add(actions);
        dialogLayer.Add(dialog);
        UI.Show(dialogLayer, true);
        dialogLayer.BringToFront();
    }

    private void HideDialog()
    {
        dialogLayer.Clear();
        UI.Show(dialogLayer, false);
    }

    private void ShowStatus(string message, bool? success)
    {
        statusLabel.text = message;
        statusLabel.EnableInClassList("eg-status--ok", success == true);
        statusLabel.EnableInClassList("eg-status--error", success == false);
    }

    // ---------------- Video ----------------

    // One VideoPlayer for the screen, drawing into a 1280x720 texture shown as the background of eval-video-screen.
    private void CreateVideoPlayer()
    {
        RenderTexture texture = new RenderTexture(1280, 720, 0);
        videoScreen.style.backgroundImage = Background.FromRenderTexture(texture);
        GameObject holder = new GameObject("EvaluationVideoPlayer");
        holder.transform.SetParent(transform, false);
        videoPlayer = holder.AddComponent<VideoPlayer>();
        videoPlayer.playOnAwake = false;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.targetTexture = texture;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        videoPlayer.SetTargetAudioSource(0, holder.AddComponent<AudioSource>());
        videoPlayer.prepareCompleted += p => ShowVideoMessage(null);
        videoPlayer.errorReceived += (p, message) => ShowVideoMessage("This recording could not be played.");
    }

    private void PlayVideo(string path)
    {
        videoPlayer.Stop();
        if (!File.Exists(path))
        {
            ShowVideoMessage("No interview recording is available for this submission.");
            return;
        }
        ShowVideoMessage("Preparing the interview recording…");
        videoPlayer.url = new Uri(path).AbsoluteUri;
        videoPlayer.Prepare();
    }

    private void ShowVideoMessage(string message)
    {
        videoMessage.text = message ?? "";
        UI.Show(videoMessage, message != null);
        playButton.SetEnabled(message == null);
        pauseButton.SetEnabled(message == null);
    }

    private void JumpTo(float seconds)
    {
        if (!videoPlayer.isPrepared)
            return;
        videoPlayer.time = Mathf.Min(seconds, (float)videoPlayer.length - 0.1f);
        videoPlayer.Play();
    }

    private void ToggleLargeVideo()
    {
        bool large = !grid.ClassListContains("eg-grid--theater");
        grid.EnableInClassList("eg-grid--theater", large);
        theaterButton.text = large ? "Side by side" : "Large video";
    }

    private void Update()
    {
        if (videoPlayer == null || !videoPlayer.isPrepared || videoPlayer.length <= 0)
            return;
        videoProgress.value = (float)(videoPlayer.time / videoPlayer.length) * 100f;
        videoTime.text = FormatTime((float)videoPlayer.time) + " / " + FormatTime((float)videoPlayer.length);
    }

    private static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, (int)seconds);
        return total / 60 + ":" + (total % 60).ToString("00");
    }
}

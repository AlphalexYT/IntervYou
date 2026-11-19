using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using SFB;

/// <summary>
/// Import of student submissions in three steps:
///   1. Choose the Teams assignment folder (sub-folders included).
///   2. Review: every ZIP is analysed without writing anything (student, level, questionnaire, status).
///      The teacher keeps or skips files, decides whether an already imported (ungraded) submission is replaced,
///      and picks, per level, the group of students who have no group yet.
///   3. Import with progress, then a clear summary (counts and the reason for every file not imported).
/// The rules stay in EvaluationService (no questionnaire created automatically, graded submissions never replaced).
/// </summary>
public class ImportSubmissionsController : MonoBehaviour
{
    private enum Stage { Choose, Scanning, Review, Importing, Done }

    private VisualElement rootVisualElement;
    private VisualElement stepsBar;
    private VisualElement body;
    private VisualElement foot;
    private ScrollView scroll;

    private EvaluationService evaluationService;
    private StudentGroupService groupService;
    private Stage stage = Stage.Choose;
    private string selectedFolder;
    private string errorMessage;
    private List<ImportCandidate> candidates = new List<ImportCandidate>();
    private readonly Dictionary<int, int> groupByLevel = new Dictionary<int, int>();
    private readonly Dictionary<int, List<StudentGroup>> groupsByLevel = new Dictionary<int, List<StudentGroup>>();
    private readonly HashSet<int> groupsUnavailable = new HashSet<int>();   // levels whose groups could not be read
    private int creatingGroupForLevel;                 // level whose "New group" form is open (0 = none)
    private string newGroupError;
    private Task<List<ImportCandidate>> scanTask;
    private Task<ImportBatchResult> importTask;
    private ImportBatchResult lastResult;
    private int progressDone;
    private int progressTotal;
    private int renderedProgress = -1;
    private Stage renderedStage = (Stage)(-1);

    /// <summary>Chooses the folder (default: the system folder picker). Returns null when cancelled.</summary>
    internal Func<string> ChooseFolder = () =>
    {
        string start = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string[] paths = StandaloneFileBrowser.OpenFolderPanel("Select the Teams assignment folder", Directory.Exists(start) ? start : string.Empty, false);
        return paths != null && paths.Length > 0 && !string.IsNullOrWhiteSpace(paths[0]) ? paths[0] : null;
    };

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;
        rootVisualElement = root;
        evaluationService = new EvaluationService();
        groupService = new StudentGroupService();

        VisualElement page = root.Q<VisualElement>("import-submissions-page");
        VisualElement scope = page ?? root;
        TemplateContainer template = page?.Q<TemplateContainer>();
        if (template != null)
        {
            template.style.flexGrow = 1;
            template.style.minHeight = 0;
        }
        stepsBar = scope.Q<VisualElement>("imp-steps");
        body = scope.Q<VisualElement>("imp-body");
        foot = scope.Q<VisualElement>("imp-foot");
        scroll = scope.Q<ScrollView>("imp-scroll");
        if (body == null)
            Debug.LogError("[IMPORT UI] The import view is incomplete (imp-body missing).");
        ResetToChoose();
    }

    /// <summary>Called when the Import page is opened: a finished import starts over at step 1.</summary>
    public void OnPageShown()
    {
        if (stage == Stage.Done)
            ResetToChoose();
    }

    /// <summary>Back to the first step.</summary>
    public void ResetToChoose()
    {
        if (stage == Stage.Scanning || stage == Stage.Importing)
            return;
        stage = Stage.Choose;
        selectedFolder = null;
        errorMessage = null;
        candidates = new List<ImportCandidate>();
        groupByLevel.Clear();
        creatingGroupForLevel = 0;
        newGroupError = null;
        lastResult = null;
        Render();
    }

    private void Update()
    {
        if (scanTask != null && scanTask.IsCompleted)
        {
            Task<List<ImportCandidate>> done = scanTask;
            scanTask = null;
            if (done.IsFaulted || done.Result == null)
            {
                Exception error = done.Exception?.GetBaseException();
                Debug.LogError("[IMPORT] Scan failed: " + error);
                errorMessage = "The folder could not be read: " + (error != null ? error.Message : "unknown error") + ".";
                stage = Stage.Choose;
            }
            else
            {
                candidates = done.Result;
                LoadGroups();
                stage = Stage.Review;
            }
            Render();
        }

        if (importTask != null)
        {
            if (importTask.IsCompleted)
            {
                Task<ImportBatchResult> done = importTask;
                importTask = null;
                if (done.IsFaulted || done.Result == null)
                {
                    Exception error = done.Exception?.GetBaseException();
                    Debug.LogError("[IMPORT] Import failed: " + error);
                    lastResult = new ImportBatchResult();
                    lastResult.Failures.Add(new ImportFileIssue { FilePath = selectedFolder, Exception = error ?? new Exception("Unknown error.") });
                }
                else
                {
                    lastResult = done.Result;
                    LogIssues(lastResult);
                }
                stage = Stage.Done;
                GetComponent<DashboardController>()?.RefreshDashboardStats();
                Render();
            }
            else if (Volatile.Read(ref progressDone) != renderedProgress)
            {
                Render();
            }
        }
    }

    // ---------------- Actions ----------------

    private void ChooseAndScan()
    {
        if (stage == Stage.Scanning || stage == Stage.Importing)
            return;
        string folder;
        try
        {
            folder = ChooseFolder?.Invoke();
        }
        catch (Exception exception)
        {
            Debug.LogError("[IMPORT] Folder picker failed: " + exception);
            errorMessage = "The folder picker could not be opened.";
            Render();
            return;
        }
        if (string.IsNullOrWhiteSpace(folder))
            return;

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
        {
            errorMessage = "Sign in again before importing submissions.";
            Render();
            return;
        }

        selectedFolder = folder;
        errorMessage = null;
        stage = Stage.Scanning;
        Render();
        EvaluationService service = evaluationService;
        scanTask = Task.Run(() => service.ScanFolder(folder, teacherId));
    }

    private void StartImport()
    {
        int count = CountWillBeImported();
        if (stage != Stage.Review || count == 0)
            return;
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
        {
            errorMessage = "Sign in again before importing submissions.";
            Render();
            return;
        }

        stage = Stage.Importing;
        progressDone = 0;
        progressTotal = count;
        renderedProgress = -1;
        Render();
        List<ImportCandidate> work = new List<ImportCandidate>(candidates);
        Dictionary<int, int> groups = new Dictionary<int, int>(groupByLevel);
        EvaluationService service = evaluationService;
        importTask = Task.Run(() => service.ImportCandidates(work, teacherId, groups,
            (done, total) => Volatile.Write(ref progressDone, done)));
    }

    private void LoadGroups()
    {
        groupsByLevel.Clear();
        groupByLevel.Clear();
        groupsUnavailable.Clear();
        foreach (ImportCandidate candidate in candidates)
        {
            if (candidate.Status == ImportCandidateStatus.Error || candidate.LevelId <= 0 || groupsByLevel.ContainsKey(candidate.LevelId))
                continue;
            try
            {
                groupsByLevel[candidate.LevelId] = groupService.GetGroups(candidate.LevelId);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[IMPORT] Groups unavailable for level " + candidate.LevelId + ": " + exception.Message);
                groupsByLevel[candidate.LevelId] = new List<StudentGroup>();
                groupsUnavailable.Add(candidate.LevelId);
            }
        }
    }

    // ---------------- Rendering ----------------

    private void Render()
    {
        if (body == null)
            return;
        RenderSteps();
        body.Clear();
        foot?.Clear();
        if (foot != null)
            foot.style.display = DisplayStyle.None;

        // Back to the top only when the step changes (not when a row is ticked).
        if (stage != renderedStage && scroll != null)
            scroll.scrollOffset = Vector2.zero;
        renderedStage = stage;

        switch (stage)
        {
            case Stage.Choose: RenderChoose(); break;
            case Stage.Scanning: RenderScanning(); break;
            case Stage.Review: RenderReview(); break;
            case Stage.Importing: RenderImporting(); break;
            case Stage.Done: RenderDone(); break;
        }
    }

    private void RenderSteps()
    {
        if (stepsBar == null)
            return;
        stepsBar.Clear();
        string[] names = { "Choose", "Review", "Import" };
        int current = stage == Stage.Choose || stage == Stage.Scanning ? 0 : stage == Stage.Review ? 1 : 2;
        bool finished = stage == Stage.Done;
        for (int i = 0; i < names.Length; i++)
        {
            bool done = i < current || (finished && i == current);
            VisualElement step = new VisualElement();
            step.AddToClassList("imp-step");
            if (done) step.AddToClassList("imp-step--done");
            else if (i == current) step.AddToClassList("imp-step--on");
            Label number = new Label(done ? "✓" : (i + 1).ToString());
            number.AddToClassList("imp-step-num");
            step.Add(number);
            Label label = new Label(names[i]);
            label.AddToClassList("imp-step-label");
            step.Add(label);
            stepsBar.Add(step);
        }
    }

    private void RenderChoose()
    {
        AddTitle("Choose the Teams assignment folder");
        AddHint("Interv_You looks for the students' ZIP files in the folder and its sub-folders. Nothing is imported until you confirm.");
        VisualElement drop = new VisualElement();
        drop.AddToClassList("imp-drop");
        Label title = new Label("Teams assignment folder");
        title.AddToClassList("imp-drop-title");
        drop.Add(title);
        Label text = new Label("One ZIP per student, as exported by Interv_You (student information + interview video).");
        text.AddToClassList("imp-drop-text");
        drop.Add(text);
        drop.Add(Btn("Choose a folder", "imp-choose", true, ChooseAndScan));
        body.Add(drop);
        if (!string.IsNullOrEmpty(errorMessage))
        {
            Label error = new Label(errorMessage) { name = "imp-error" };
            error.AddToClassList("imp-status-error");
            body.Add(error);
        }
    }

    private void RenderScanning()
    {
        AddTitle("Reading the folder…");
        AddHint(selectedFolder);
    }

    private void RenderReview()
    {
        int willImport = CountWillBeImported();
        int newStudents = 0, skipped = 0, errors = 0;
        foreach (ImportCandidate candidate in candidates)
        {
            if (candidate.Status == ImportCandidateStatus.Error) errors++;
            else if (!candidate.WillBeImported) skipped++;
            else if (candidate.IsNewStudent) newStudents++;
        }

        AddTitle("Review before importing");
        AddHint(selectedFolder + "  ·  " + candidates.Count + (candidates.Count == 1 ? " file found" : " files found") +
                ". Check the list, then import.");

        if (candidates.Count == 0)
        {
            Label none = new Label("No ZIP file was found in this folder or its sub-folders.") { name = "imp-empty" };
            none.AddToClassList("imp-status-error");
            body.Add(none);
        }
        else
        {
            VisualElement tiles = new VisualElement();
            tiles.AddToClassList("imp-tiles");
            tiles.Add(Tile(willImport.ToString(), "Will be imported", "imp-tile--ok", "imp-count-import"));
            tiles.Add(Tile(newStudents.ToString(), "New students", null, "imp-count-new"));
            tiles.Add(Tile(skipped.ToString(), "Skipped", "imp-tile--warn", "imp-count-skip"));
            tiles.Add(Tile(errors.ToString(), "Can't be imported", "imp-tile--err", "imp-count-error"));
            body.Add(tiles);
            RenderGroupChoices();
            RenderTable();
        }

        foot.style.display = DisplayStyle.Flex;
        foot.Add(Btn("Choose another folder", "imp-back", false, ResetToChoose));
        Button import = Btn("Import " + willImport + (willImport == 1 ? " submission" : " submissions"), "imp-import", willImport > 0, StartImport);
        if (willImport == 0)
            import.AddToClassList("imp-btn--off");
        foot.Add(import);
    }

    private void RenderGroupChoices()
    {
        // Les étudiants choisissent leur groupe eux-mêmes : cette section n'apparaît que pour les fichiers
        // qui seront importés SANS groupe (étudiant sans choix, fichier d'une ancienne version) et dont
        // l'étudiant n'a pas encore de groupe. Sinon l'enseignant n'a rien à faire.
        List<int> levels = new List<int>();
        int withoutGroup = 0;
        foreach (ImportCandidate candidate in candidates)
        {
            if (!candidate.WillBeImported || candidate.LevelId <= 0 || candidate.ChosenGroupId > 0
                || !string.IsNullOrEmpty(candidate.CurrentGroupName))
                continue;
            withoutGroup++;
            if (!levels.Contains(candidate.LevelId))
                levels.Add(candidate.LevelId);
        }
        if (levels.Count == 0)
            return;

        Label title = new Label(withoutGroup == 1
            ? "1 student did not choose a group"
            : withoutGroup + " students did not choose a group");
        title.AddToClassList("imp-section-title");
        body.Add(title);
        Label hint = new Label("Their file has no group (older version of the app, or the exam was exported before the groups existed). "
            + "Choose a group for them, or leave \"No group\" and place them later.");
        hint.AddToClassList("imp-group-note");
        body.Add(hint);
        foreach (int levelId in levels)
        {
            ImportCandidate sample = candidates.Find(c => c.LevelId == levelId);
            List<StudentGroup> groups = groupsByLevel.TryGetValue(levelId, out List<StudentGroup> found) ? found : new List<StudentGroup>();
            VisualElement row = new VisualElement();
            row.AddToClassList("imp-level");
            Label name = new Label(sample.LevelName);
            name.AddToClassList("imp-level-name");
            row.Add(name);
            int level = levelId;
            if (creatingGroupForLevel == levelId)
            {
                // Inline form: the group is created only when the teacher clicks "Create group".
                TextField field = new TextField { name = "imp-new-group-field-" + levelId, maxLength = StudentGroupService.MaxNameLength };
                field.AddToClassList("imp-input");
                field.textEdition.placeholder = "Group 1 – Monday";
                row.Add(field);
                row.Add(Btn("Create group", "imp-new-group-create-" + levelId, true, () => CreateGroupForLevel(level, field.value)));
                row.Add(Btn("Cancel", "imp-new-group-cancel-" + levelId, false, () =>
                {
                    creatingGroupForLevel = 0;
                    newGroupError = null;
                    Render();
                }));
                if (!string.IsNullOrEmpty(newGroupError))
                {
                    Label error = new Label(newGroupError) { name = "imp-new-group-error" };
                    error.AddToClassList("imp-level-error");
                    row.Add(error);
                }
                field.schedule.Execute(() => field.Focus()).ExecuteLater(30);
            }
            else if (groups.Count == 0)
            {
                Label none = new Label(groupsUnavailable.Contains(levelId)
                    ? "The groups of this level could not be loaded. You can still import, and place the students in a group later."
                    : "No group in this level yet.");
                none.EnableInClassList("imp-level-error", groupsUnavailable.Contains(levelId));
                none.AddToClassList("imp-level-text");
                row.Add(none);
                row.Add(Btn("+ New group", "imp-new-group-" + levelId, false, () =>
                {
                    creatingGroupForLevel = level;
                    newGroupError = null;
                    Render();
                }));
            }
            else
            {
                Label text = new Label("Put them in");
                text.AddToClassList("imp-level-text");
                row.Add(text);
                List<string> choices = new List<string> { "No group" };
                int index = 0;
                for (int i = 0; i < groups.Count; i++)
                {
                    choices.Add(groups[i].Name);
                    if (groupByLevel.TryGetValue(levelId, out int chosen) && chosen == groups[i].Id)
                        index = i + 1;
                }
                DropdownField dropdown = new DropdownField(choices, index) { name = "imp-group-level-" + levelId };
                dropdown.AddToClassList("imp-dropdown");
                dropdown.RegisterValueChangedCallback(evt =>
                {
                    if (dropdown.index <= 0) groupByLevel.Remove(level);
                    else groupByLevel[level] = groups[dropdown.index - 1].Id;
                });
                row.Add(dropdown);
                row.Add(Btn("+ New group", "imp-new-group-" + levelId, false, () =>
                {
                    creatingGroupForLevel = level;
                    newGroupError = null;
                    Render();
                }));
            }
            body.Add(row);
        }
    }

    // Creates the group right away (explicit teacher action) and selects it for this level.
    private void CreateGroupForLevel(int levelId, string name)
    {
        GroupEditResult result = groupService.CreateGroup(levelId, name);
        if (!result.Success)
        {
            newGroupError = result.Error;
            Render();
            return;
        }
        try
        {
            groupsByLevel[levelId] = groupService.GetGroups(levelId);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[IMPORT] Groups unavailable for level " + levelId + ": " + exception.Message);
        }
        groupByLevel[levelId] = result.GroupId;
        creatingGroupForLevel = 0;
        newGroupError = null;
        Render();
    }

    private void RenderTable()
    {
        VisualElement table = new VisualElement();
        table.AddToClassList("imp-table");
        VisualElement head = new VisualElement();
        head.AddToClassList("imp-row");
        head.AddToClassList("imp-row--head");
        head.Add(HeadCell("", "imp-col-check"));
        head.Add(HeadCell("Student", "imp-col-student"));
        head.Add(HeadCell("Level · questionnaire", "imp-col-level"));
        head.Add(HeadCell("Submitted", "imp-col-date"));
        head.Add(HeadCell("Status", "imp-col-status"));
        table.Add(head);

        for (int i = 0; i < candidates.Count; i++)
        {
            ImportCandidate candidate = candidates[i];
            VisualElement row = new VisualElement { name = "imp-row-" + i };
            row.AddToClassList("imp-row");

            VisualElement check = new VisualElement();
            check.AddToClassList("imp-col-check");
            if (candidate.Status != ImportCandidateStatus.Error)
            {
                Toggle include = new Toggle { name = "imp-include-" + i, value = candidate.Include };
                include.AddToClassList("imp-toggle");
                include.RegisterValueChangedCallback(evt => { candidate.Include = evt.newValue; Render(); });
                check.Add(include);
            }
            row.Add(check);

            VisualElement student = new VisualElement();
            student.AddToClassList("imp-col-student");
            if (!string.IsNullOrEmpty(candidate.Email))
            {
                student.Add(Cell(string.IsNullOrEmpty(candidate.FullName) ? candidate.Email : candidate.FullName, true));
                student.Add(Sub(candidate.Email + (string.IsNullOrEmpty(candidate.CurrentGroupName) ? string.Empty : "  ·  " + candidate.CurrentGroupName)));
                // Groupe choisi par l'étudiant dans son parcours
                if (candidate.ChosenGroupConflict)
                {
                    Label conflict = new Label("Chose \"" + candidate.ChosenGroupName + "\" · currently in \"" + candidate.CurrentGroupName + "\"") { name = "imp-group-conflict-" + i };
                    conflict.AddToClassList("imp-group-note");
                    conflict.AddToClassList("imp-group-note--warn");
                    student.Add(conflict);
                    if (candidate.WillBeImported)   // seulement si la remise sera vraiment importée
                    {
                        Toggle move = new Toggle { name = "imp-move-group-" + i, text = "Move to " + candidate.ChosenGroupName, value = candidate.MoveToChosenGroup };
                        move.AddToClassList("imp-toggle");
                        move.AddToClassList("imp-replace");
                        move.RegisterValueChangedCallback(evt => candidate.MoveToChosenGroup = evt.newValue);
                        student.Add(move);
                    }
                }
                else if (candidate.ChosenGroupId > 0)
                {
                    Label chosen = new Label(string.IsNullOrEmpty(candidate.CurrentGroupName)
                        ? "Will join \"" + candidate.ChosenGroupName + "\" (chosen by the student)"
                        : "Group chosen by the student: " + candidate.ChosenGroupName)
                    { name = "imp-group-chosen-" + i };
                    chosen.AddToClassList("imp-group-note");
                    student.Add(chosen);
                }
                else if (candidate.ChosenGroupMissing)
                {
                    Label missing = new Label("Chose \"" + candidate.ChosenGroupName + "\", which no longer exists in this level") { name = "imp-group-missing-" + i };
                    missing.AddToClassList("imp-group-note");
                    missing.AddToClassList("imp-group-note--warn");
                    student.Add(missing);
                }
            }
            else
            {
                student.Add(Cell(candidate.DisplayName, false));
            }
            row.Add(student);

            VisualElement level = new VisualElement();
            level.AddToClassList("imp-col-level");
            if (!string.IsNullOrEmpty(candidate.LevelName))
            {
                level.Add(Cell(candidate.LevelName, false));
                level.Add(Sub(candidate.QuestionnaireTitle));
            }
            else
            {
                level.Add(Cell("—", false));
            }
            row.Add(level);

            VisualElement date = new VisualElement();
            date.AddToClassList("imp-col-date");
            date.Add(Cell(string.IsNullOrWhiteSpace(candidate.SubmittedAt) ? "—" : candidate.SubmittedAt, false));
            row.Add(date);

            VisualElement status = new VisualElement();
            status.AddToClassList("imp-col-status");
            StatusOf(candidate, out string text, out string kind);
            Label pill = new Label(text) { name = "imp-status-" + i };
            pill.AddToClassList("imp-pill");
            pill.AddToClassList(kind);
            status.Add(pill);
            if (candidate.Status == ImportCandidateStatus.Error)
                status.Add(Sub(candidate.Error));
            if (candidate.Status == ImportCandidateStatus.PendingDuplicate && candidate.Include)
            {
                // Box first, then the text (Toggle.text), so the box is never pushed against the right edge.
                Toggle replace = new Toggle { name = "imp-replace-" + i, text = "Replace the ungraded submission already imported", value = candidate.ReplacePending };
                replace.AddToClassList("imp-toggle");
                replace.AddToClassList("imp-replace");
                replace.RegisterValueChangedCallback(evt => { candidate.ReplacePending = evt.newValue; Render(); });
                status.Add(replace);
            }
            if (candidate.HasGradedSubmission && candidate.Status != ImportCandidateStatus.Error)
                status.Add(Sub("This student already has a graded submission. It stays as it is."));
            row.Add(status);
            table.Add(row);
        }
        body.Add(table);
    }

    private static void StatusOf(ImportCandidate candidate, out string text, out string kind)
    {
        if (candidate.Status == ImportCandidateStatus.Error) { text = "Can't be imported"; kind = "imp-pill--err"; return; }
        if (!candidate.Include) { text = "Skipped"; kind = "imp-pill--info"; return; }
        if (candidate.Status == ImportCandidateStatus.PendingDuplicate)
        {
            text = candidate.ReplacePending ? "Replaces the ungraded submission" : "Skipped (already imported)";
            kind = candidate.ReplacePending ? "imp-pill--warn" : "imp-pill--info";
            return;
        }
        text = candidate.HasGradedSubmission ? "New submission" : candidate.IsNewStudent ? "Ready · new student" : "Ready";
        kind = "imp-pill--ok";
    }

    private void RenderImporting()
    {
        int done = Volatile.Read(ref progressDone);
        renderedProgress = done;
        AddTitle("Importing…");
        AddHint("Copying the videos and saving the submissions. Keep the app open.");
        VisualElement bar = new VisualElement();
        bar.AddToClassList("imp-progress");
        VisualElement fill = new VisualElement();
        fill.AddToClassList("imp-progress-fill");
        fill.style.width = Length.Percent(progressTotal > 0 ? 100f * done / progressTotal : 0f);
        bar.Add(fill);
        body.Add(bar);
        AddHint(done + " of " + progressTotal);
    }

    private void RenderDone()
    {
        ImportBatchResult result = lastResult ?? new ImportBatchResult();
        List<string> problems = new List<string>();
        foreach (ImportCandidate candidate in candidates)
            if (candidate.Status == ImportCandidateStatus.Error)
                problems.Add(candidate.DisplayName + " — " + candidate.Error);
        foreach (ImportFileIssue issue in result.Failures)
            problems.Add((string.IsNullOrEmpty(issue.FilePath) ? "Import" : Path.GetFileName(issue.FilePath)) + " — " +
                         (issue.Exception != null ? issue.Exception.Message : "Unknown error."));

        AddTitle(result.Failures.Count == 0 ? "Import complete" : "Import finished with problems");
        AddHint(selectedFolder);
        VisualElement tiles = new VisualElement();
        tiles.AddToClassList("imp-tiles");
        tiles.Add(Tile(result.ImportedCount.ToString(), "Submissions imported", "imp-tile--ok", "imp-done-imported"));
        tiles.Add(Tile(result.CreatedStudentsCount.ToString(), "New students registered", null, "imp-done-new"));
        tiles.Add(Tile(result.GroupAssignedCount.ToString(), "Placed in a group", null, "imp-done-grouped"));
        if (result.GroupMovedCount > 0)
            tiles.Add(Tile(result.GroupMovedCount.ToString(), "Moved to the group they chose", null, "imp-done-moved"));
        tiles.Add(Tile(result.ReplacedSubmissionCount.ToString(), "Ungraded replaced", "imp-tile--warn", "imp-done-replaced"));
        tiles.Add(Tile(result.SkippedDuplicateCount.ToString(), "Skipped", "imp-tile--warn", "imp-done-skipped"));
        tiles.Add(Tile(problems.Count.ToString(), "Not imported", "imp-tile--err", "imp-done-errors"));
        body.Add(tiles);

        if (problems.Count > 0)
        {
            VisualElement box = new VisualElement { name = "imp-problems" };
            box.AddToClassList("imp-errors");
            Label title = new Label("Not imported");
            title.AddToClassList("imp-errors-title");
            box.Add(title);
            foreach (string problem in problems)
            {
                Label line = new Label(problem);
                line.AddToClassList("imp-error-line");
                box.Add(line);
            }
            body.Add(box);
        }

        foot.style.display = DisplayStyle.Flex;
        foot.Add(Btn("Import another folder", "imp-again", false, ResetToChoose));
        foot.Add(Btn("Go to Evaluations", "imp-to-evaluations", true, () => GetComponent<NavigationController>()?.ShowEvaluationsPage()));
    }

    // ---------------- Helpers ----------------

    private int CountWillBeImported()
    {
        int count = 0;
        foreach (ImportCandidate candidate in candidates)
            if (candidate.WillBeImported)
                count++;
        return count;
    }

    private void AddTitle(string text)
    {
        Label label = new Label(text) { name = "imp-title" };
        label.AddToClassList("imp-title");
        body.Add(label);
    }

    private void AddHint(string text)
    {
        Label label = new Label(text ?? string.Empty);
        label.AddToClassList("imp-hint");
        body.Add(label);
    }

    private static VisualElement Tile(string value, string caption, string kind, string name)
    {
        VisualElement tile = new VisualElement { name = name };
        tile.AddToClassList("imp-tile");
        if (!string.IsNullOrEmpty(kind))
            tile.AddToClassList(kind);
        Label number = new Label(value);
        number.AddToClassList("imp-tile-value");
        tile.Add(number);
        Label label = new Label(caption);
        label.AddToClassList("imp-tile-label");
        tile.Add(label);
        return tile;
    }

    private static Label HeadCell(string text, string column)
    {
        Label label = new Label(text);
        label.AddToClassList("imp-head-text");
        label.AddToClassList(column);
        return label;
    }

    private static Label Cell(string text, bool strong)
    {
        Label label = new Label(text ?? string.Empty);
        label.AddToClassList("imp-cell");
        if (strong)
            label.AddToClassList("imp-cell--strong");
        return label;
    }

    private static Label Sub(string text)
    {
        Label label = new Label(text ?? string.Empty);
        label.AddToClassList("imp-sub");
        return label;
    }

    private static Button Btn(string text, string name, bool primary, Action onClick)
    {
        Button button = new Button(onClick) { text = text, name = name };
        button.AddToClassList("imp-btn");
        if (primary)
            button.AddToClassList("imp-btn--primary");
        return button;
    }

    private static void LogIssues(ImportBatchResult result)
    {
        foreach (ImportFileIssue issue in result.Failures)
            if (issue?.Exception != null)
                Debug.LogError("[IMPORT] " + issue.FilePath + ": " + issue.Exception);
        foreach (ImportFileIssue warning in result.Warnings)
            if (warning?.Exception != null)
                Debug.LogWarning("[IMPORT] " + warning.FilePath + ": " + warning.Exception.Message);
    }
}
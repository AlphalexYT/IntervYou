using System;
using System.Collections.Generic;
using System.IO;
using SFB;
using UnityEngine;
using UnityEngine.UIElements;

// "Import submissions" page (ImportSubmissionsView.uxml), in 3 steps:
//   1. Choose the Teams assignment folder (sub-folders included).
//   2. Review: one row per .zip; the teacher can skip files, replace an ungraded submission,
//      and pick a group for students who chose none.
//   3. Import, then a summary. The rules are in ImportService.
public class ImportSubmissionsController : MonoBehaviour
{
    private enum Step { Choose, Review, Done }

    private VisualElement stepsBar, body, foot;
    private ScrollView scroll;
    private readonly ImportService importService = new ImportService();
    private readonly StudentGroupService groupService = new StudentGroupService();

    private Step step;
    private string folder;
    private string error;
    private List<ImportCandidate> candidates = new List<ImportCandidate>();
    private readonly Dictionary<int, int> groupByLevel = new Dictionary<int, int>();
    private ImportResult result;

    public void Initialize(VisualElement root)
    {
        VisualElement page = root.Q("import-submissions-page");
        page.Q<TemplateContainer>().style.flexGrow = 1;
        stepsBar = page.Q("imp-steps");
        body = page.Q("imp-body");
        foot = page.Q("imp-foot");
        scroll = page.Q<ScrollView>("imp-scroll");
        ResetToChoose();
    }

    public void OnPageShown()
    {
        if (step == Step.Done)
            ResetToChoose();
    }

    public void ResetToChoose()
    {
        step = Step.Choose;
        error = null;
        candidates.Clear();
        groupByLevel.Clear();
        Draw();
    }

    // ---------------- Actions ----------------

    private void ChooseFolder()
    {
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string[] chosen = StandaloneFileBrowser.OpenFolderPanel("Select the Teams assignment folder", downloads, false);
        if (chosen.Length == 0 || string.IsNullOrWhiteSpace(chosen[0]))
            return;

        folder = chosen[0];
        ShowWaiting("Reading the folder…");
        // Run on the next frame so the "Reading…" message is visible while the zips are read
        body.schedule.Execute(() =>
        {
            try
            {
                candidates = importService.Scan(folder);
                step = Step.Review;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                error = "The folder could not be read: " + exception.Message;
            }
            Draw();
        });
    }

    private void StartImport()
    {
        ShowWaiting("Importing… Copying the videos and saving the submissions.");
        body.schedule.Execute(() =>
        {
            result = importService.Import(candidates, groupByLevel);
            foreach (ImportCandidate c in candidates)
                if (c.Error != null)
                    result.Problems.Add(c.FileName + " — " + c.Error);
            step = Step.Done;
            GetComponent<DashboardController>().RefreshDashboardStats();
            Draw();
        });
    }

    // ---------------- Drawing ----------------

    private void ShowWaiting(string message)
    {
        body.Clear();
        foot.Clear();
        body.Add(UI.Label(message, "imp-title"));
        body.Add(UI.Label(folder, "imp-hint"));
    }

    private void Draw()
    {
        DrawSteps();
        body.Clear();
        foot.Clear();
        scroll.scrollOffset = Vector2.zero;
        if (step == Step.Choose) DrawChoose();
        else if (step == Step.Review) DrawReview();
        else DrawDone();
        UI.Show(foot, step != Step.Choose);
    }

    private void DrawSteps()
    {
        stepsBar.Clear();
        string[] names = { "Choose", "Review", "Import" };
        for (int i = 0; i < names.Length; i++)
        {
            bool done = i < (int)step || step == Step.Done;
            VisualElement item = UI.Box("imp-step", done ? "imp-step--done" : i == (int)step ? "imp-step--on" : "imp-step");
            item.Add(UI.Label(done ? "✓" : (i + 1).ToString(), "imp-step-num"));
            item.Add(UI.Label(names[i], "imp-step-label"));
            stepsBar.Add(item);
        }
    }

    private void DrawChoose()
    {
        body.Add(UI.Label("Choose the Teams assignment folder", "imp-title"));
        body.Add(UI.Label("Interv_You looks for the students' .zip files in the folder and its sub-folders. Nothing is imported until you confirm.", "imp-hint"));
        VisualElement drop = UI.Box("imp-drop");
        drop.Add(UI.Label("Teams assignment folder", "imp-drop-title"));
        drop.Add(UI.Label("One .zip per student, as exported by Interv_You (student information + interview video).", "imp-drop-text"));
        drop.Add(UI.Button("Choose a folder", ChooseFolder, "imp-btn", "imp-btn--primary"));
        body.Add(drop);
        if (error != null)
            body.Add(UI.Label(error, "imp-status-error"));
    }

    private void DrawReview()
    {
        int toImport = candidates.FindAll(c => c.WillBeImported).Count;
        body.Add(UI.Label("Review before importing", "imp-title"));
        body.Add(UI.Label(folder + "  ·  " + UI.Count(candidates.Count, "file") + " found. Check the list, then import.", "imp-hint"));
        if (candidates.Count == 0)
            body.Add(UI.Label("No .zip file was found in this folder or its sub-folders.", "imp-status-error"));
        else
        {
            VisualElement tiles = UI.Box("imp-tiles");
            tiles.Add(Tile(toImport, "Will be imported", "imp-tile--ok"));
            tiles.Add(Tile(candidates.FindAll(c => c.WillBeImported && c.IsNewStudent).Count, "New students", null));
            tiles.Add(Tile(candidates.FindAll(c => c.Error == null && !c.WillBeImported).Count, "Skipped", "imp-tile--warn"));
            tiles.Add(Tile(candidates.FindAll(c => c.Error != null).Count, "Can't be imported", "imp-tile--err"));
            body.Add(tiles);
            DrawGroupChoices();
            DrawTable();
        }

        foot.Add(UI.Button("Choose another folder", ResetToChoose, "imp-btn"));
        Button import = UI.Button("Import " + UI.Count(toImport, "submission"), StartImport, "imp-btn", "imp-btn--primary");
        import.SetEnabled(toImport > 0);
        foot.Add(import);
    }

    // Students who chose no group and have none yet: the teacher can pick one per level.
    private void DrawGroupChoices()
    {
        var levels = new Dictionary<int, string>();
        foreach (ImportCandidate c in candidates)
            if (c.WillBeImported && c.ChosenGroupId == 0 && !c.HasGroup)
                levels[c.LevelId] = c.LevelName;
        if (levels.Count == 0)
            return;

        body.Add(UI.Label("Some students did not choose a group", "imp-section-title"));
        body.Add(UI.Label("Choose a group for them, or leave \"No group\" and place them later in Evaluations.", "imp-group-note"));
        foreach (var level in levels)
        {
            List<StudentGroup> groups = groupService.GetGroups(level.Key);
            var names = new List<string> { "No group" };
            groups.ForEach(g => names.Add(g.Name));

            VisualElement row = UI.Box("imp-level");
            row.Add(UI.Label(level.Value, "imp-level-name"));
            DropdownField dropdown = new DropdownField(names, 0);
            dropdown.AddToClassList("imp-dropdown");
            int levelId = level.Key;
            dropdown.RegisterValueChangedCallback(e =>
            {
                if (dropdown.index == 0) groupByLevel.Remove(levelId);
                else groupByLevel[levelId] = groups[dropdown.index - 1].Id;
            });
            row.Add(dropdown);
            body.Add(row);
        }
    }

    private void DrawTable()
    {
        VisualElement table = UI.Box("imp-table");
        VisualElement head = UI.Box("imp-row", "imp-row--head");
        foreach (var column in new[] { ("", "imp-col-check"), ("Student", "imp-col-student"), ("Level · questionnaire", "imp-col-level"),
                                       ("Submitted", "imp-col-date"), ("Status", "imp-col-status") })
            head.Add(UI.Label(column.Item1, "imp-head-text", column.Item2));
        table.Add(head);

        foreach (ImportCandidate c in candidates)
        {
            VisualElement row = UI.Box("imp-row");

            VisualElement check = UI.Box("imp-col-check");
            if (c.Error == null)
            {
                Toggle include = new Toggle { value = c.Include };
                include.AddToClassList("imp-toggle");
                include.RegisterValueChangedCallback(e => { c.Include = e.newValue; Draw(); });
                check.Add(include);
            }
            row.Add(check);

            VisualElement student = UI.Box("imp-col-student");
            student.Add(UI.Label(c.FullName, "imp-cell", "imp-cell--strong"));
            student.Add(UI.Label(c.Student != null ? c.Email + (c.HasGroup ? "  ·  " + c.CurrentGroupName : "") : "", "imp-sub"));
            AddGroupNote(student, c);
            row.Add(student);

            VisualElement level = UI.Box("imp-col-level");
            level.Add(UI.Label(c.LevelName ?? "—", "imp-cell"));
            level.Add(UI.Label(c.QuestionnaireTitle, "imp-sub"));
            row.Add(level);

            VisualElement date = UI.Box("imp-col-date");
            date.Add(UI.Label(c.Student?.DateSession ?? "—", "imp-cell"));
            row.Add(date);

            VisualElement status = UI.Box("imp-col-status");
            status.Add(StatusPill(c));
            if (c.Error != null)
                status.Add(UI.Label(c.Error, "imp-sub"));
            if (c.Error == null && c.HasUngraded && c.Include)
            {
                Toggle replace = new Toggle { text = "Replace the ungraded submission already imported", value = c.Replace };
                replace.AddToClassList("imp-toggle");
                replace.AddToClassList("imp-replace");
                replace.RegisterValueChangedCallback(e => { c.Replace = e.newValue; Draw(); });
                status.Add(replace);
            }
            if (c.Error == null && c.HasGraded)
                status.Add(UI.Label("This student already has a graded submission. It stays as it is.", "imp-sub"));
            row.Add(status);
            table.Add(row);
        }
        body.Add(table);
    }

    // Group chosen by the student in their path, shown under their name.
    private void AddGroupNote(VisualElement cell, ImportCandidate c)
    {
        if (c.Error != null || c.ChosenGroupId == 0)
            return;
        if (!c.HasGroup)
        {
            cell.Add(UI.Label("Will join \"" + c.ChosenGroupName + "\" (chosen by the student)", "imp-group-note"));
            return;
        }
        if (!c.GroupConflict)
            return;

        // The student chose another group than the one they are in: the teacher decides.
        cell.Add(UI.Label("Chose \"" + c.ChosenGroupName + "\" · currently in \"" + c.CurrentGroupName + "\"", "imp-group-note", "imp-group-note--warn"));
        if (c.WillBeImported)
        {
            Toggle move = new Toggle { text = "Move to " + c.ChosenGroupName, value = c.MoveToChosenGroup };
            move.AddToClassList("imp-toggle");
            move.AddToClassList("imp-replace");
            move.RegisterValueChangedCallback(e => c.MoveToChosenGroup = e.newValue);
            cell.Add(move);
        }
    }

    private static Label StatusPill(ImportCandidate c)
    {
        if (c.Error != null) return UI.Label("Can't be imported", "imp-pill", "imp-pill--err");
        if (!c.Include) return UI.Label("Skipped", "imp-pill", "imp-pill--info");
        if (c.HasUngraded) return c.Replace
            ? UI.Label("Replaces the ungraded submission", "imp-pill", "imp-pill--warn")
            : UI.Label("Skipped (already imported)", "imp-pill", "imp-pill--info");
        return UI.Label(c.IsNewStudent ? "Ready · new student" : "Ready", "imp-pill", "imp-pill--ok");
    }

    private void DrawDone()
    {
        body.Add(UI.Label(result.Problems.Count == 0 ? "Import complete" : "Import finished with problems", "imp-title"));
        body.Add(UI.Label(folder, "imp-hint"));
        VisualElement tiles = UI.Box("imp-tiles");
        tiles.Add(Tile(result.Imported, "Submissions imported", "imp-tile--ok"));
        tiles.Add(Tile(result.NewStudents, "New students registered", null));
        tiles.Add(Tile(result.PlacedInGroup, "Placed in a group", null));
        tiles.Add(Tile(result.Replaced, "Ungraded replaced", "imp-tile--warn"));
        tiles.Add(Tile(result.Skipped, "Skipped", "imp-tile--warn"));
        tiles.Add(Tile(result.Problems.Count, "Not imported", "imp-tile--err"));
        body.Add(tiles);

        if (result.Problems.Count > 0)
        {
            VisualElement box = UI.Box("imp-errors");
            box.Add(UI.Label("Not imported", "imp-errors-title"));
            foreach (string problem in result.Problems)
                box.Add(UI.Label(problem, "imp-error-line"));
            body.Add(box);
        }

        foot.Add(UI.Button("Import another folder", ResetToChoose, "imp-btn"));
        foot.Add(UI.Button("Go to Evaluations", GetComponent<NavigationController>().ShowEvaluationsPage, "imp-btn", "imp-btn--primary"));
    }

    private static VisualElement Tile(int value, string caption, string kind)
    {
        VisualElement tile = UI.Box("imp-tile");
        if (kind != null)
            tile.AddToClassList(kind);
        tile.Add(UI.Label(value.ToString(), "imp-tile-value"));
        tile.Add(UI.Label(caption, "imp-tile-label"));
        return tile;
    }
}

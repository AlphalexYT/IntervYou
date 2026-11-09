using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;

public class EvaluationController : MonoBehaviour
{
    private enum StudentTab
    {
        Pending,
        Graded,
        Registered
    }

    private sealed class SubmissionRow
    {
        public int Id;
        public int StudentId;          // 0 when the submission is not linked to a student account
        public string Name;
        public string Email;
        public bool IsGraded;
        public string SubmittedAt;
        public string Score;
    }

    private sealed class RegisteredStudent
    {
        public int Id;
        public string Name;
        public string Email;
    }

    private NavigationController navigationController;
    private StudentHistoryPage historyPage;
    private EvaluationWorkspaceController workspaceController;
    private LevelService levelService;
    private EvaluationService evaluationService;
    private VisualElement evalLevelsGrid;
    private VisualElement evalStudentsGrid;
    private VisualElement evalStudentsTable;
    private VisualElement tableHeaderRow;
    private Label rosterNote;
    private Label[] tableHeaders;
    private Button backToLevelsBtn;
    private Button pendingTabBtn;
    private Button gradedTabBtn;
    private Button registeredTabBtn;
    private VisualElement rootVisualElement;
    private string connectionString;
    // Set when a list could not be read: the screen then says so instead of showing an empty list.
    private bool submissionsLoadFailed;
    private bool rosterLoadFailed;
    private int selectedLevelId;
    private string selectedLevelName;
    private StudentTab activeTab = StudentTab.Pending;
    private readonly List<SubmissionRow> currentSubmissions = new List<SubmissionRow>();

    // Student groups of the selected level (teacher-defined; interviews stay shared by the level).
    private const int AllGroups = 0;
    private const int NoGroup = -1;
    private StudentGroupService groupService;
    private VisualElement groupChips;
    private VisualElement groupsPanel;
    private VisualElement bulkBar;
    private Label groupsMessage;
    private Button manageGroupsBtn;
    private List<StudentGroup> groups = new List<StudentGroup>();
    private Dictionary<int, int> memberships = new Dictionary<int, int>();
    private readonly HashSet<int> selectedStudents = new HashSet<int>();
    private List<RegisteredStudent> rosterCache = new List<RegisteredStudent>();
    private int groupFilter = AllGroups;
    private bool groupsPanelOpen;
    private int renamingGroupId;
    private int confirmDeleteGroupId;
    private string groupsPanelError;

    public void Initialize(VisualElement root, NavigationController nav)
    {
        if (root == null || rootVisualElement == root)
            return;

        UnbindUiCallbacks();
        ClearDynamicRows();
        rootVisualElement = root;
        navigationController = nav;
        historyPage = new StudentHistoryPage(root, BackToRosterFromHistory,
            (submission, name) => OpenSubmissionFromDashboard(submission.LevelId, submission.EvaluationId, name));
        workspaceController = GetComponent<EvaluationWorkspaceController>();
        levelService = new LevelService();
        evaluationService = new EvaluationService();
        groupService = new StudentGroupService();
        connectionString = $"Data Source={Path.Combine(Application.persistentDataPath, "InterviewSimulator.db")}";

        evalLevelsGrid = root.Q<VisualElement>("eval-levels-grid");
        evalStudentsGrid = root.Q<VisualElement>("eval-students-grid");
        evalStudentsTable = root.Q<VisualElement>("eval-students-table");
        tableHeaderRow = root.Q<VisualElement>("eval-students-table-header");
        rosterNote = root.Q<Label>("eval-roster-note");
        backToLevelsBtn = root.Q<Button>("back-to-eval-levels-button");
        pendingTabBtn = root.Q<Button>("eval-tab-pending");
        gradedTabBtn = root.Q<Button>("eval-tab-graded");
        registeredTabBtn = root.Q<Button>("eval-tab-roster");
        groupChips = root.Q<VisualElement>("eval-group-chips");
        groupsPanel = root.Q<VisualElement>("eval-groups-panel");
        bulkBar = root.Q<VisualElement>("eval-bulk-bar");
        groupsMessage = root.Q<Label>("eval-groups-message");
        manageGroupsBtn = root.Q<Button>("eval-manage-groups-button");
        BindTab(manageGroupsBtn, ToggleGroupsPanel);
        tableHeaders = new[]
        {
            root.Q<Label>("eval-header-candidate"),
            root.Q<Label>("eval-header-email"),
            root.Q<Label>("eval-header-status"),
            root.Q<Label>("eval-header-date"),
            root.Q<Label>("eval-header-score")
        };

        if (backToLevelsBtn != null)
        {
            backToLevelsBtn.clicked -= BackToLevels;
            backToLevelsBtn.clicked += BackToLevels;
        }
        BindTab(pendingTabBtn, ShowPendingTab);
        BindTab(gradedTabBtn, ShowGradedTab);
        BindTab(registeredTabBtn, ShowRegisteredTab);
        SetTableHeaders(activeTab);
        if (rosterNote != null)
            rosterNote.style.display = DisplayStyle.None;

        if (evalLevelsGrid == null)
            Debug.LogError("[EVALUATION UI] UXML element 'eval-levels-grid' was not found.");
        if (evalStudentsGrid == null)
            Debug.LogError("[EVALUATION UI] UXML element 'eval-students-grid' was not found.");
    }

    public void LoadEvaluationLevels()
    {
        InitializeLevelSelection();
    }

    public void InitializeLevelSelection()
    {
        if (evalLevelsGrid == null || levelService == null || evaluationService == null)
            return;

        // Clear all previous/template children so this grid has a single SQL-backed source.
        evalLevelsGrid.Clear();

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
        {
            evalLevelsGrid.Add(UIEmptyStateFactory.Create(
                "Teacher session unavailable",
                "Sign in again to load your proficiency levels."));
            return;
        }

        try
        {
            List<S_Niveau> levels = levelService.GetLevels();
            if (levels == null || levels.Count == 0)
            {
                evalLevelsGrid.Add(UIEmptyStateFactory.Create(
                    "No proficiency levels available",
                    "Your workspace could not provide any levels yet."));
                return;
            }

            Dictionary<int, EvaluationSubmissionCounts> countsByLevel =
                evaluationService.GetSubmissionCountsByLevel();

            foreach (S_Niveau level in levels)
            {
                if (level == null)
                    continue;

                EvaluationSubmissionCounts counts;
                if (countsByLevel == null || !countsByLevel.TryGetValue(level.IdNiveau, out counts))
                    counts = EvaluationSubmissionCounts.Empty;

                evalLevelsGrid.Add(EvalLevelCardFactory.Create(
                    level,
                    counts.PendingCount,
                    counts.TotalCount,
                    () => OpenLevelSubmissions(level)));
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[EVALUATION UI] Could not initialize the level selection: " + exception);
            evalLevelsGrid.Clear();
            evalLevelsGrid.Add(UIEmptyStateFactory.Create(
                "Levels could not be loaded",
                "Please try again in a moment.",
                "Retry",
                InitializeLevelSelection));
        }
    }

    private void BindTab(Button button, Action callback)
    {
        if (button == null)
            return;

        button.clicked -= callback;
        button.clicked += callback;
    }

    private void OpenLevelSubmissions(S_Niveau level)
    {
        if (level == null)
            return;

        selectedLevelId = level.IdNiveau;
        selectedLevelName = level.Nom;
        navigationController?.ShowEvaluationStudentsList(selectedLevelName);
        groupFilter = AllGroups;
        groupsPanelOpen = false;
        renamingGroupId = 0;
        confirmDeleteGroupId = 0;
        selectedStudents.Clear();
        ShowGroupsMessage(null, false);
        currentSubmissions.Clear();
        currentSubmissions.AddRange(LoadSubmissionsForLevel(selectedLevelId));
        LoadGroups();
        ShowTab(StudentTab.Pending);
    }

    private List<SubmissionRow> LoadSubmissionsForLevel(int levelId)
    {
        submissionsLoadFailed = false;
        List<SubmissionRow> rows = new List<SubmissionRow>();
        const string sql = @"
            SELECT idEvaluation, prenomEtudiant, nomEtudiant, courrielEtudiant,
                   estCorrige, dateSoumission, noteAjustee,
                   COALESCE(idEtudiant, (SELECT x.idEtudiant FROM Etudiant x
                                         WHERE lower(x.courriel) = lower(EvaluationEtudiant.courrielEtudiant)))
            FROM EvaluationEtudiant
            WHERE idNiveau = @levelId AND idEnseignant = @teacher
            ORDER BY dateSoumission DESC, nomEtudiant COLLATE NOCASE, prenomEtudiant COLLATE NOCASE;";

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@levelId", levelId);
                    command.Parameters.AddWithValue("@teacher", TeacherSession.CurrentTeacherId);
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            bool isGraded = !reader.IsDBNull(4) && Convert.ToInt32(reader.GetValue(4)) == 1;
                            rows.Add(new SubmissionRow
                            {
                                Id = reader.GetInt32(0),
                                StudentId = reader.IsDBNull(7) ? 0 : Convert.ToInt32(reader.GetValue(7)),
                                Name = $"{ReadText(reader, 1)} {ReadText(reader, 2)}".Trim(),
                                Email = ReadText(reader, 3, "—"),
                                IsGraded = isGraded,
                                SubmittedAt = ReadText(reader, 5, "—"),
                                Score = isGraded && !reader.IsDBNull(6)
                                    ? $"{Convert.ToDouble(reader.GetValue(6)):0.#} / 100"
                                    : "—"
                            });
                        }
                    }
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError($"[EVALUATION UI] Could not load submissions for level {levelId}: {exception.Message}");
            submissionsLoadFailed = true;
        }

        return rows;
    }

    private static string ReadText(SqliteDataReader reader, int ordinal, string fallback = "")
    {
        return reader.IsDBNull(ordinal) ? fallback : Convert.ToString(reader.GetValue(ordinal));
    }

    private void ShowPendingTab() => ShowTab(StudentTab.Pending);
    private void ShowGradedTab() => ShowTab(StudentTab.Graded);
    private void ShowRegisteredTab() => ShowTab(StudentTab.Registered);

    private void ShowTab(StudentTab tab)
    {
        activeTab = tab;
        SetTabActive(pendingTabBtn, tab == StudentTab.Pending);
        SetTabActive(gradedTabBtn, tab == StudentTab.Graded);
        SetTabActive(registeredTabBtn, tab == StudentTab.Registered);

        if (evalStudentsGrid == null)
            return;

        evalStudentsGrid.Clear();
        bool isRoster = tab == StudentTab.Registered;
        if (evalStudentsTable != null)
        {
            evalStudentsTable.EnableInClassList("is-roster", isRoster);
            evalStudentsTable.EnableInClassList("is-graded", tab == StudentTab.Graded);
            evalStudentsTable.EnableInClassList("is-empty", false);
        }
        if (rosterNote != null)
            rosterNote.style.display = isRoster ? DisplayStyle.Flex : DisplayStyle.None;

        if (tableHeaderRow != null)
            tableHeaderRow.style.display = DisplayStyle.None;

        rosterCache = LoadRegisteredStudents();
        List<SubmissionRow> inGroup = currentSubmissions.FindAll(row => PassesGroupFilter(row.StudentId));
        List<RegisteredStudent> rosterInGroup = rosterCache.FindAll(student => PassesGroupFilter(student.Id));
        int pendingCount = inGroup.FindAll(row => !row.IsGraded).Count;
        int gradedCount = inGroup.Count - pendingCount;
        if (pendingTabBtn != null)
            pendingTabBtn.text = $"To grade ({pendingCount})";
        if (gradedTabBtn != null)
            gradedTabBtn.text = $"Graded ({gradedCount})";
        if (registeredTabBtn != null)
            registeredTabBtn.text = $"Students ({rosterInGroup.Count})";

        RenderGroupChips();
        RenderGroupsPanel();
        SetTableHeaders(tab);
        if (isRoster)
        {
            selectedStudents.IntersectWith(rosterInGroup.ConvertAll(student => student.Id));
            RenderBulkBar();
            if (rosterLoadFailed)
            {
                SetTableHasRows(false);
                evalStudentsGrid.Add(UIEmptyStateFactory.Create(
                    "The students could not be loaded",
                    "Nothing was changed. Try again; if it happens again, restart Interv_You.",
                    "Try again", RefreshCurrentLevel));
                return;
            }
            if (rosterInGroup.Count == 0)
            {
                SetTableHasRows(false);
                evalStudentsGrid.Add(UIEmptyStateFactory.Create(
                    groupFilter == AllGroups ? "No students registered yet" : "No student in this group",
                    groupFilter == AllGroups
                        ? "Student accounts will appear here after they register."
                        : "Assign students to this group from \u201CAll students\u201D."));
                return;
            }

            SetTableHasRows(true);
            foreach (RegisteredStudent student in rosterInGroup)
                evalStudentsGrid.Add(CreateRegisteredStudentRow(student));
            return;
        }

        RenderBulkBar();
        List<SubmissionRow> visibleRows = inGroup.FindAll(row =>
            tab == StudentTab.Pending ? !row.IsGraded : row.IsGraded);

        if (submissionsLoadFailed)
        {
            SetTableHasRows(false);
            evalStudentsGrid.Add(UIEmptyStateFactory.Create(
                "The submissions could not be loaded",
                "Nothing was changed. Try again; if it happens again, restart Interv_You.",
                "Try again", RefreshCurrentLevel));
            return;
        }

        if (visibleRows.Count == 0)
        {
            SetTableHasRows(false);
            bool pending = tab == StudentTab.Pending;
            evalStudentsGrid.Add(UIEmptyStateFactory.Create(
                pending ? "All caught up" : "No graded submissions yet",
                pending
                    ? "There are no submissions waiting for review in this level."
                    : "Graded submissions will appear here once you save an evaluation.",
                pending ? "Import submissions" : null,
                pending ? (Action)(() => navigationController?.ShowImportSubmissionsPage()) : null));
            return;
        }

        SetTableHasRows(true);
        bool showScore = tab == StudentTab.Graded;
        foreach (SubmissionRow submission in visibleRows)
            evalStudentsGrid.Add(CreateSubmissionRow(submission, showScore));
    }

    private void SetTableHasRows(bool hasRows)
    {
        if (evalStudentsTable != null)
            evalStudentsTable.EnableInClassList("is-empty", !hasRows);
        if (tableHeaderRow != null)
            tableHeaderRow.style.display = hasRows ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private static void SetTabActive(Button button, bool isActive)
    {
        if (button != null)
            button.EnableInClassList("is-active", isActive);
    }

    private void SetTableHeaders(StudentTab tab)
    {
        if (tableHeaders == null || tableHeaders.Length < 5)
            return;

        bool isRoster = tab == StudentTab.Registered;
        bool showScore = tab == StudentTab.Graded;
        if (tableHeaders[0] != null)
            tableHeaders[0].text = isRoster ? "Student" : "Candidate";
        if (tableHeaders[1] != null)
            tableHeaders[1].text = "Email";
        if (tableHeaders[2] != null)
            tableHeaders[2].text = isRoster ? "Account" : "Status";
        if (tableHeaders[3] != null)
            tableHeaders[3].text = isRoster ? string.Empty : "Submitted";
        if (tableHeaders[4] != null)
            tableHeaders[4].text = showScore ? "Score" : string.Empty;
        if (tableHeaders[3] != null)
            tableHeaders[3].style.display = isRoster ? DisplayStyle.None : DisplayStyle.Flex;
        if (tableHeaders[4] != null)
            tableHeaders[4].style.display = showScore ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private VisualElement CreateSubmissionRow(SubmissionRow submission, bool showScore)
    {
        Button row = new Button { name = $"evaluation-row-{submission.Id}" };
        row.AddToClassList("eval-student-data-row");
        row.AddToClassList("eval-student-row");
        row.AddToClassList("table-row");
        row.Add(CreateCell(submission.Name, "eval-column-candidate"));
        row.Add(CreateCell(submission.Email, "eval-column-email"));
        row.Add(CreateGroupCell(submission.StudentId));

        Label status = new Label(submission.IsGraded ? "Graded" : "To grade");
        status.AddToClassList("eval-column-status");
        status.AddToClassList("eval-status-pill");
        if (submission.IsGraded)
            status.AddToClassList("is-graded");
        row.Add(status);
        row.Add(CreateCell(string.IsNullOrWhiteSpace(submission.SubmittedAt) ? "—" : submission.SubmittedAt, "eval-column-date"));
        Label score = CreateCell(submission.Score, "eval-column-score");
        score.style.display = showScore ? DisplayStyle.Flex : DisplayStyle.None;
        row.Add(score);
        row.clicked += () => OpenStudentWorkspace(submission);
        return row;
    }

    private VisualElement CreateRegisteredStudentRow(RegisteredStudent student)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("eval-student-data-row");
        row.AddToClassList("eval-roster-row");
        row.AddToClassList("table-row");
        row.name = "eval-roster-row-" + student.Id;

        VisualElement selectCell = new VisualElement();
        selectCell.AddToClassList("eval-column-select");
        Toggle select = new Toggle { name = "eval-select-" + student.Id, value = selectedStudents.Contains(student.Id) };
        select.AddToClassList("egr-select");
        int studentId = student.Id;
        select.RegisterValueChangedCallback(evt =>
        {
            if (evt.newValue) selectedStudents.Add(studentId); else selectedStudents.Remove(studentId);
            RenderBulkBar();
        });
        selectCell.Add(select);
        row.Add(selectCell);

        // The name opens the student's history (every interview received from this student).
        Button nameLink = new Button(() => OpenStudentHistory(studentId)) { name = "eval-history-" + student.Id, text = string.IsNullOrWhiteSpace(student.Name) ? "—" : student.Name };
        nameLink.AddToClassList("eval-column-candidate");
        nameLink.AddToClassList("eval-history-link");
        nameLink.tooltip = "See this student's history";
        row.Add(nameLink);
        row.Add(CreateCell(student.Email, "eval-column-email"));

        VisualElement groupCell = new VisualElement();
        groupCell.AddToClassList("eval-column-group");
        DropdownField groupChoice = GroupDropdown("eval-group-of-" + student.Id, GroupOf(student.Id));
        groupChoice.RegisterValueChangedCallback(evt =>
            AssignStudents(new List<int> { studentId }, GroupIdFromChoice(groupChoice.index)));
        groupCell.Add(groupChoice);
        row.Add(groupCell);

        Label status = new Label("Registered");
        status.AddToClassList("eval-column-status");
        status.AddToClassList("eval-status-pill");
        status.AddToClassList("is-registered");
        row.Add(status);
        return row;
    }

    private static Label CreateCell(string text, string className)
    {
        Label label = new Label(string.IsNullOrWhiteSpace(text) ? "—" : text);
        label.AddToClassList(className);
        return label;
    }

    private List<RegisteredStudent> LoadRegisteredStudents()
    {
        rosterLoadFailed = false;
        List<RegisteredStudent> students = new List<RegisteredStudent>();
        const string sql = "SELECT prenom, nom, courriel, idEtudiant FROM Etudiant WHERE idEnseignant=@teacher AND idNiveau_Actuel=@level ORDER BY nom COLLATE NOCASE, prenom COLLATE NOCASE;";

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = sql; command.Parameters.AddWithValue("@teacher", TeacherSession.CurrentTeacherId); command.Parameters.AddWithValue("@level", selectedLevelId);
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            students.Add(new RegisteredStudent
                            {
                                Id = Convert.ToInt32(reader.GetValue(3)),
                                Name = $"{ReadText(reader, 0)} {ReadText(reader, 1)}".Trim(),
                                Email = ReadText(reader, 2, "—")
                            });
                        }
                    }
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[EVALUATION UI] Registered student list is unavailable: {exception.Message}");
            rosterLoadFailed = true;
        }

        return students;
    }

    private void OpenStudentHistory(int studentId)
    {
        RegisteredStudent student = rosterCache?.Find(s => s.Id == studentId);
        navigationController?.ShowStudentHistory(student?.Name ?? "Student");
        historyPage?.Show(studentId);
    }

    private void BackToRosterFromHistory()
    {
        S_Niveau level = levelService?.GetLevels().Find(l => l.IdNiveau == selectedLevelId);
        if (level == null)
        {
            navigationController?.ShowEvaluationsPage();
            return;
        }
        OpenLevelSubmissions(level);
        ShowTab(StudentTab.Registered);
    }

    /// <summary>
    /// Dashboard shortcut: opens the level's submission list first (so "Back to candidates" returns to it),
    /// then the grading screen of the chosen submission. Only the teacher's own levels are found.
    /// </summary>
    public void OpenSubmissionFromDashboard(int levelId, int evaluationId, string studentName)
    {
        S_Niveau level = levelService?.GetLevels().Find(l => l.IdNiveau == levelId);
        if (level == null)
        {
            navigationController?.ShowEvaluationsPage();
            return;
        }
        OpenLevelSubmissions(level);
        SubmissionRow row = currentSubmissions.Find(s => s.Id == evaluationId);
        if (row == null)
            return;
        if (string.IsNullOrWhiteSpace(row.Name) && !string.IsNullOrWhiteSpace(studentName))
            row.Name = studentName;
        OpenStudentWorkspace(row);
    }

    private void OpenStudentWorkspace(SubmissionRow student)
    {
        string candidateName = string.IsNullOrWhiteSpace(student.Name)
            ? student.Email
            : student.Name.Trim();
        navigationController?.ShowEvaluationWorkspace(candidateName);
        workspaceController?.InitializeWorkspaceForSubmission(student.Id, candidateName);
    }

    public void RefreshCurrentLevel()
    {
        if (selectedLevelId <= 0 || evalStudentsGrid == null)
            return;

        currentSubmissions.Clear();
        currentSubmissions.AddRange(LoadSubmissionsForLevel(selectedLevelId));
        ShowTab(activeTab);
    }

    private void BackToLevels()
    {
        navigationController?.ShowEvaluationsPage();
    }

    private void UnbindUiCallbacks()
    {
        if (backToLevelsBtn != null)
            backToLevelsBtn.clicked -= BackToLevels;
        if (pendingTabBtn != null)
            pendingTabBtn.clicked -= ShowPendingTab;
        if (gradedTabBtn != null)
            gradedTabBtn.clicked -= ShowGradedTab;
        if (registeredTabBtn != null)
            registeredTabBtn.clicked -= ShowRegisteredTab;
        if (manageGroupsBtn != null)
            manageGroupsBtn.clicked -= ToggleGroupsPanel;
    }

    // ---------------- Student groups ----------------

    private void LoadGroups()
    {
        try
        {
            groups = groupService.GetGroups(selectedLevelId);
            memberships = groupService.GetMemberships(selectedLevelId);
        }
        catch (Exception exception)
        {
            Debug.LogError("[EVALUATION UI] Could not load student groups: " + exception.Message);
            ShowGroupsMessage("The groups of this level could not be loaded. Open the level again to retry.", true);
            groups = new List<StudentGroup>();
            memberships = new Dictionary<int, int>();
        }
        if (groupFilter > 0 && groups.Find(group => group.Id == groupFilter) == null)
            groupFilter = AllGroups;
    }

    private int GroupOf(int studentId) =>
        studentId > 0 && memberships.TryGetValue(studentId, out int groupId) ? groupId : 0;

    private bool PassesGroupFilter(int studentId)
    {
        if (groupFilter == AllGroups)
            return true;
        int groupId = GroupOf(studentId);
        return groupFilter == NoGroup ? groupId == 0 : groupId == groupFilter;
    }

    private void SetGroupFilter(int filter)
    {
        groupFilter = filter;
        selectedStudents.Clear();
        ShowGroupsMessage(null, false);
        ShowTab(activeTab);
    }

    // Students known in this level: registered here, or with a submission here.
    private List<int> KnownStudentIds(out int unlinkedSubmissions)
    {
        HashSet<int> ids = new HashSet<int>();
        foreach (RegisteredStudent student in rosterCache)
            ids.Add(student.Id);
        unlinkedSubmissions = 0;
        foreach (SubmissionRow row in currentSubmissions)
        {
            if (row.StudentId > 0)
                ids.Add(row.StudentId);
            else
                unlinkedSubmissions++;
        }
        return new List<int>(ids);
    }

    private void RenderGroupChips()
    {
        if (groupChips == null)
            return;
        groupChips.Clear();
        List<int> known = KnownStudentIds(out int unlinked);
        groupChips.Add(GroupChip("All students (" + (known.Count + unlinked) + ")", AllGroups, "eval-group-chip-all"));
        foreach (StudentGroup group in groups)
        {
            int groupId = group.Id;
            groupChips.Add(GroupChip(group.Name + " (" + known.FindAll(id => GroupOf(id) == groupId).Count + ")", groupId, "eval-group-chip-" + groupId));
        }
        int withoutGroup = known.FindAll(id => GroupOf(id) == 0).Count + unlinked;
        if (groups.Count > 0 && withoutGroup > 0)
            groupChips.Add(GroupChip("No group (" + withoutGroup + ")", NoGroup, "eval-group-chip-none"));
    }

    private Button GroupChip(string text, int filter, string name)
    {
        Button chip = new Button(() => SetGroupFilter(filter)) { text = text, name = name };
        chip.AddToClassList("egr-chip");
        if (groupFilter == filter)
            chip.AddToClassList("egr-chip--on");
        return chip;
    }

    private VisualElement CreateGroupCell(int studentId)
    {
        VisualElement cell = new VisualElement();
        cell.AddToClassList("eval-column-group");
        int groupId = GroupOf(studentId);
        StudentGroup group = groups.Find(candidate => candidate.Id == groupId);
        Label pill = new Label(group != null ? group.Name : "No group");
        pill.AddToClassList("egr-group-pill");
        if (group == null)
            pill.AddToClassList("egr-group-pill--none");
        cell.Add(pill);
        return cell;
    }

    // Dropdown choices: "No group" then the groups in order.
    private DropdownField GroupDropdown(string name, int selectedGroupId)
    {
        List<string> choices = new List<string> { "No group" };
        int index = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            choices.Add(groups[i].Name);
            if (groups[i].Id == selectedGroupId)
                index = i + 1;
        }
        DropdownField dropdown = new DropdownField(choices, index) { name = name };
        dropdown.AddToClassList("egr-dropdown");
        return dropdown;
    }

    private int GroupIdFromChoice(int index) => index <= 0 || index > groups.Count ? 0 : groups[index - 1].Id;

    private void AssignStudents(List<int> studentIds, int groupId)
    {
        GroupEditResult result = groupService.AssignStudents(selectedLevelId, studentIds, groupId);
        if (!result.Success)
        {
            ShowGroupsMessage(result.Error, true);
            ShowTab(activeTab);
            return;
        }
        selectedStudents.Clear();
        LoadGroups();
        StudentGroup target = groups.Find(group => group.Id == groupId);
        ShowGroupsMessage((studentIds.Count == 1 ? "1 student" : studentIds.Count + " students") + " moved to “" +
                          (target != null ? target.Name : "No group") + "”.", false);
        ShowTab(activeTab);
    }

    private void RenderBulkBar()
    {
        if (bulkBar == null)
            return;
        bulkBar.Clear();
        bool show = activeTab == StudentTab.Registered && selectedStudents.Count > 0;
        bulkBar.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (!show)
            return;
        Label label = new Label(selectedStudents.Count + " selected · Move to");
        label.AddToClassList("egr-bulk-label");
        bulkBar.Add(label);
        DropdownField target = GroupDropdown("eval-bulk-group", 0);
        bulkBar.Add(target);
        bulkBar.Add(GroupButton("Apply", "eval-bulk-apply", "egr-btn--primary",
            () => AssignStudents(new List<int>(selectedStudents), GroupIdFromChoice(target.index))));
        bulkBar.Add(GroupButton("Cancel", "eval-bulk-cancel", null, () =>
        {
            selectedStudents.Clear();
            ShowTab(activeTab);
        }));
    }

    private void ToggleGroupsPanel()
    {
        groupsPanelOpen = !groupsPanelOpen;
        renamingGroupId = 0;
        confirmDeleteGroupId = 0;
        groupsPanelError = null;
        RenderGroupsPanel();
    }

    private void RenderGroupsPanel()
    {
        if (groupsPanel == null)
            return;
        groupsPanel.Clear();
        groupsPanel.style.display = groupsPanelOpen ? DisplayStyle.Flex : DisplayStyle.None;
        if (!groupsPanelOpen)
            return;
        // Shown over the page (dialog) so the student list keeps its space.
        groupsPanel.BringToFront();

        VisualElement card = new VisualElement { name = "eval-groups-card" };
        card.AddToClassList("egr-panel-card");
        groupsPanel.Add(card);
        VisualElement head = new VisualElement();
        head.AddToClassList("egr-panel-head");
        Label title = new Label("Groups of " + selectedLevelName);
        title.AddToClassList("egr-panel-title");
        head.Add(title);
        head.Add(GroupButton("Done", "eval-groups-done", "egr-btn--primary", ToggleGroupsPanel));
        card.Add(head);
        ScrollView list = new ScrollView(ScrollViewMode.Vertical);
        list.AddToClassList("egr-panel-list");
        card.Add(list);
        Label hint = new Label("Interview questions are shared by the whole level. Groups only organize students for grading. " +
                               "Deleting a group never deletes results: its students move to “No group”.");
        hint.AddToClassList("egr-panel-hint");
        list.Add(hint);

        foreach (StudentGroup group in groups)
        {
            int groupId = group.Id;
            if (confirmDeleteGroupId == groupId)
            {
                VisualElement confirm = new VisualElement { name = "eval-group-confirm-" + groupId };
                confirm.AddToClassList("egr-confirm");
                string consequence = group.MemberCount == 0
                    ? " It has no students."
                    : group.MemberCount == 1
                        ? " Its student will move to “No group”. Their results are kept."
                        : " Its " + group.MemberCount + " students will move to “No group”. Their results are kept.";
                Label text = new Label("Delete “" + group.Name + "”?" + consequence);
                text.AddToClassList("egr-confirm-text");
                confirm.Add(text);
                confirm.Add(GroupButton("Cancel", "eval-group-cancel-" + groupId, null, () => { confirmDeleteGroupId = 0; RenderGroupsPanel(); }));
                confirm.Add(GroupButton("Delete group", "eval-group-confirm-delete-" + groupId, "egr-btn--danger", () =>
                {
                    GroupEditResult result = groupService.DeleteGroup(groupId);
                    confirmDeleteGroupId = 0;
                    AfterGroupChange(result, "Group deleted. Its students now have no group; no result was deleted.");
                }));
                list.Add(confirm);
                continue;
            }

            VisualElement row = new VisualElement { name = "eval-group-row-" + groupId };
            row.AddToClassList("egr-group-row");
            if (renamingGroupId == groupId)
            {
                TextField input = new TextField { name = "eval-group-rename-field", value = group.Name, maxLength = StudentGroupService.MaxNameLength };
                input.AddToClassList("egr-input");
                row.Add(input);
                row.Add(GroupButton("Cancel", "eval-group-rename-cancel", null, () => { renamingGroupId = 0; groupsPanelError = null; RenderGroupsPanel(); }));
                row.Add(GroupButton("Save", "eval-group-rename-save", "egr-btn--primary", () =>
                {
                    GroupEditResult result = groupService.RenameGroup(groupId, input.value);
                    if (result.Success)
                        renamingGroupId = 0;
                    AfterGroupChange(result, "Group renamed.");
                }));
            }
            else
            {
                Label name = new Label(group.Name);
                name.AddToClassList("egr-group-name");
                row.Add(name);
                Label count = new Label(group.MemberCount + (group.MemberCount == 1 ? " student" : " students"));
                count.AddToClassList("egr-group-count");
                row.Add(count);
                row.Add(GroupButton("Rename", "eval-group-rename-" + groupId, null, () => { renamingGroupId = groupId; confirmDeleteGroupId = 0; RenderGroupsPanel(); }));
                row.Add(GroupButton("Delete", "eval-group-delete-" + groupId, "egr-btn--danger", () => { confirmDeleteGroupId = groupId; renamingGroupId = 0; RenderGroupsPanel(); }));
            }
            list.Add(row);
        }

        VisualElement add = new VisualElement();
        add.AddToClassList("egr-group-row");
        TextField newName = new TextField { name = "eval-group-new-field", maxLength = StudentGroupService.MaxNameLength };
        newName.textEdition.placeholder = "Group 1 – Monday";
        newName.AddToClassList("egr-input");
        add.Add(newName);
        add.Add(GroupButton("Add group", "eval-group-add", "egr-btn--primary", () =>
            AfterGroupChange(groupService.CreateGroup(selectedLevelId, newName.value), "Group added. Assign students in the Students tab.")));
        list.Add(add);

        if (!string.IsNullOrEmpty(groupsPanelError))
        {
            Label error = new Label(groupsPanelError) { name = "eval-group-error" };
            error.AddToClassList("egr-error");
            list.Add(error);
        }
    }

    private void AfterGroupChange(GroupEditResult result, string successMessage)
    {
        groupsPanelError = result.Success ? null : result.Error;
        if (result.Success)
            ShowGroupsMessage(successMessage, false);
        LoadGroups();
        ShowTab(activeTab);
    }

    private static Button GroupButton(string text, string name, string extraClass, Action onClick)
    {
        Button button = new Button(onClick) { text = text, name = name };
        button.AddToClassList("egr-btn");
        if (!string.IsNullOrEmpty(extraClass))
            button.AddToClassList(extraClass);
        return button;
    }

    private void ShowGroupsMessage(string message, bool isError)
    {
        if (groupsMessage == null)
            return;
        groupsMessage.text = message ?? string.Empty;
        groupsMessage.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        groupsMessage.EnableInClassList("egr-message--error", isError);
    }

    private void ClearDynamicRows()
    {
        evalLevelsGrid?.Clear();
        evalStudentsGrid?.Clear();
    }

    private void OnDestroy()
    {
        UnbindUiCallbacks();
        ClearDynamicRows();
    }
}

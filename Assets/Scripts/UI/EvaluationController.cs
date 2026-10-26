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
        public string Name;
        public string Email;
        public bool IsGraded;
        public string SubmittedAt;
        public string Score;
    }

    private sealed class RegisteredStudent
    {
        public string Name;
        public string Email;
    }

    private NavigationController navigationController;
    private EvaluationWorkspaceController workspaceController;
    private LevelService levelService;
    private EvaluationService evaluationService;
    private VisualElement evalLevelsGrid;
    private VisualElement evalStudentsGrid;
    private VisualElement evalStudentsTable;
    private VisualElement evalStudentsTableHeader;
    private Label rosterNote;
    private Label[] tableHeaders;
    private Button backToLevelsBtn;
    private Button pendingTabBtn;
    private Button gradedTabBtn;
    private Button registeredTabBtn;
    private VisualElement rootVisualElement;
    private string connectionString;
    private int selectedLevelId;
    private string selectedLevelName;
    private StudentTab activeTab = StudentTab.Pending;
    private readonly List<SubmissionRow> currentSubmissions = new List<SubmissionRow>();

    public void Initialize(VisualElement root, NavigationController nav)
    {
        if (root == null || rootVisualElement == root)
            return;

        UnbindUiCallbacks();
        ClearDynamicRows();
        rootVisualElement = root;
        navigationController = nav;
        workspaceController = GetComponent<EvaluationWorkspaceController>();
        levelService = new LevelService();
        evaluationService = new EvaluationService();
        connectionString = $"Data Source={Path.Combine(Application.persistentDataPath, "InterviewSimulator.db")}";

        evalLevelsGrid = root.Q<VisualElement>("eval-levels-grid");
        evalStudentsGrid = root.Q<VisualElement>("eval-students-grid");
        evalStudentsTable = root.Q<VisualElement>("eval-students-table");
        evalStudentsTableHeader = root.Q<VisualElement>("eval-students-table-header");
        rosterNote = root.Q<Label>("eval-roster-note");
        backToLevelsBtn = root.Q<Button>("back-to-eval-levels-button");
        pendingTabBtn = root.Q<Button>("eval-tab-pending");
        gradedTabBtn = root.Q<Button>("eval-tab-graded");
        registeredTabBtn = root.Q<Button>("eval-tab-roster");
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
        SetStudentTableHeaderVisible(false);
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
        currentSubmissions.Clear();
        currentSubmissions.AddRange(LoadSubmissionsForLevel(selectedLevelId));
        ShowTab(StudentTab.Pending);
    }

    private List<SubmissionRow> LoadSubmissionsForLevel(int levelId)
    {
        List<SubmissionRow> rows = new List<SubmissionRow>();
        const string sql = @"
            SELECT idEvaluation, prenomEtudiant, nomEtudiant, courrielEtudiant,
                   estCorrige, dateSoumission, noteAjustee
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
        {
            SetStudentTableHeaderVisible(false);
            return;
        }

        evalStudentsGrid.Clear();
        SetStudentTableHeaderVisible(false);
        bool isRoster = tab == StudentTab.Registered;
        if (evalStudentsTable != null)
        {
            evalStudentsTable.EnableInClassList("is-roster", isRoster);
            evalStudentsTable.EnableInClassList("is-graded", tab == StudentTab.Graded);
        }
        if (rosterNote != null)
            rosterNote.style.display = isRoster ? DisplayStyle.Flex : DisplayStyle.None;

        int pendingCount = currentSubmissions.FindAll(row => !row.IsGraded).Count;
        int gradedCount = currentSubmissions.Count - pendingCount;
        if (pendingTabBtn != null)
            pendingTabBtn.text = $"To grade ({pendingCount})";
        if (gradedTabBtn != null)
            gradedTabBtn.text = $"Graded ({gradedCount})";

        SetTableHeaders(tab);
        if (isRoster)
        {
            List<RegisteredStudent> students = LoadRegisteredStudents();
            if (students.Count == 0)
            {
                AddStudentEmptyState(
                    "No students registered yet",
                    "Student accounts will appear here after they register.");
                return;
            }

            SetStudentTableHeaderVisible(true);
            foreach (RegisteredStudent student in students)
                evalStudentsGrid.Add(CreateRegisteredStudentRow(student));
            return;
        }

        List<SubmissionRow> visibleRows = currentSubmissions.FindAll(row =>
            tab == StudentTab.Pending ? !row.IsGraded : row.IsGraded);

        if (visibleRows.Count == 0)
        {
            bool pending = tab == StudentTab.Pending;
            AddStudentEmptyState(
                pending ? "All caught up" : "No graded submissions yet",
                pending
                    ? "There are no submissions waiting for review in this level."
                    : "Graded submissions will appear here once you save an evaluation.",
                pending ? "Import submissions" : null,
                pending ? (Action)(() => navigationController?.ShowImportSubmissionsPage()) : null,
                pending ? "all-caught-up" : null);
            return;
        }

        SetStudentTableHeaderVisible(true);
        bool showScore = tab == StudentTab.Graded;
        foreach (SubmissionRow submission in visibleRows)
            evalStudentsGrid.Add(CreateSubmissionRow(submission, showScore));
    }

    private void SetStudentTableHeaderVisible(bool hasRows)
    {
        if (evalStudentsTableHeader != null)
            evalStudentsTableHeader.style.display = hasRows ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void AddStudentEmptyState(
        string title,
        string message,
        string actionText = null,
        Action onAction = null,
        string elementName = null)
    {
        VisualElement emptyState = UIEmptyStateFactory.Create(title, message, actionText, onAction);
        emptyState.AddToClassList("eval-table-empty-state");
        if (!string.IsNullOrWhiteSpace(elementName))
            emptyState.name = elementName;

        evalStudentsGrid.Add(emptyState);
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
            tableHeaders[2].text = showScore ? "Status" : string.Empty;
        if (tableHeaders[3] != null)
            tableHeaders[3].text = isRoster ? string.Empty : "Submitted";
        if (tableHeaders[4] != null)
            tableHeaders[4].text = showScore ? "Score" : string.Empty;

        ApplyColumnWidthClass(tableHeaders[0],
            isRoster ? "col-40" : showScore ? "col-27" : "col-35");
        ApplyColumnWidthClass(tableHeaders[1],
            isRoster ? "col-60" : showScore ? "col-32" : "col-40");
        ApplyColumnWidthClass(tableHeaders[2], showScore ? "col-14" : "col-15");
        ApplyColumnWidthClass(tableHeaders[3], showScore ? "col-19" : "col-25");
        ApplyColumnWidthClass(tableHeaders[4], "col-8");

        if (tableHeaders[2] != null)
            tableHeaders[2].style.display = showScore ? DisplayStyle.Flex : DisplayStyle.None;
        if (tableHeaders[3] != null)
            tableHeaders[3].style.display = isRoster ? DisplayStyle.None : DisplayStyle.Flex;
        if (tableHeaders[4] != null)
            tableHeaders[4].style.display = showScore ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private static void ApplyColumnWidthClass(Label label, string widthClass)
    {
        if (label == null)
            return;

        label.RemoveFromClassList("col-30");
        label.RemoveFromClassList("col-35");
        label.RemoveFromClassList("col-40");
        label.RemoveFromClassList("col-15");
        label.RemoveFromClassList("col-20");
        label.RemoveFromClassList("col-25");
        label.RemoveFromClassList("col-60");
        label.RemoveFromClassList("col-27");
        label.RemoveFromClassList("col-32");
        label.RemoveFromClassList("col-14");
        label.RemoveFromClassList("col-19");
        label.RemoveFromClassList("col-8");
        label.AddToClassList(widthClass);
    }
    private VisualElement CreateSubmissionRow(SubmissionRow submission, bool showScore)
    {
        Button row = new Button { name = $"evaluation-row-{submission.Id}" };
        row.AddToClassList("eval-student-data-row");
        row.AddToClassList("eval-student-row");
        row.AddToClassList("table-row");

        string candidateWidthClass = showScore ? "col-27" : "col-35";
        string emailWidthClass = showScore ? "col-32" : "col-40";
        string submittedWidthClass = showScore ? "col-19" : "col-25";

        row.Add(CreateCell(submission.Name, "eval-column-candidate", candidateWidthClass));
        row.Add(CreateCell(submission.Email, "eval-column-email", emailWidthClass));

        if (showScore)
        {
            Label status = CreateCell(
                submission.IsGraded ? "Graded" : "To grade",
                "eval-column-status",
                "col-14");
            status.AddToClassList("eval-status-pill");
            status.AddToClassList("is-graded");
            row.Add(status);
        }

        row.Add(CreateCell(
            string.IsNullOrWhiteSpace(submission.SubmittedAt) ? "—" : submission.SubmittedAt,
            "eval-column-date",
            submittedWidthClass));

        if (showScore)
            row.Add(CreateCell(submission.Score, "eval-column-score", "col-8"));

        row.clicked += () => OpenStudentWorkspace(submission);
        return row;
    }

    private VisualElement CreateRegisteredStudentRow(RegisteredStudent student)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("eval-student-data-row");
        row.AddToClassList("eval-roster-row");
        row.AddToClassList("table-row");

        row.Add(CreateCell(student.Name, "eval-column-candidate", "col-40"));
        row.Add(CreateCell(student.Email, "eval-column-email", "col-60"));
        return row;
    }

    private static Label CreateCell(string text, string columnClass, string widthClass)
    {
        Label label = new Label(string.IsNullOrWhiteSpace(text) ? "—" : text);
        label.AddToClassList(columnClass);
        label.AddToClassList(widthClass);
        return label;
    }
    private List<RegisteredStudent> LoadRegisteredStudents()
    {
        List<RegisteredStudent> students = new List<RegisteredStudent>();
        const string sql = "SELECT prenom, nom, courriel FROM Etudiant WHERE idEnseignant=@teacher AND idNiveau_Actuel=@level ORDER BY nom COLLATE NOCASE, prenom COLLATE NOCASE;";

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
                                Name = $"{ReadText(reader, 0)} {ReadText(reader, 1)}".Trim(),
                                Email = ReadText(reader, 2, "—")
                            });
                        }
                    }
                }
            }
        }
        catch (SqliteException exception)
        {
            Debug.LogWarning($"[EVALUATION UI] Registered student list is unavailable: {exception.Message}");
        }

        return students;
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

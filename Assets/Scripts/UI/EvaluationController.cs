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
        if (rosterNote != null)
            rosterNote.style.display = DisplayStyle.None;

        if (evalLevelsGrid == null)
            Debug.LogError("[EVALUATION UI] UXML element 'eval-levels-grid' was not found.");
        if (evalStudentsGrid == null)
            Debug.LogError("[EVALUATION UI] UXML element 'eval-students-grid' was not found.");
    }

    public void LoadEvaluationLevels()
    {
        if (evalLevelsGrid == null || levelService == null || evaluationService == null)
            return;

        evalLevelsGrid.Clear();
        List<S_Niveau> levels = levelService.GetLevels();
        if (levels == null || levels.Count == 0)
        {
            evalLevelsGrid.Add(UIEmptyStateFactory.Create(
                "No levels available",
                "Create a level before importing or grading student submissions.",
                "Manage levels",
                () => navigationController?.ShowLevelsPage()));
            return;
        }

        Dictionary<int, List<EvaluationRecord>> submissionsByLevel =
            new Dictionary<int, List<EvaluationRecord>>();
        foreach (S_Niveau level in levels)
        {
            List<EvaluationRecord> submissions = evaluationService.GetEvaluationsByLevel(level.IdNiveau);
            if (submissions == null)
                submissions = new List<EvaluationRecord>();

            submissionsByLevel[level.IdNiveau] = submissions;
        }

        foreach (S_Niveau level in levels)
        {
            List<EvaluationRecord> submissions = submissionsByLevel[level.IdNiveau];
            int pendingCount = 0;
            foreach (EvaluationRecord submission in submissions)
            {
                if (!submission.EstCorrige)
                    pendingCount++;
            }

            evalLevelsGrid.Add(EvalLevelCardFactory.Create(
                level,
                pendingCount,
                submissions.Count,
                () => OpenLevelSubmissions(level)));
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
            return;

        evalStudentsGrid.Clear();
        bool isRoster = tab == StudentTab.Registered;
        if (evalStudentsTable != null)
            evalStudentsTable.EnableInClassList("is-roster", isRoster);
        if (rosterNote != null)
            rosterNote.style.display = isRoster ? DisplayStyle.Flex : DisplayStyle.None;

        int pendingCount = currentSubmissions.FindAll(row => !row.IsGraded).Count;
        int gradedCount = currentSubmissions.Count - pendingCount;
        if (pendingTabBtn != null)
            pendingTabBtn.text = $"To grade ({pendingCount})";
        if (gradedTabBtn != null)
            gradedTabBtn.text = $"Graded ({gradedCount})";

        SetTableHeaders(isRoster);
        if (isRoster)
        {
            List<RegisteredStudent> students = LoadRegisteredStudents();
            if (students.Count == 0)
            {
                evalStudentsGrid.Add(UIEmptyStateFactory.Create(
                    "No students registered yet",
                    "Student accounts will appear here after they register."));
                return;
            }

            foreach (RegisteredStudent student in students)
                evalStudentsGrid.Add(CreateRegisteredStudentRow(student));
            return;
        }

        List<SubmissionRow> visibleRows = currentSubmissions.FindAll(row =>
            tab == StudentTab.Pending ? !row.IsGraded : row.IsGraded);

        if (visibleRows.Count == 0)
        {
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

        foreach (SubmissionRow submission in visibleRows)
            evalStudentsGrid.Add(CreateSubmissionRow(submission));
    }

    private static void SetTabActive(Button button, bool isActive)
    {
        if (button != null)
            button.EnableInClassList("is-active", isActive);
    }

    private void SetTableHeaders(bool isRoster)
    {
        if (tableHeaders == null || tableHeaders.Length < 5)
            return;

        tableHeaders[0].text = isRoster ? "Student" : "Candidate";
        tableHeaders[1].text = "Email";
        tableHeaders[2].text = isRoster ? "Account" : "Status";
        tableHeaders[3].text = isRoster ? string.Empty : "Submitted";
        tableHeaders[4].text = isRoster ? string.Empty : "Score";
        tableHeaders[3].style.display = isRoster ? DisplayStyle.None : DisplayStyle.Flex;
        tableHeaders[4].style.display = isRoster ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private VisualElement CreateSubmissionRow(SubmissionRow submission)
    {
        Button row = new Button { name = $"evaluation-row-{submission.Id}" };
        row.AddToClassList("eval-student-data-row");
        row.AddToClassList("eval-student-row");
        row.Add(CreateCell(submission.Name, "eval-column-candidate"));
        row.Add(CreateCell(submission.Email, "eval-column-email"));

        Label status = new Label(submission.IsGraded ? "Graded" : "To grade");
        status.AddToClassList("eval-column-status");
        status.AddToClassList("eval-status-pill");
        if (submission.IsGraded)
            status.AddToClassList("is-graded");
        row.Add(status);
        row.Add(CreateCell(string.IsNullOrWhiteSpace(submission.SubmittedAt) ? "—" : submission.SubmittedAt, "eval-column-date"));
        row.Add(CreateCell(submission.Score, "eval-column-score"));
        row.clicked += () => OpenStudentWorkspace(submission);
        return row;
    }

    private VisualElement CreateRegisteredStudentRow(RegisteredStudent student)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("eval-student-data-row");
        row.AddToClassList("eval-roster-row");
        row.Add(CreateCell(student.Name, "eval-column-candidate"));
        row.Add(CreateCell(student.Email, "eval-column-email"));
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
        navigationController?.ShowEvaluationWorkspace(student.Name);
        workspaceController?.InitializeWorkspaceForSubmission(student.Id);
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

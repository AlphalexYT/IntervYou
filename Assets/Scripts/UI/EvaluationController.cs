using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// "Evaluations" section (EvaluationsView.uxml):
//  - one card per level with the number of submissions to grade;
//  - in a level: tabs "To grade", "Graded" and "Students", a filter by group, and the groups window
//    (add, rename, delete). Clicking a submission opens the grading screen (EvaluationWorkspaceController);
//    clicking a student's name opens their history (StudentHistoryPage).
public class EvaluationController : MonoBehaviour
{
    private enum Tab { ToGrade, Graded, Students }
    private const int AllGroups = 0, NoGroup = -1;

    private NavigationController navigation;
    private StudentHistoryPage historyPage;
    private readonly LevelService levelService = new LevelService();
    private readonly EvaluationService evaluationService = new EvaluationService();
    private readonly StudentGroupService groupService = new StudentGroupService();

    private VisualElement levelsGrid, rows, table, tableHeader, groupChips, groupsPanel;
    private Label rosterNote, groupsMessage;
    private Label[] headers;
    private Button toGradeTab, gradedTab, studentsTab;

    private S_Niveau level;
    private Tab tab;
    private int groupFilter;
    private List<Submission> submissions = new List<Submission>();
    private List<LevelStudent> students = new List<LevelStudent>();
    private List<StudentGroup> groups = new List<StudentGroup>();
    private Dictionary<int, int> groupOfStudent = new Dictionary<int, int>();
    private string panelError;

    public void Initialize(VisualElement root, NavigationController navigation)
    {
        this.navigation = navigation;
        historyPage = new StudentHistoryPage(root, () => { OpenLevel(level); ShowTab(Tab.Students); },
            (submission, name) => OpenSubmissionFromDashboard(submission.LevelId, submission.EvaluationId, name));

        levelsGrid = root.Q("eval-levels-grid");
        rows = root.Q("eval-students-grid");
        table = root.Q("eval-students-table");
        tableHeader = root.Q("eval-students-table-header");
        rosterNote = root.Q<Label>("eval-roster-note");
        groupChips = root.Q("eval-group-chips");
        groupsPanel = root.Q("eval-groups-panel");
        groupsMessage = root.Q<Label>("eval-groups-message");
        headers = new[] { root.Q<Label>("eval-header-candidate"), root.Q<Label>("eval-header-email"), root.Q<Label>("eval-header-status"),
                          root.Q<Label>("eval-header-date"), root.Q<Label>("eval-header-score") };
        toGradeTab = root.Q<Button>("eval-tab-pending");
        gradedTab = root.Q<Button>("eval-tab-graded");
        studentsTab = root.Q<Button>("eval-tab-roster");

        toGradeTab.clicked += () => ShowTab(Tab.ToGrade);
        gradedTab.clicked += () => ShowTab(Tab.Graded);
        studentsTab.clicked += () => ShowTab(Tab.Students);
        root.Q<Button>("back-to-eval-levels-button").clicked += navigation.ShowEvaluationsPage;
        root.Q<Button>("eval-manage-groups-button").clicked += () => ShowGroupsPanel(groupsPanel.style.display != DisplayStyle.Flex);
    }

    // ---------------- Levels ----------------

    public void LoadEvaluationLevels()
    {
        levelsGrid.Clear();
        var counts = evaluationService.GetSubmissionCountsByLevel();
        foreach (S_Niveau l in levelService.GetLevels())
        {
            counts.TryGetValue(l.IdNiveau, out var count);
            S_Niveau current = l;
            levelsGrid.Add(Cards.LevelToGrade(l, count.toGrade, count.total, () => OpenLevel(current)));
        }
    }

    private void OpenLevel(S_Niveau level)
    {
        this.level = level;
        groupFilter = AllGroups;
        ShowMessage(null, false);
        navigation.ShowEvaluationStudentsList(level.Nom);
        Reload();
        ShowTab(Tab.ToGrade);
    }

    private void Reload()
    {
        submissions = evaluationService.GetSubmissions(level.IdNiveau);
        students = evaluationService.GetStudents(level.IdNiveau);
        groups = groupService.GetGroups(level.IdNiveau);
        groupOfStudent = groupService.GetMemberships(level.IdNiveau);
        if (groupFilter > 0 && !groups.Exists(g => g.Id == groupFilter))
            groupFilter = AllGroups;
    }

    public void RefreshCurrentLevel()
    {
        if (level == null)
            return;
        Reload();
        ShowTab(tab);
    }

    // Dashboard shortcut: opens the level, then the grading screen of the submission.
    public void OpenSubmissionFromDashboard(int levelId, int evaluationId, string studentName)
    {
        S_Niveau found = levelService.GetLevels().Find(l => l.IdNiveau == levelId);
        if (found == null)
            return;
        OpenLevel(found);
        Submission submission = submissions.Find(s => s.Id == evaluationId);
        if (submission != null)
            OpenSubmission(submission);
    }

    private void OpenSubmission(Submission submission)
    {
        string name = submission.Name != "" ? submission.Name : submission.Email;
        navigation.ShowEvaluationWorkspace(name);
        GetComponent<EvaluationWorkspaceController>().InitializeWorkspaceForSubmission(submission.Id, name);
    }

    // ---------------- Tabs and rows ----------------

    private void ShowTab(Tab tab)
    {
        this.tab = tab;
        List<Submission> inGroup = submissions.FindAll(s => InFilter(s.StudentId));
        List<LevelStudent> studentsInGroup = students.FindAll(s => InFilter(s.Id));
        int toGrade = inGroup.FindAll(s => !s.IsGraded).Count;
        toGradeTab.text = "To grade (" + toGrade + ")";
        gradedTab.text = "Graded (" + (inGroup.Count - toGrade) + ")";
        studentsTab.text = "Students (" + studentsInGroup.Count + ")";
        toGradeTab.EnableInClassList("is-active", tab == Tab.ToGrade);
        gradedTab.EnableInClassList("is-active", tab == Tab.Graded);
        studentsTab.EnableInClassList("is-active", tab == Tab.Students);

        bool roster = tab == Tab.Students;
        table.EnableInClassList("is-roster", roster);
        table.EnableInClassList("is-graded", tab == Tab.Graded);
        UI.Show(rosterNote, roster);
        headers[0].text = roster ? "Student" : "Candidate";
        headers[1].text = "Email";
        headers[2].text = roster ? "Account" : "Status";
        UI.Show(headers[3], !roster);
        UI.Show(headers[4], tab == Tab.Graded);
        DrawGroupChips();

        rows.Clear();
        if (roster)
        {
            studentsInGroup.ForEach(s => rows.Add(StudentRow(s)));
            ShowRowsOrEmpty(studentsInGroup.Count, "No students yet", "Students appear here after they register or send a submission.");
        }
        else
        {
            List<Submission> visible = inGroup.FindAll(s => s.IsGraded == (tab == Tab.Graded));
            visible.ForEach(s => rows.Add(SubmissionRow(s)));
            if (tab == Tab.ToGrade)
                ShowRowsOrEmpty(visible.Count, "All caught up", "There are no submissions waiting for review in this level.");
            else
                ShowRowsOrEmpty(visible.Count, "No graded submissions yet", "Graded submissions appear here once you save an evaluation.");
        }
    }

    private void ShowRowsOrEmpty(int count, string emptyTitle, string emptyText)
    {
        table.EnableInClassList("is-empty", count == 0);
        UI.Show(tableHeader, count > 0);
        if (count == 0)
            rows.Add(UI.EmptyState(emptyTitle, emptyText));
    }

    private VisualElement SubmissionRow(Submission s)
    {
        Button row = UI.Button("", () => OpenSubmission(s), "eval-student-data-row", "eval-student-row", "table-row");
        row.Add(UI.Label(s.Name, "eval-column-candidate"));
        row.Add(UI.Label(s.Email, "eval-column-email"));
        row.Add(GroupPill(s.StudentId));
        Label status = UI.Label(s.IsGraded ? "Graded" : "To grade", "eval-column-status", "eval-status-pill");
        status.EnableInClassList("is-graded", s.IsGraded);
        row.Add(status);
        row.Add(UI.Label(s.SubmittedAt, "eval-column-date"));
        Label score = UI.Label(Math.Round(s.Score) + " / 100", "eval-column-score");
        UI.Show(score, s.IsGraded);
        row.Add(score);
        return row;
    }

    private VisualElement StudentRow(LevelStudent s)
    {
        VisualElement row = UI.Box("eval-student-data-row", "eval-roster-row", "table-row");
        row.Add(UI.Box("eval-column-select"));
        Button name = UI.Button(s.Name, () =>
        {
            navigation.ShowStudentHistory(s.Name);
            historyPage.Show(s.Id);
        }, "eval-column-candidate", "eval-history-link");
        name.tooltip = "See this student's history";
        row.Add(name);
        row.Add(UI.Label(s.Email, "eval-column-email"));

        // Group of the student: changing the dropdown moves them
        VisualElement groupCell = UI.Box("eval-column-group");
        DropdownField dropdown = GroupDropdown(GroupOf(s.Id));
        dropdown.RegisterValueChangedCallback(e =>
        {
            int groupId = dropdown.index == 0 ? 0 : groups[dropdown.index - 1].Id;
            groupService.AssignStudents(level.IdNiveau, new[] { s.Id }, groupId);
            ShowMessage(s.Name + " moved to “" + dropdown.value + "”.", false);
            RefreshCurrentLevel();
        });
        groupCell.Add(dropdown);
        row.Add(groupCell);
        row.Add(UI.Label("Registered", "eval-column-status", "eval-status-pill", "is-registered"));
        return row;
    }

    private VisualElement GroupPill(int studentId)
    {
        VisualElement cell = UI.Box("eval-column-group");
        StudentGroup group = groups.Find(g => g.Id == GroupOf(studentId));
        Label pill = UI.Label(group != null ? group.Name : "No group", "egr-group-pill");
        pill.EnableInClassList("egr-group-pill--none", group == null);
        cell.Add(pill);
        return cell;
    }

    private DropdownField GroupDropdown(int selectedGroupId)
    {
        var names = new List<string> { "No group" };
        groups.ForEach(g => names.Add(g.Name));
        DropdownField dropdown = new DropdownField(names, Math.Max(0, groups.FindIndex(g => g.Id == selectedGroupId) + 1));
        dropdown.AddToClassList("egr-dropdown");
        return dropdown;
    }

    // ---------------- Groups ----------------

    private int GroupOf(int studentId) => groupOfStudent.TryGetValue(studentId, out int groupId) ? groupId : 0;

    private bool InFilter(int studentId)
    {
        if (groupFilter == AllGroups) return true;
        if (groupFilter == NoGroup) return GroupOf(studentId) == 0;
        return GroupOf(studentId) == groupFilter;
    }

    private void DrawGroupChips()
    {
        groupChips.Clear();
        groupChips.Add(Chip("All students (" + students.Count + ")", AllGroups));
        foreach (StudentGroup g in groups)
            groupChips.Add(Chip(g.Name + " (" + g.MemberCount + ")", g.Id));
        int withoutGroup = students.FindAll(s => GroupOf(s.Id) == 0).Count;
        if (groups.Count > 0 && withoutGroup > 0)
            groupChips.Add(Chip("No group (" + withoutGroup + ")", NoGroup));
    }

    private Button Chip(string text, int filter)
    {
        Button chip = UI.Button(text, () =>
        {
            groupFilter = filter;
            ShowTab(tab);
        }, "egr-chip");
        chip.EnableInClassList("egr-chip--on", groupFilter == filter);
        return chip;
    }

    // Window to add, rename and delete the groups of the level.
    private void ShowGroupsPanel(bool open)
    {
        groupsPanel.Clear();
        UI.Show(groupsPanel, open);
        if (!open)
            return;
        groupsPanel.BringToFront();

        VisualElement card = UI.Box("egr-panel-card");
        VisualElement head = UI.Box("egr-panel-head");
        head.Add(UI.Label("Groups of " + level.Nom, "egr-panel-title"));
        head.Add(UI.Button("Done", () => { panelError = null; ShowGroupsPanel(false); }, "egr-btn", "egr-btn--primary"));
        card.Add(head);
        ScrollView list = new ScrollView();
        list.AddToClassList("egr-panel-list");
        list.Add(UI.Label("Groups only organize students for grading. Deleting a group never deletes results: its students move to “No group”.", "egr-panel-hint"));

        foreach (StudentGroup group in groups)
        {
            VisualElement row = UI.Box("egr-group-row");
            TextField name = new TextField { value = group.Name, maxLength = StudentGroupService.MaxNameLength };
            name.AddToClassList("egr-input");
            row.Add(name);
            row.Add(UI.Label(UI.Count(group.MemberCount, "student"), "egr-group-count"));
            row.Add(UI.Button("Rename", () => AfterGroupChange(groupService.RenameGroup(group, name.value), "Group renamed."), "egr-btn"));
            row.Add(UI.Button("Delete", () =>
            {
                groupService.DeleteGroup(group.Id);
                AfterGroupChange(null, "Group deleted. Its students now have no group; no result was deleted.");
            }, "egr-btn", "egr-btn--danger"));
            list.Add(row);
        }

        VisualElement add = UI.Box("egr-group-row");
        TextField newName = new TextField { maxLength = StudentGroupService.MaxNameLength };
        newName.AddToClassList("egr-input");
        add.Add(newName);
        add.Add(UI.Button("Add group", () => AfterGroupChange(groupService.CreateGroup(level.IdNiveau, newName.value, out _),
            "Group added. Assign students in the Students tab."), "egr-btn", "egr-btn--primary"));
        list.Add(add);
        if (panelError != null)
            list.Add(UI.Label(panelError, "egr-error"));

        card.Add(list);
        groupsPanel.Add(card);
    }

    private void AfterGroupChange(string error, string successMessage)
    {
        panelError = error;
        if (error == null)
            ShowMessage(successMessage, false);
        RefreshCurrentLevel();
        ShowGroupsPanel(true);
    }

    private void ShowMessage(string message, bool isError)
    {
        groupsMessage.text = message ?? "";
        UI.Show(groupsMessage, message != null);
        groupsMessage.EnableInClassList("egr-message--error", isError);
    }
}

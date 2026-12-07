using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Shows one page of the teacher space at a time (all pages live in MainLayout.uxml),
// updates the titles, the sidebar highlight and the optional header button.
public class NavigationController : MonoBehaviour
{
    private VisualElement loginContainer, loginView, registerView, dashboardView, pageIdentification;
    private VisualElement dashboardPage, levelsPage, questionnairePage, questionFlowPage, glossaryPage, importPage,
        accountPage, exportPage, evalLevelsPage, evalStudentsPage, evalWorkspacePage, helpPage, studentHistoryPage;
    private VisualElement[] pages;

    private Label headerBreadcrumb, headerTitle, headerSubtitle;
    private Label sectionBreadcrumb, sectionTitle, sectionSubtitle;
    private Label teacherName, teacherEmail;
    private Button headerButton;
    private Action headerAction;

    private Button dashboardBtn, levelsBtn, glossaryBtn, importBtn, exportBtn, evaluationsBtn, accountBtn, helpBtn;
    private Button[] sidebarButtons;

    private HelpCenter helpCenter;

    // Level shown in the Evaluations section (used by the "back" of the grading screen).
    public string CurrentEvaluationLevelName { get; private set; }

    public void Initialize(VisualElement root)
    {
        loginContainer = root.Q("login-container");
        loginView = root.Q("login-view");
        registerView = root.Q("register-view");
        dashboardView = root.Q("dashboard-view");
        pageIdentification = root.Q(className: "page-identification");

        dashboardPage = root.Q("dashboard-page");
        levelsPage = root.Q("levels-page");
        questionnairePage = root.Q("questionnaire-page");
        questionFlowPage = root.Q("question-flow-page");
        glossaryPage = root.Q("glossary-page");
        importPage = root.Q("import-submissions-page");
        accountPage = root.Q("account-page");
        exportPage = root.Q("export-exam-page");
        evalLevelsPage = root.Q("eval-levels-page");
        evalStudentsPage = root.Q("eval-students-page");
        evalWorkspacePage = root.Q("eval-workspace-page");
        helpPage = root.Q("help-page");
        studentHistoryPage = root.Q("student-history-page");
        pages = new[] { dashboardPage, levelsPage, questionnairePage, questionFlowPage, glossaryPage, importPage, accountPage,
            exportPage, evalLevelsPage, evalStudentsPage, evalWorkspacePage, helpPage, studentHistoryPage };

        headerBreadcrumb = root.Q<Label>("breadcrumb-label");
        headerTitle = root.Q<Label>("page-title");
        headerSubtitle = root.Q<Label>("page-subtitle");
        sectionBreadcrumb = root.Q<Label>("section-breadcrumb-label");
        sectionTitle = root.Q<Label>("section-title");
        sectionSubtitle = root.Q<Label>("section-subtitle");
        teacherName = root.Q<Label>("teacher-name");
        teacherEmail = root.Q<Label>("teacher-email");
        headerButton = root.Q<Button>("header-action-button");

        dashboardBtn = root.Q<Button>("dashboard-button");
        levelsBtn = root.Q<Button>("levels-button");
        glossaryBtn = root.Q<Button>("glossary-button");
        importBtn = root.Q<Button>("import-submissions-button");
        exportBtn = root.Q<Button>("export-exam-button");
        evaluationsBtn = root.Q<Button>("evaluations-button");
        accountBtn = root.Q<Button>("account-button");
        helpBtn = root.Q<Button>("help-button");
        sidebarButtons = new[] { dashboardBtn, levelsBtn, glossaryBtn, importBtn, exportBtn, evaluationsBtn, accountBtn, helpBtn };

        helpCenter = new HelpCenter(root);
        Modal.Initialize(root.Q("overlay-container"));

        // "Already have an account? Sign in" link of the sign-up screen
        root.Q<Label>("go-to-login-link")?.RegisterCallback<ClickEvent>(e => ShowLoginScreenOnly());

        OnClick(root.Q<Button>("logout-button"), ShowLoginView);
        OnClick(dashboardBtn, ShowDashboard);
        OnClick(levelsBtn, ShowLevelsPage);
        OnClick(glossaryBtn, ShowGlossaryPage);
        OnClick(importBtn, ShowImportSubmissionsPage);
        OnClick(exportBtn, ShowExportExamPage);
        OnClick(evaluationsBtn, ShowEvaluationsPage);
        OnClick(accountBtn, ShowAccountPage);
        OnClick(helpBtn, ShowHelpPage);
    }

    // ---- Leaving a page with unsaved changes ----
    // A guard returns true when it handles the click itself (it asks Save / Discard / Stay,
    // then runs the given action if the teacher decides to leave).
    private readonly List<Func<Action, bool>> leaveGuards = new List<Func<Action, bool>>();

    public void AddLeaveGuard(Func<Action, bool> guard)
    {
        if (!leaveGuards.Contains(guard))
            leaveGuards.Add(guard);
    }

    public void RemoveLeaveGuard(Func<Action, bool> guard) => leaveGuards.Remove(guard);

    private void OnClick(Button button, Action action)
    {
        if (button == null)
            return;
        button.clicked += () =>
        {
            foreach (Func<Action, bool> guard in leaveGuards.ToArray())
                if (guard(action))
                    return;
            action();
        };
    }

    // ---- Sign-in screens ----
    public void ShowLoginView()
    {
        TeacherSession.Close();
        Modal.Close();
        ShowLoginScreenOnly();
        CurrentEvaluationLevelName = null;
    }

    public void ShowLoginScreenOnly() => ShowAuthScreen(register: false);

    public void ShowRegisterScreenOnly() => ShowAuthScreen(register: true);

    private void ShowAuthScreen(bool register)
    {
        HideAllPages();
        ConfigureHeaderButton(null, null);
        UI.Show(dashboardView, false);
        UI.Show(loginContainer, true);
        UI.Show(loginView, !register);
        UI.Show(registerView, register);
    }

    public void UpdateTeacherHeader(S_Enseignant teacher)
    {
        if (teacherName != null) teacherName.text = "Welcome back, " + teacher.Prenom + " " + teacher.Nom;
        if (teacherEmail != null) teacherEmail.text = teacher.Courriel;
    }

    // ---- Pages ----
    public void ShowDashboard()
    {
        ShowPage(dashboardPage, dashboardBtn, "Dashboard", "Dashboard", "Your teaching workspace at a glance.");
        GetComponent<DashboardController>().RefreshDashboardStats();
        GetComponent<LoginController>().RefreshLevelCards();   // "Your levels": counts up to date after editing questionnaires
    }

    public void ShowLevelsPage()
    {
        GetComponent<LoginController>().RefreshLevelCards();
        ShowPage(levelsPage, levelsBtn, "Dashboard > Levels", "Levels", "Choose a proficiency level to manage its content.");
    }

    public void ShowQuestionnaires(string levelName)
    {
        ShowPage(questionnairePage, levelsBtn, "Dashboard > Levels", "Questionnaires",
            "Manage the questionnaires of this level.", levelName);
    }

    public void ShowQuestionFlow(string levelName, string questionnaireTitle)
    {
        ShowPage(questionFlowPage, levelsBtn, "Dashboard > Levels > " + levelName + " > Questionnaires", "Interview flow",
            "Questions, triggers and follow-up questions of this questionnaire.", levelName);
        UI.Show(pageIdentification, false); // the flow editor has its own title bar
    }

    public void ShowGlossaryPage()
    {
        ShowPage(glossaryPage, glossaryBtn, "Dashboard > Glossary", "Teaching Glossary",
            "Add and remove the vocabulary your students need to know.");
        GetComponent<GlossaryController>().RefreshGlossaryList();
    }

    public void ShowExportExamPage()
    {
        ShowPage(exportPage, exportBtn, "Dashboard > Export an exam", "Exam Export",
            "Export a level as a .zip file to give to your students on Teams.");
        GetComponent<ExportExamController>().LoadExportLevels();
    }

    public void ShowImportSubmissionsPage()
    {
        ShowPage(importPage, importBtn, "Dashboard > Import submissions", "Import Student Submissions",
            "Choose the Teams assignment folder, review the submissions, then import them.");
        UI.Show(pageIdentification, false); // the import card shows its own step titles
        GetComponent<ImportSubmissionsController>().OnPageShown();
    }

    public void ShowEvaluationsPage()
    {
        CurrentEvaluationLevelName = null;
        ShowPage(evalLevelsPage, evaluationsBtn, "Dashboard > Evaluations", "Student Evaluations",
            "Watch and grade the interviews of your students.");
        GetComponent<EvaluationController>().LoadEvaluationLevels();
    }

    public void ShowEvaluationStudentsList(string levelName)
    {
        if (!string.IsNullOrWhiteSpace(levelName))
            CurrentEvaluationLevelName = levelName;
        ShowPage(evalStudentsPage, evaluationsBtn, "Evaluations > " + CurrentEvaluationLevelName, "Submissions",
            "Select a student to start grading.");
    }

    public void ShowEvaluationWorkspace(string studentName)
    {
        ShowPage(evalWorkspacePage, evaluationsBtn, "Submissions", studentName,
            "Review the recorded interview and submit feedback.", CurrentEvaluationLevelName);
        UI.Show(pageIdentification, false); // the grading screen has its own header
    }

    public void ShowStudentHistory(string studentName)
    {
        ShowPage(studentHistoryPage, evaluationsBtn, "Evaluations > " + CurrentEvaluationLevelName + " > " + studentName,
            "Student history", "Every interview you received from this student.");
    }

    public void ShowAccountPage()
    {
        ShowPage(accountPage, accountBtn, "Dashboard > My Account", "My Account", "Manage your teacher profile.");
        GetComponent<AccountController>().RefreshProfileData();
    }

    public void ShowHelpPage()
    {
        ShowPage(helpPage, helpBtn, "Dashboard > Help", "Help", "Video tutorials and answers to frequent questions.");
        helpCenter.OnShown();
    }

    // levelName: shown in the top header when the page belongs to a level.
    private void ShowPage(VisualElement page, Button sidebarButton, string breadcrumb, string title, string subtitle,
        string levelName = null)
    {
        UI.Show(loginContainer, false);
        UI.Show(dashboardView, true);
        HideAllPages();
        UI.Show(page, true);
        UI.Show(pageIdentification, true);

        SetText(headerBreadcrumb, levelName == null ? "Interv_You" : "Teacher Workspace");
        SetText(headerTitle, levelName ?? "Teacher Workspace");
        SetText(headerSubtitle, levelName == null ? "Manage your teaching workspace." : "Current proficiency level.");
        SetText(sectionBreadcrumb, breadcrumb);
        SetText(sectionTitle, title);
        SetText(sectionSubtitle, subtitle);

        ConfigureHeaderButton(null, null);
        foreach (Button b in sidebarButtons)
            b?.EnableInClassList("sidebar-item-active", b == sidebarButton);
    }

    private static void SetText(Label label, string text)
    {
        if (label != null)
            label.text = text ?? string.Empty;
    }

    private void HideAllPages()
    {
        if (helpPage != null && helpPage.style.display == DisplayStyle.Flex)
            helpCenter.OnHidden(); // stops the help video
        foreach (VisualElement page in pages)
            UI.Show(page, false);
    }

    // Optional button at the top right of the page (for example "+ Add Questionnaire"); null hides it.
    public void ConfigureHeaderButton(string text, Action onClick)
    {
        if (headerButton == null)
            return;
        if (headerAction != null)
            headerButton.clicked -= headerAction;
        headerAction = onClick;
        if (onClick != null)
        {
            headerButton.text = text;
            headerButton.clicked += onClick;
        }
        headerButton.EnableInClassList("action-btn-hidden", onClick == null);
        UI.Show(headerButton, onClick != null);
    }
}

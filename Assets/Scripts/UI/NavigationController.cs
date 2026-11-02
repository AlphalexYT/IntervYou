using System;
using UnityEngine;
using UnityEngine.UIElements;

public class NavigationController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private VisualElement loginView;
    private VisualElement dashboardView;
    private VisualElement loginContainer;
    private VisualElement registerView;
    private VisualElement[] contentPages;

    private VisualElement dashboardPage;
    private VisualElement levelsPage;
    private VisualElement questionnairePage;
    private VisualElement questionsPage;
    private VisualElement triggersPage;
    private VisualElement importSubmissionsPage;
    private VisualElement accountPage;
    private VisualElement exportExamPage;
    private VisualElement evalLevelsPage;
    private VisualElement evalStudentsPage;
    private VisualElement evalWorkspacePage;
    private VisualElement glossaryPage;
    private VisualElement overlayContainer;

    private Label pageTitle;
    private Label pageSubtitle;
    private Label breadcrumbLabel;
    private Label sectionBreadcrumbLabel;
    private Label sectionTitleLabel;
    private Label sectionSubtitleLabel;
    private Button headerActionButton;
    private Label teacherNameLabel;
    private Label teacherRoleLabel;
    private Label teacherEmailLabel;
    private Label goToLoginLink;

    private Button dashboardBtn;
    private Button levelsBtn;
    private Button importSubmissionsBtn;
    private Button exportExamBtn;
    private Button evaluationsBtn;
    private Button accountBtn;
    private Button glossaryBtn;
    private Button logoutBtn;

    private Action headerAction;
    private PageHeaderController pageHeaderController;
    private PageHeaderController sectionHeaderController;
    private GlossaryController glossaryController;
    private ExportExamController exportExamController;
    private EvaluationController evaluationController;
    private LoginController loginController;
    private AccountController accountController;

    private string currentEvaluationLevelName;
    private string currentLevelName;
    private string currentQuestionnaireTitle;

    public string CurrentEvaluationLevelName => currentEvaluationLevelName;
    public string CurrentLevelName => currentLevelName;
    public string CurrentQuestionnaireTitle => currentQuestionnaireTitle;

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        loginController = GetComponent<LoginController>();
        accountController = GetComponent<AccountController>();

        loginView = root.Q<VisualElement>("login-view");
        dashboardView = root.Q<VisualElement>("dashboard-view");
        loginContainer = root.Q<VisualElement>("login-container");
        registerView = root.Q<VisualElement>("register-view");
        overlayContainer = root.Q<VisualElement>("overlay-container");

        dashboardPage = root.Q<VisualElement>("dashboard-page");
        levelsPage = root.Q<VisualElement>("levels-page");
        questionnairePage = root.Q<VisualElement>("questionnaire-page");
        questionsPage = root.Q<VisualElement>("questions-page");
        triggersPage = root.Q<VisualElement>("triggers-page");
        importSubmissionsPage = root.Q<VisualElement>("import-submissions-page");
        accountPage = root.Q<VisualElement>("account-page");
        exportExamPage = root.Q<VisualElement>("export-exam-page");
        evalLevelsPage = root.Q<VisualElement>("eval-levels-page");
        evalStudentsPage = root.Q<VisualElement>("eval-students-page");
        evalWorkspacePage = root.Q<VisualElement>("eval-workspace-page");
        glossaryPage = root.Q<VisualElement>("glossary-page");

        contentPages = new[]
        {
            dashboardPage, levelsPage, questionnairePage, questionsPage, triggersPage,
            importSubmissionsPage, accountPage, exportExamPage, evalLevelsPage,
            evalStudentsPage, evalWorkspacePage, glossaryPage
        };

        pageTitle = root.Q<Label>("page-title");
        pageSubtitle = root.Q<Label>("page-subtitle");
        breadcrumbLabel = root.Q<Label>("breadcrumb-label");
        sectionBreadcrumbLabel = root.Q<Label>("section-breadcrumb-label");
        sectionTitleLabel = root.Q<Label>("section-title");
        sectionSubtitleLabel = root.Q<Label>("section-subtitle");
        headerActionButton = root.Q<Button>("header-action-button");
        teacherNameLabel = root.Q<Label>("teacher-name");
        teacherRoleLabel = root.Q<Label>("teacher-role");
        teacherEmailLabel = root.Q<Label>("teacher-email");
        goToLoginLink = root.Q<Label>("go-to-login-link");

        dashboardBtn = root.Q<Button>("dashboard-button");
        levelsBtn = root.Q<Button>("levels-button");
        glossaryBtn = root.Q<Button>("glossary-button");
        importSubmissionsBtn = root.Q<Button>("import-submissions-button");
        exportExamBtn = root.Q<Button>("export-exam-button");
        evaluationsBtn = root.Q<Button>("evaluations-button");
        accountBtn = root.Q<Button>("account-button");
        logoutBtn = root.Q<Button>("logout-button");

        pageHeaderController = new PageHeaderController(breadcrumbLabel, pageTitle, pageSubtitle);
        sectionHeaderController = new PageHeaderController(sectionBreadcrumbLabel, sectionTitleLabel, sectionSubtitleLabel);
        glossaryController = GetComponent<GlossaryController>();
        exportExamController = GetComponent<ExportExamController>();
        evaluationController = GetComponent<EvaluationController>();

        ModalWindowFactory.Initialize(overlayContainer, loginContainer, dashboardView);

        if (goToLoginLink != null)
        {
            goToLoginLink.UnregisterCallback<ClickEvent>(HandleGoToLogin);
            goToLoginLink.RegisterCallback<ClickEvent>(HandleGoToLogin);
            goToLoginLink.UnregisterCallback<KeyDownEvent>(HandleGoToLoginKeyDown, TrickleDown.TrickleDown);
            goToLoginLink.RegisterCallback<KeyDownEvent>(HandleGoToLoginKeyDown, TrickleDown.TrickleDown);
        }

        BindButton(logoutBtn, ShowLoginView);
        BindButton(dashboardBtn, ShowDashboard);
        BindButton(levelsBtn, ShowLevelsPage);
        BindButton(glossaryBtn, ShowGlossaryPage);
        BindButton(importSubmissionsBtn, ShowImportSubmissionsPage);
        BindButton(exportExamBtn, ShowExportExamPage);
        BindButton(evaluationsBtn, ShowEvaluationsPage);
        BindButton(accountBtn, ShowAccountPage);

        if (overlayContainer == null)
            Debug.LogError("[NAV] UXML: 'overlay-container' is missing; modal dialogs cannot be displayed.");
    }

    private static void BindButton(Button button, Action action)
    {
        if (button == null)
            return;

        button.clicked -= action;
        button.clicked += action;
    }

    private void HandleGoToLogin(ClickEvent evt)
    {
        ShowLoginScreenOnly();
    }

    private void HandleGoToLoginKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
            return;

        evt.StopPropagation();
        ShowLoginScreenOnly();
    }

    public void UpdateTeacherHeader(S_Enseignant teacher)
    {
        if (teacher == null)
            return;

        if (teacherNameLabel != null)
            teacherNameLabel.text = $"Welcome back, {teacher.Prenom} {teacher.Nom}";
        if (teacherEmailLabel != null)
            teacherEmailLabel.text = teacher.Courriel;
        if (teacherRoleLabel != null)
            teacherRoleLabel.text = "Teacher";
    }

    public void ShowLoginView()
    {
        TeacherSession.Close();
        ModalWindowFactory.CloseActive();
        ConfigureHeaderButton(string.Empty, null);
        SetAllPagesHidden();

        if (dashboardView != null)
            dashboardView.style.display = DisplayStyle.None;
        if (loginContainer != null)
            loginContainer.style.display = DisplayStyle.Flex;
        if (loginView != null)
            loginView.style.display = DisplayStyle.Flex;
        if (registerView != null)
            registerView.style.display = DisplayStyle.None;

        if (teacherNameLabel != null)
            teacherNameLabel.text = "Welcome";
        if (teacherRoleLabel != null)
            teacherRoleLabel.text = "Teacher";
        if (teacherEmailLabel != null)
            teacherEmailLabel.text = "teacher@cegep.ca";

        currentEvaluationLevelName = null;
        currentLevelName = null;
        currentQuestionnaireTitle = null;
        UpdateActiveSidebarItem(null);
    }

    public void ShowRegisterScreenOnly()
    {
        SetAllPagesHidden();
        if (dashboardView != null)
            dashboardView.style.display = DisplayStyle.None;
        if (loginContainer != null)
            loginContainer.style.display = DisplayStyle.Flex;
        if (loginView != null)
            loginView.style.display = DisplayStyle.None;
        if (registerView != null)
            registerView.style.display = DisplayStyle.Flex;
    }

    public void ShowLoginScreenOnly()
    {
        SetAllPagesHidden();
        if (dashboardView != null)
            dashboardView.style.display = DisplayStyle.None;
        if (loginContainer != null)
            loginContainer.style.display = DisplayStyle.Flex;
        if (registerView != null)
            registerView.style.display = DisplayStyle.None;
        if (loginView != null)
            loginView.style.display = DisplayStyle.Flex;
    }

    public void ShowExportExamPage()
    {
        ShowPage(exportExamPage, exportExamBtn,
            "Dashboard > Export an exam", "Exam Subject Export",
            "Download subject configuration packages ready for integration into Microsoft Teams.");
        exportExamController?.LoadExportLevels();
    }

    public void ShowDashboard()
    {
        ShowPage(dashboardPage, dashboardBtn,
            "Dashboard", "Dashboard",
            "Your teaching workspace at a glance.");
    }

    public void ShowLevelsPage()
    {
        loginController?.RefreshLevelCards();
        ShowPage(levelsPage, levelsBtn,
            "Dashboard > Levels", "Levels",
            "Choose a proficiency level to manage its content.");
    }

    public void ShowImportSubmissionsPage()
    {
        ShowPage(importSubmissionsPage, importSubmissionsBtn,
            "Dashboard > Import submissions", "Import Student Submissions",
            "Select or drag and drop the Microsoft Teams assignment folders to process candidate ZIP files.");
    }

    public void ShowEvaluationsPage()
    {
        currentEvaluationLevelName = null;
        ShowPage(evalLevelsPage, evaluationsBtn,
            "Dashboard > Evaluations", "Student Evaluations & Grading",
            "Review, watch, and grade candidate interview recordings and webcam feeds.");
        evaluationController?.LoadEvaluationLevels();
    }

    public void ShowEvaluationStudentsList(string levelName)
    {
        if (!string.IsNullOrWhiteSpace(levelName))
            currentEvaluationLevelName = levelName;

        string selectedLevel = string.IsNullOrWhiteSpace(currentEvaluationLevelName)
            ? "Selected level"
            : currentEvaluationLevelName;

        ShowPage(evalStudentsPage, evaluationsBtn,
            $"Evaluations > {selectedLevel}", "Submissions",
            "Select a candidate to start grading.");
    }

    public void ShowEvaluationWorkspace(string studentName)
    {
        string selectedLevel = string.IsNullOrWhiteSpace(currentEvaluationLevelName)
            ? "Evaluations"
            : currentEvaluationLevelName;

        ShowPage(evalWorkspacePage, evaluationsBtn,
            "Submissions", studentName,
            "Review the recorded interview and submit feedback.",
            "Teacher Workspace > Evaluations", selectedLevel, "Current proficiency level.");
    }

    public void ShowAccountPage()
    {
        ShowPage(accountPage, accountBtn,
            "Dashboard > My Account", "My Account",
            "Manage your teacher profile and account settings.");

        if (accountPage == null)
            return;

        if (accountController == null)
            accountController = GetComponent<AccountController>();

        if (accountController == null)
        {
            Debug.LogError("[NAV] AccountController is missing; profile data cannot be refreshed.");
            return;
        }

        accountController.RefreshProfileData();
    }

    public void ShowGlossaryPage()
    {
        ShowPage(glossaryPage, glossaryBtn,
            "Dashboard > Glossary", "Teaching Glossary",
            "Add, modify, and reference the vocabulary terms your students need to know.");
        glossaryController?.RefreshGlossaryList();
    }

    public void ShowQuestionnaires(string levelName)
    {
        currentLevelName = levelName;
        currentQuestionnaireTitle = null;
        ShowPage(questionnairePage, levelsBtn,
            "Dashboard > Levels", "Questionnaires",
            "Manage and view questionnaires for this language proficiency level.",
            "Teacher Workspace", levelName, "Current proficiency level.");
    }

    public void ShowQuestions(string levelName, string questionnaireTitle)
    {
        currentLevelName = levelName;
        currentQuestionnaireTitle = questionnaireTitle;
        ShowPage(questionsPage, levelsBtn,
            "Questionnaires", questionnaireTitle,
            "Configure questions and access target triggers for student evaluation.",
            "Teacher Workspace", levelName, "Current proficiency level.");
    }

    public void ShowTriggers(string questionText)
    {
        string selectedLevel = string.IsNullOrWhiteSpace(currentLevelName)
            ? "Teacher Workspace"
            : currentLevelName;
        string targetQuestion = string.IsNullOrWhiteSpace(questionText)
            ? "Target question unavailable."
            : questionText.Trim();

        ShowPage(triggersPage, levelsBtn,
            "Questions > Triggers", "Question Triggers",
            "Target Question: " + targetQuestion,
            "Teacher Workspace", selectedLevel, "Current proficiency level.");
    }

    private void ShowPage(
        VisualElement page,
        Button activeSidebarButton,
        string breadcrumb,
        string title,
        string subtitle,
        string headerBreadcrumb = "Interv_You",
        string headerTitle = "Teacher Workspace",
        string headerSubtitle = "Manage your teaching workspace.")
    {
        if (page == null)
        {
            Debug.LogError($"[NAV] Cannot display page '{title}': its UXML container is missing.");
            return;
        }

        if (loginContainer != null)
            loginContainer.style.display = DisplayStyle.None;
        if (loginView != null)
            loginView.style.display = DisplayStyle.None;
        if (registerView != null)
            registerView.style.display = DisplayStyle.None;
        if (dashboardView != null)
            dashboardView.style.display = DisplayStyle.Flex;

        SetAllPagesHidden();
        page.style.display = DisplayStyle.Flex;
        pageHeaderController?.Update(headerBreadcrumb, headerTitle, headerSubtitle);
        sectionHeaderController?.Update(breadcrumb, title, subtitle);
        ConfigureHeaderButton(string.Empty, null);
        UpdateActiveSidebarItem(activeSidebarButton);
    }
    public void ConfigureHeaderButton(string text, Action onClickAction)
    {
        if (headerActionButton == null)
            return;

        if (headerAction != null)
            headerActionButton.clicked -= headerAction;

        headerAction = onClickAction;
        if (headerAction == null)
        {
            headerActionButton.style.display = DisplayStyle.None;
            headerActionButton.AddToClassList("action-btn-hidden");
            headerActionButton.text = string.Empty;
            return;
        }

        headerActionButton.text = text ?? string.Empty;
        headerActionButton.RemoveFromClassList("action-btn-hidden");
        headerActionButton.style.display = DisplayStyle.Flex;
        headerActionButton.clicked += headerAction;
    }

    private void UpdateActiveSidebarItem(Button activeButton)
    {
        dashboardBtn?.RemoveFromClassList("sidebar-item-active");
        levelsBtn?.RemoveFromClassList("sidebar-item-active");
        evaluationsBtn?.RemoveFromClassList("sidebar-item-active");
        importSubmissionsBtn?.RemoveFromClassList("sidebar-item-active");
        accountBtn?.RemoveFromClassList("sidebar-item-active");
        exportExamBtn?.RemoveFromClassList("sidebar-item-active");
        glossaryBtn?.RemoveFromClassList("sidebar-item-active");
        activeButton?.AddToClassList("sidebar-item-active");
    }

    private void SetAllPagesHidden()
    {
        if (contentPages == null)
            return;

        foreach (VisualElement page in contentPages)
        {
            if (page != null)
                page.style.display = DisplayStyle.None;
        }
    }
}

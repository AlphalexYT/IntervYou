using System;
using System.Collections.Generic;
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
    private VisualElement helpPage;
    private VisualElement studentHistoryPage;
    private HelpCenter helpCenter;
    private VisualElement questionFlowPage;
    private VisualElement pageIdentification;
    private VisualElement overlayContainer;

    private Label pageTitle;
    private Label pageSubtitle;
    private Label breadcrumbLabel;
    private Label sectionBreadcrumbLabel;
    private VisualElement sectionBreadcrumbLinks;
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
    private Button helpBtn;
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
    private string currentQuestionIndexPath;

    public string CurrentEvaluationLevelName => currentEvaluationLevelName;
    public string CurrentLevelName => currentLevelName;
    public string CurrentQuestionnaireTitle => currentQuestionnaireTitle;
    public string CurrentQuestionIndexPath => currentQuestionIndexPath;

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
        helpPage = root.Q<VisualElement>("help-page");
        studentHistoryPage = root.Q<VisualElement>("student-history-page");
        helpCenter = new HelpCenter(root);
        questionFlowPage = root.Q<VisualElement>("question-flow-page");
        pageIdentification = root.Q<VisualElement>(className: "page-identification");

        contentPages = new[]
        {
            dashboardPage, levelsPage, questionnairePage, questionsPage, triggersPage,
            importSubmissionsPage, accountPage, exportExamPage, evalLevelsPage,
            evalStudentsPage, evalWorkspacePage, glossaryPage, questionFlowPage, helpPage, studentHistoryPage
        };

        pageTitle = root.Q<Label>("page-title");
        pageSubtitle = root.Q<Label>("page-subtitle");
        breadcrumbLabel = root.Q<Label>("breadcrumb-label");
        sectionBreadcrumbLabel = root.Q<Label>("section-breadcrumb-label");
        sectionBreadcrumbLinks = root.Q<VisualElement>("section-breadcrumb-links");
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
        helpBtn = root.Q<Button>("help-button");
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
        BindButton(helpBtn, ShowHelpPage);

        if (overlayContainer == null)
            Debug.LogError("[NAV] UXML: 'overlay-container' is missing; modal dialogs cannot be displayed.");
    }

    // Guards installed by pages with unsaved changes (questionnaire workspace, grading workspace).
    // A guard returns true when it takes over the navigation (for example to ask Save / Discard / Stay)
    // and calls the given action itself once the user decides to leave.
    private readonly List<Func<Action, bool>> leaveGuards = new List<Func<Action, bool>>();

    public void AddLeaveGuard(Func<Action, bool> guard)
    {
        if (guard != null && !leaveGuards.Contains(guard))
            leaveGuards.Add(guard);
    }

    public void RemoveLeaveGuard(Func<Action, bool> guard)
    {
        leaveGuards.Remove(guard);
    }

    private readonly Dictionary<Button, Action> sidebarHandlers = new Dictionary<Button, Action>();

    private void BindButton(Button button, Action action)
    {
        if (button == null)
            return;

        if (sidebarHandlers.TryGetValue(button, out Action previous))
            button.clicked -= previous;

        Action guarded = () => RunWithLeaveGuard(action);
        sidebarHandlers[button] = guarded;
        button.clicked += guarded;
    }

    private void RunWithLeaveGuard(Action action)
    {
        if (action == null)
            return;
        foreach (Func<Action, bool> guard in leaveGuards.ToArray())
            if (guard(action))
                return;
        action();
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
        {
            loginView.style.display = DisplayStyle.Flex;
            PlayEntrance(loginView, "nav-enter-app");
        }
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
        GetComponent<DashboardController>()?.RefreshDashboardStats();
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
            "Choose the Teams assignment folder, review the submissions, then import them.");
        // The import card shows its own step titles: hide the section title block to free vertical space.
        if (pageIdentification != null)
            pageIdentification.style.display = DisplayStyle.None;
        GetComponent<ImportSubmissionsController>()?.OnPageShown();
    }

    public void ShowEvaluationsPage()
    {
        currentEvaluationLevelName = null;
        ShowPage(evalLevelsPage, evaluationsBtn,
            "Dashboard > Evaluations", "Student Evaluations & Grading",
            "Review, watch, and grade candidate interview recordings and webcam feeds.");
        evaluationController?.LoadEvaluationLevels();
    }

    public void ShowStudentHistory(string studentName)
    {
        string level = string.IsNullOrWhiteSpace(currentEvaluationLevelName) ? "Selected level" : currentEvaluationLevelName;
        ShowPage(studentHistoryPage, evaluationsBtn,
            $"Evaluations > {level} > {studentName}", "Student history",
            "Every interview you received from this student.");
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

        // The grading screen has its own header (student, total): hide the section title block to free vertical space.
        if (pageIdentification != null)
            pageIdentification.style.display = DisplayStyle.None;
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

    public void ShowHelpPage()
    {
        ShowPage(helpPage, helpBtn,
            "Dashboard > Help", "Help",
            "Video tutorials and answers to frequent questions.");
        helpCenter?.OnShown();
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
        currentQuestionIndexPath = null;
        ShowPage(questionnairePage, levelsBtn,
            "Dashboard > Levels", "Questionnaires",
            "Manage and view questionnaires for this language proficiency level.",
            "Teacher Workspace", levelName, "Current proficiency level.");
    }

    public void ShowQuestionFlow(string levelName, string questionnaireTitle)
    {
        currentLevelName = levelName;
        currentQuestionnaireTitle = questionnaireTitle;
        currentQuestionIndexPath = null;
        ShowPage(questionFlowPage, levelsBtn,
            "Dashboard > Levels > " + (string.IsNullOrWhiteSpace(levelName) ? "Level" : levelName) + " > Questionnaires",
            "Interview flow",
            "Questions, triggers and follow-up questions of this questionnaire.",
            "Teacher Workspace", levelName, "Current proficiency level.");

        // The flow editor has its own compact title bar: hide the section title block to free vertical space.
        if (pageIdentification != null)
            pageIdentification.style.display = DisplayStyle.None;
    }

    public void ShowQuestions(string levelName, string questionnaireTitle)
    {
        currentLevelName = levelName;
        currentQuestionnaireTitle = questionnaireTitle;
        currentQuestionIndexPath = null;
        ShowPage(questionsPage, levelsBtn,
            "Questionnaires", questionnaireTitle,
            "Configure questions and access target triggers for student evaluation.",
            "Teacher Workspace", levelName, "Current proficiency level.");
    }

    public void ShowTriggers(string questionText)
    {
        ShowTriggers(questionText, BuildTriggerBreadcrumb(questionText), currentQuestionIndexPath);
    }

    public void ShowTriggers(string questionText, string breadcrumb)
    {
        ShowTriggers(questionText, breadcrumb, currentQuestionIndexPath);
    }

    public void ShowTriggers(string questionText, string breadcrumb, string questionIndexPath)
    {
        ShowTriggers(questionText, breadcrumb, questionIndexPath, null, null);
    }

    public void ShowTriggers(
        string questionText,
        string breadcrumb,
        string questionIndexPath,
        List<string> questionTrail,
        Action<int> onBreadcrumbSegmentClicked)
    {
        currentQuestionIndexPath = string.IsNullOrWhiteSpace(questionIndexPath)
            ? "1"
            : questionIndexPath.Trim();
        string selectedLevel = string.IsNullOrWhiteSpace(currentLevelName)
            ? "Teacher Workspace"
            : currentLevelName;
        string targetQuestion = string.IsNullOrWhiteSpace(questionText)
            ? "Target question unavailable."
            : questionText.Trim();

        ShowPage(triggersPage, levelsBtn,
            string.IsNullOrWhiteSpace(breadcrumb) ? BuildTriggerBreadcrumb(targetQuestion) : breadcrumb,
            "Question Triggers",
            "Manage detection triggers for this question.",
            "Teacher Workspace", selectedLevel, "Current proficiency level.");

        if (questionTrail != null && onBreadcrumbSegmentClicked != null)
            RenderTriggerBreadcrumb(selectedLevel, questionTrail, onBreadcrumbSegmentClicked);
    }

    private void RenderTriggerBreadcrumb(
        string selectedLevel,
        List<string> questionTrail,
        Action<int> onSegmentClicked)
    {
        if (sectionBreadcrumbLinks == null)
            return;

        if (sectionBreadcrumbLabel != null)
            sectionBreadcrumbLabel.style.display = DisplayStyle.None;
        sectionBreadcrumbLinks.Clear();
        sectionBreadcrumbLinks.style.display = DisplayStyle.Flex;

        List<string> segments = new List<string>
        {
            "Dashboard",
            "Levels",
            selectedLevel,
            string.IsNullOrWhiteSpace(currentQuestionnaireTitle) ? "Questionnaire" : currentQuestionnaireTitle,
            "Questions"
        };
        List<int> segmentRoutes = new List<int> { 0, 1, 2, 3, 4 };

        for (int i = 0; i < questionTrail.Count; i++)
        {
            if (i > 0)
            {
                string childIndex = ExtractQuestionIndexPath(questionTrail[i]);
                string triggerIndex = childIndex.EndsWith(".A", StringComparison.OrdinalIgnoreCase)
                    ? childIndex.Substring(0, childIndex.Length - 2)
                    : childIndex;
                segments.Add("Trigger " + triggerIndex);
                segmentRoutes.Add(-i);
            }

            segments.Add(questionTrail[i]);
            segmentRoutes.Add(5 + i);
        }
        segments.Add("Triggers");
        segmentRoutes.Add(int.MaxValue);

        for (int i = 0; i < segments.Count; i++)
        {
            if (i > 0)
            {
                Label separator = new Label("›");
                separator.AddToClassList("section-breadcrumb-separator");
                sectionBreadcrumbLinks.Add(separator);
            }

            int route = segmentRoutes[i];
            if (i < segments.Count - 1)
            {
                Button link = new Button { text = segments[i] };
                link.AddToClassList("section-breadcrumb-link");
                link.clicked += () => onSegmentClicked(route);
                sectionBreadcrumbLinks.Add(link);
            }
            else
            {
                Label current = new Label(segments[i]);
                current.AddToClassList("section-breadcrumb-current");
                sectionBreadcrumbLinks.Add(current);
            }
        }
    }

    private static string ExtractQuestionIndexPath(string trailEntry)
    {
        if (string.IsNullOrWhiteSpace(trailEntry))
            return string.Empty;

        string value = trailEntry.Trim();
        if (value.StartsWith("Q", StringComparison.OrdinalIgnoreCase))
            value = value.Substring(1);

        int textSeparator = value.IndexOf(". ", StringComparison.Ordinal);
        return textSeparator > 0 ? value.Substring(0, textSeparator) : value;
    }

    private string BuildTriggerBreadcrumb(string questionText)
    {
        string breadcrumb = "Dashboard > Levels";
        if (!string.IsNullOrWhiteSpace(currentLevelName))
            breadcrumb += " > " + currentLevelName;
        if (!string.IsNullOrWhiteSpace(currentQuestionnaireTitle))
            breadcrumb += " > " + currentQuestionnaireTitle;
        breadcrumb += " > Questions";
        if (!string.IsNullOrWhiteSpace(questionText))
            breadcrumb += " > " + questionText.Trim();
        return breadcrumb + " > Triggers";
    }
    // The element is first laid out in the class state (transparent, slightly lower); the class is removed only
    // after that first layout, so the USS transition (Responsive.uss) animates it to its normal state.
    // A fallback removes the class anyway, so an element can never stay invisible.
    private static void PlayEntrance(VisualElement element, string className)
    {
        if (element == null)
            return;
        element.AddToClassList(className);
        EventCallback<GeometryChangedEvent> onLaidOut = null;
        onLaidOut = _ =>
        {
            element.UnregisterCallback(onLaidOut);
            element.schedule.Execute(() => element.RemoveFromClassList(className));
        };
        element.RegisterCallback(onLaidOut);
        element.schedule.Execute(() =>
        {
            element.UnregisterCallback(onLaidOut);
            element.RemoveFromClassList(className);
        }).StartingIn(350);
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

        // Entering the workspace (after sign-in or sign-up) or switching page: short entrance animation.
        bool enteringWorkspace = dashboardView != null && dashboardView.resolvedStyle.display == DisplayStyle.None;
        bool pageAlreadyShown = page.resolvedStyle.display == DisplayStyle.Flex && !enteringWorkspace;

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
        if (enteringWorkspace)
            PlayEntrance(dashboardView, "nav-enter-app");
        else if (!pageAlreadyShown)
            PlayEntrance(page, "nav-enter-page");
        if (pageIdentification != null)
            pageIdentification.style.display = DisplayStyle.Flex;
        if (sectionBreadcrumbLabel != null)
            sectionBreadcrumbLabel.style.display = DisplayStyle.Flex;
        if (sectionBreadcrumbLinks != null)
        {
            sectionBreadcrumbLinks.Clear();
            sectionBreadcrumbLinks.style.display = DisplayStyle.None;
        }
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
        helpBtn?.RemoveFromClassList("sidebar-item-active");
        activeButton?.AddToClassList("sidebar-item-active");
    }

    private void SetAllPagesHidden()
    {
        if (contentPages == null)
            return;

        // Leaving the Help page stops its video.
        if (helpPage != null && helpPage.style.display == DisplayStyle.Flex)
            helpCenter?.OnHidden();

        foreach (VisualElement page in contentPages)
        {
            if (page != null)
                page.style.display = DisplayStyle.None;
        }
    }
}

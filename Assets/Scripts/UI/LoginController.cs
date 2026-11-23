using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public class LoginController : MonoBehaviour
{
    private UIDocument uiDocument;
    private VisualElement rootVisualElement;
    private TextField emailField;
    private TextField passwordField;
    private Button loginButton;
    private Label errorLabel;
    private Button signUpButton;
    private Button backCreditsLogin;
    private Button backCreditsRegister;
    private VisualElement dashboardLevelsGrid;
    private VisualElement sidebarLevelsGrid;

    private AuthService authService;
    private LevelService levelService;

    private NavigationController navigationController;
    private QuestionnaireController questionnaireController;
    private QuestionController questionController;
    private TriggerController triggerController;
    private DashboardController dashboardController;
    private ExportExamController exportExamController;
    private ImportSubmissionsController importSubmissionsController;
    private AccountController accountController;
    private GlossaryController glossaryController;
    private RegisterController registerController;
    private EvaluationController evaluationController;
    private EvaluationWorkspaceController evaluationWorkspaceController;
    private bool isSigningIn;
    private PasswordResetPanel passwordResetPanel;

    private void OnEnable()
    {
        uiDocument = GetComponent<UIDocument>();
        if (uiDocument == null)
        {
            Debug.LogError("[LOGIN] UIDocument is missing from this GameObject.");
            return;
        }

        VisualElement root = uiDocument.rootVisualElement;
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        ResponsiveLayout.Attach(root);

        navigationController = GetComponent<NavigationController>();
        triggerController = GetComponent<TriggerController>();
        questionController = GetComponent<QuestionController>();
        questionnaireController = GetComponent<QuestionnaireController>();
        evaluationController = GetComponent<EvaluationController>();
        dashboardController = GetComponent<DashboardController>();
        exportExamController = GetComponent<ExportExamController>();
        importSubmissionsController = GetComponent<ImportSubmissionsController>();
        accountController = GetComponent<AccountController>();
        registerController = GetComponent<RegisterController>();
        glossaryController = GetComponent<GlossaryController>();
        evaluationWorkspaceController = GetComponent<EvaluationWorkspaceController>();

        if (navigationController == null)
            Debug.LogError("[LOGIN] NavigationController is missing from this GameObject.");

        if (navigationController != null)
            navigationController.Initialize(root);
        if (registerController != null)
            registerController.Initialize(root, navigationController);
        if (accountController != null)
            accountController.Initialize(root);
        if (importSubmissionsController != null)
            importSubmissionsController.Initialize(root);
        if (evaluationController != null)
            evaluationController.Initialize(root, navigationController);
        if (evaluationWorkspaceController != null)
            evaluationWorkspaceController.Initialize(root);
        if (exportExamController != null)
            exportExamController.Initialize(root);
        if (dashboardController != null)
            dashboardController.Initialize(root);
        if (glossaryController != null)
            glossaryController.Initialize(root);

        if (questionController != null)
            questionController.Initialize(root, navigationController, triggerController, questionnaireController);
        if (triggerController != null)
            triggerController.Initialize(root, navigationController, questionController);
        if (questionnaireController != null)
            questionnaireController.Initialize(root, navigationController, questionController);

        signUpButton = root.Q<Button>("go-to-register-link");
        if (signUpButton != null)
        {
            signUpButton.clicked -= HandleGoToRegister;
            signUpButton.clicked += HandleGoToRegister;
        }
        else
        {
            Debug.LogError("[LOGIN] UXML: 'go-to-register-link' was not found.");
        }

        emailField = root.Q<TextField>("email-field");
        passwordField = root.Q<TextField>("password-field");
        loginButton = root.Q<Button>("login-button");
        errorLabel = root.Q<Label>("error-label");
        dashboardLevelsGrid = root.Q<VisualElement>("dashboard-levels-grid");
        sidebarLevelsGrid = root.Q<VisualElement>("sidebar-levels-grid");
        backCreditsLogin = root.Q<Button>("back-to-credits-login-btn");
        backCreditsRegister = root.Q<Button>("back-to-credits-register-btn");

        authService = new AuthService();
        levelService = new LevelService();
        passwordResetPanel = new PasswordResetPanel(root, () => SetLoginError(string.Empty), SetLoginSuccess);

        BindSubmitKey(emailField);
        BindSubmitKey(passwordField);

        if (loginButton != null)
        {
            loginButton.clicked -= Login;
            loginButton.clicked += Login;
        }
        else
        {
            Debug.LogError("[LOGIN] UXML: 'login-button' was not found.");
        }

        if (backCreditsLogin != null)
        {
            backCreditsLogin.clicked -= LoadCreditsScene;
            backCreditsLogin.clicked += LoadCreditsScene;
        }

        // "Need help?" : centre d'aide (onglet enseignant) consultable avant de se connecter
        Button helpLink = root.Q<Button>("login-help-link");
        if (helpLink != null)
            helpLink.clicked += () => HelpWindow.Open(root, HelpWindow.Audience.Teacher, "teacher sign-in");
        else
            Debug.LogWarning("[HELP] Teacher sign-in: button 'login-help-link' not found in LoginView.uxml (old version of the file?).");
        if (backCreditsRegister != null)
        {
            backCreditsRegister.clicked -= LoadCreditsScene;
            backCreditsRegister.clicked += LoadCreditsScene;
        }
    }

    private void HandleGoToRegister()
    {
        navigationController?.ShowRegisterScreenOnly();
    }

    private void BindSubmitKey(TextField field)
    {
        if (field == null)
            return;

        field.UnregisterCallback<KeyDownEvent>(HandleLoginKeyDown, TrickleDown.TrickleDown);
        field.RegisterCallback<KeyDownEvent>(HandleLoginKeyDown, TrickleDown.TrickleDown);
    }

    private void HandleLoginKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
            return;

        evt.StopPropagation();
        Login();
    }

    private void Login()
    {
        if (isSigningIn || emailField == null || passwordField == null || authService == null)
            return;

        string email = emailField.value?.Trim();
        string password = passwordField.value;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            SetLoginError("Please fill in both fields.");
            return;
        }

        isSigningIn = true;
        loginButton?.SetEnabled(false);
        try
        {
            if (!authService.Authenticate(email, password))
            {
                SetLoginError("The email address or password is incorrect.");
                return;
            }

            SetLoginError(string.Empty);
            S_Enseignant currentTeacher = authService.GetTeacherProfile(email);
            if (currentTeacher == null || currentTeacher.IdEnseignant <= 0)
            {
                SetLoginError("Unable to load the teacher account.");
                return;
            }
            CompleteTeacherSession(currentTeacher);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetLoginError("Unable to sign in. Please try again.");
        }
        finally
        {
            isSigningIn = false;
            if (loginButton != null)
                loginButton.SetEnabled(true);
        }
    }

    public void CompleteTeacherSession(S_Enseignant teacher)
    {
        if (teacher == null || teacher.IdEnseignant <= 0)
            throw new ArgumentException("A valid teacher profile is required.", nameof(teacher));
        if (navigationController == null)
            throw new InvalidOperationException("NavigationController is not initialized.");

        TeacherSession.Close();
        SessionEtudiant.Fermer();
        TenantSchema.EnsureTeacherWorkspace(teacher.IdEnseignant);
        TeacherSession.Open(teacher.IdEnseignant);
        try
        {
            navigationController.UpdateTeacherHeader(teacher);
            accountController?.SetupProfileData(teacher);
            dashboardController?.RefreshDashboardStats();
            LoadLevels();
            navigationController.ShowDashboard();
        }
        catch
        {
            TeacherSession.Close();
            SessionEtudiant.Fermer();
            throw;
        }
    }
    private void SetLoginError(string message)
    {
        if (errorLabel != null)
        {
            errorLabel.text = message;
            errorLabel.style.color = StyleKeyword.Null;
            errorLabel.EnableInClassList("status-error", !string.IsNullOrEmpty(message));
        }
    }

    // Same label as the errors, in green: used after a successful password reset.
    private void SetLoginSuccess(string message)
    {
        if (errorLabel == null)
            return;
        errorLabel.text = message;
        errorLabel.EnableInClassList("status-error", false);
        errorLabel.style.color = (Color)new Color32(74, 222, 128, 255);
    }

    private void LoadCreditsScene()
    {
        SceneManager.LoadScene("Credits");
    }

    public void RefreshLevelCards()
    {
        LoadLevels();
    }

    private void LoadLevels()
    {
        if ((dashboardLevelsGrid == null && sidebarLevelsGrid == null) || levelService == null)
            return;

        List<LevelContentSummary> summaries;
        try
        {
            summaries = levelService.GetLevelContentSummaries();
        }
        catch (Exception exception)
        {
            Debug.LogError("[LEVELS] Could not refresh level cards:\n" + exception);
            dashboardLevelsGrid?.Clear();
            sidebarLevelsGrid?.Clear();
            dashboardLevelsGrid?.Add(UIEmptyStateFactory.Create(
                "Your levels could not be loaded",
                "Nothing was changed. Try again; if it happens again, restart Interv_You.",
                "Try again", LoadLevels));
            return;
        }

        dashboardLevelsGrid?.Clear();
        sidebarLevelsGrid?.Clear();

        if (summaries.Count == 0)
        {
            dashboardLevelsGrid?.Add(UIEmptyStateFactory.Create(
                "No levels available yet",
                "Configured learning levels will appear here."));
            if (sidebarLevelsGrid != null)
            {
                Label emptySidebar = new Label("No levels available");
                emptySidebar.AddToClassList("sidebar-empty");
                sidebarLevelsGrid.Add(emptySidebar);
            }
            return;
        }

        foreach (LevelContentSummary summary in summaries)
        {
            S_Niveau level = summary.Level;
            VisualElement dashboardCard = LevelCardFactory.Create(
                level,
                summary.QuestionnaireCount,
                summary.QuestionCount,
                () => OpenLevel(level));
            VisualElement sidebarCard = LevelCardFactory.Create(
                level,
                summary.QuestionnaireCount,
                summary.QuestionCount,
                () => OpenLevel(level));

            dashboardLevelsGrid?.Add(dashboardCard);
            sidebarLevelsGrid?.Add(sidebarCard);
        }
    }

    private void OpenLevel(S_Niveau level)
    {
        if (questionnaireController != null)
        {
            questionnaireController.LoadQuestionnaires(level);
            return;
        }

        navigationController?.ShowQuestionnaires(level.Nom);
    }
}

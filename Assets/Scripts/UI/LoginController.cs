using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Entry point of the teacher scene: initializes every teacher controller (all on UI_ROOT),
// handles sign-in and fills the level cards (dashboard and Levels page).
public class LoginController : MonoBehaviour
{
    private TextField emailField;
    private TextField passwordField;
    private Label messageLabel;
    private VisualElement dashboardLevels;
    private VisualElement levelsPageGrid;

    private readonly AuthService authService = new AuthService();
    private readonly LevelService levelService = new LevelService();
    private NavigationController navigation;
    private bool initialized;

    private void OnEnable()
    {
        if (initialized)
            return; // the buttons are already connected
        initialized = true;

        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        ResponsiveLayout.Attach(root);

        navigation = GetComponent<NavigationController>();
        navigation.Initialize(root);
        GetComponent<RegisterController>().Initialize(root, navigation);
        GetComponent<AccountController>().Initialize(root);
        GetComponent<ImportSubmissionsController>().Initialize(root);
        GetComponent<EvaluationController>().Initialize(root, navigation);
        GetComponent<EvaluationWorkspaceController>().Initialize(root);
        GetComponent<ExportExamController>().Initialize(root);
        GetComponent<DashboardController>().Initialize(root);
        GetComponent<GlossaryController>().Initialize(root);
        GetComponent<QuestionnaireController>().Initialize(root, navigation);

        emailField = root.Q<TextField>("email-field");
        passwordField = root.Q<TextField>("password-field");
        messageLabel = root.Q<Label>("error-label");
        dashboardLevels = root.Q("dashboard-levels-grid");
        levelsPageGrid = root.Q("sidebar-levels-grid");

        root.Q<Button>("login-button").clicked += Login;
        root.Q<Button>("go-to-register-link").clicked += navigation.ShowRegisterScreenOnly;
        root.Q<Button>("login-help-link").clicked += () => HelpWindow.Open(root, HelpWindow.Audience.Teacher, "teacher sign-in");
        root.Q<Button>("back-to-credits-login-btn").clicked += () => SceneManager.LoadScene("Credits");
        root.Q<Button>("back-to-credits-register-btn").clicked += () => SceneManager.LoadScene("Credits");

        // Enter in a field = Sign in
        emailField.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
        passwordField.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);

        new PasswordResetPanel(root, () => ShowMessage(""), message => ShowMessage(message, success: true));
    }

    private void OnKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
        {
            evt.StopPropagation();
            Login();
        }
    }

    private void Login()
    {
        string email = emailField.value.Trim();
        string password = passwordField.value;
        if (email == "" || password == "")
        {
            ShowMessage("Please fill in both fields.");
            return;
        }

        try
        {
            if (!authService.Authenticate(email, password))
            {
                ShowMessage("The email address or password is incorrect.");
                return;
            }
            ShowMessage("");
            CompleteTeacherSession(authService.GetTeacherProfile(email));
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            ShowMessage("Unable to sign in. Please try again.");
        }
    }

    // Called after a successful sign-in or sign-up.
    public void CompleteTeacherSession(S_Enseignant teacher)
    {
        SessionEtudiant.Fermer();
        TenantSchema.EnsureTeacherWorkspace(teacher.IdEnseignant); // creates the official levels if missing
        TeacherSession.Open(teacher.IdEnseignant);

        navigation.UpdateTeacherHeader(teacher);
        GetComponent<AccountController>().SetupProfileData(teacher);
        RefreshLevelCards();
        navigation.ShowDashboard();
    }

    // Errors in the default color, success (after a password reset) in green.
    private void ShowMessage(string message, bool success = false)
    {
        messageLabel.text = message;
        messageLabel.EnableInClassList("status-error", !success && message != "");
        messageLabel.style.color = success ? new StyleColor(new Color32(74, 222, 128, 255)) : new StyleColor(StyleKeyword.Null);
    }

    public void RefreshLevelCards()
    {
        dashboardLevels.Clear();
        levelsPageGrid.Clear();
        foreach (LevelContentSummary summary in levelService.GetLevelContentSummaries())
        {
            S_Niveau level = summary.Level;
            Action open = () => GetComponent<QuestionnaireController>().LoadQuestionnaires(level);
            dashboardLevels.Add(Cards.Level(level, summary.QuestionnaireCount, summary.QuestionCount, open));
            levelsPageGrid.Add(Cards.Level(level, summary.QuestionnaireCount, summary.QuestionCount, open));
        }
    }
}

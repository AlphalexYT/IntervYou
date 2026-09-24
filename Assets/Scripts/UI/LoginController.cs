using UnityEngine;
using UnityEngine.UIElements;

public class LoginController : MonoBehaviour
{
    private UIDocument uiDocument;

    private TextField emailField;
    private TextField passwordField;

    private Button loginButton;

    private VisualElement loginView;
    private VisualElement dashboardView;



    private Label errorLabel;

    private AuthService authService;

    private void OnEnable()
    {
        Debug.Log("LoginController chargé");

        uiDocument = GetComponent<UIDocument>();

        var root = uiDocument.rootVisualElement;

        loginView = root.Q<VisualElement>("login-view");
        dashboardView = root.Q<VisualElement>("dashboard-view");

        emailField = root.Q<TextField>("email-field");
        passwordField = root.Q<TextField>("password-field");

        loginButton = root.Q<Button>("login-button");

        errorLabel = root.Q<Label>("error-label");

        authService = new AuthService();


        Debug.Log(loginButton == null
            ? "Bouton introuvable"
            : "Bouton trouvé");

        loginButton.clicked += Login;
    }

    private void Login()
    {
        string email = emailField.value.Trim();
        string password = passwordField.value;

        if (string.IsNullOrWhiteSpace(email))
        {
            errorLabel.text =
                "Veuillez entrer un courriel.";

            return;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            errorLabel.text =
                "Veuillez entrer un mot de passe.";

            return;
        }

        bool authenticated =
            authService.Authenticate(
                email,
                password
            );

        if (authenticated)
        {
            errorLabel.text = "";

            Debug.Log("Connexion réussie");

            loginView.style.display =
                DisplayStyle.None;

            dashboardView.style.display =
                DisplayStyle.Flex;

            // Dashboard plus tard
        }
        else
        {
            errorLabel.text =
                "Courriel ou mot de passe invalide.";
        }
    }


}
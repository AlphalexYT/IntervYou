using UnityEngine;
using UnityEngine.UIElements;

public class LoginController : MonoBehaviour
{
    private UIDocument uiDocument;

    private TextField emailField;
    private TextField passwordField;

    private Button loginButton;

    private Label errorLabel;

    private AuthService authService;

    private void OnEnable()
    {
        uiDocument = GetComponent<UIDocument>();

        authService = new AuthService();

        var root = uiDocument.rootVisualElement;

        emailField = root.Q<TextField>("email-field");
        passwordField = root.Q<TextField>("password-field");
        passwordField.isPasswordField = true;

        loginButton = root.Q<Button>("login-button");

        errorLabel = root.Q<Label>("error-label");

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

            // Dashboard plus tard
        }
        else
        {
            errorLabel.text =
                "Courriel ou mot de passe invalide.";
        }
    }


}
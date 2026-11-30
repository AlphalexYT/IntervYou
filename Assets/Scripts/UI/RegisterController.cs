using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;

// Teacher sign-up: name, e-mail, password, security question and the school's access code.
public class RegisterController : MonoBehaviour
{
    private const string ChooseQuestion = "Choose a question...";

    private TextField firstNameField, lastNameField, emailField, passwordField, confirmField, accessCodeField, answerField;
    private DropdownField questionField;
    private Label errorLabel;

    public void Initialize(VisualElement root, NavigationController navigation)
    {
        firstNameField = root.Q<TextField>("reg-firstname-field");
        lastNameField = root.Q<TextField>("reg-lastname-field");
        emailField = root.Q<TextField>("reg-email-field");
        passwordField = root.Q<TextField>("reg-password-field");
        confirmField = root.Q<TextField>("reg-confirm-field");
        accessCodeField = root.Q<TextField>("reg-access-code-field");
        answerField = root.Q<TextField>("reg-answer-field");
        questionField = root.Q<DropdownField>("reg-question-field");
        questionField.choices = new List<string>(TeacherRecoveryService.Questions);
        questionField.SetValueWithoutNotify(ChooseQuestion);
        errorLabel = root.Q<Label>("reg-error-label");
        root.Q<Button>("register-action-button").clicked += Register;
        ShowError(null);

        // Enter in any field = Create account
        foreach (TextField field in new[] { firstNameField, lastNameField, emailField, passwordField, confirmField, answerField, accessCodeField })
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                    Register();
            }, TrickleDown.TrickleDown);
    }

    private void Register()
    {
        string firstName = firstNameField.value.Trim();
        string lastName = lastNameField.value.Trim();
        string email = emailField.value.Trim().ToLowerInvariant();
        string password = passwordField.value;

        string error = CheckForm(firstName, lastName, email, password);
        if (error != null)
        {
            ShowError(error);
            return;
        }

        int teacherId;
        using (SqliteConnection db = Db.Open())
        {
            if (db.Number("SELECT COUNT(*) FROM Enseignant WHERE lower(courriel)=@email", "@email", email) > 0)
            {
                ShowError("This email address is already registered.");
                return;
            }

            // The account and its security question are saved together.
            teacherId = 0;
            db.Transaction(() =>
            {
                db.Exec("INSERT INTO Enseignant(prenom, nom, courriel, motDePasseHash) VALUES(@first, @last, @email, @hash)",
                    "@first", firstName, "@last", lastName, "@email", email, "@hash", PasswordSecurity.Hash(password));
                teacherId = db.LastId();
                TeacherRecoveryService.SaveQuestion(db, teacherId, questionField.value, answerField.value);
            });
        }

        ClearForm();
        GetComponent<LoginController>().CompleteTeacherSession(
            new S_Enseignant { IdEnseignant = teacherId, Prenom = firstName, Nom = lastName, Courriel = email });
    }

    // Null when the form is valid, otherwise the message to show.
    private string CheckForm(string firstName, string lastName, string email, string password)
    {
        if (firstName == "" || lastName == "" || email == "" || password == "")
            return "Please fill in all fields.";
        if (!EtudiantAuthService.CourrielValide(email))
            return "Please enter a valid email address.";
        if (password.Length < 8)
            return "Password must be at least 8 characters long.";
        if (password != confirmField.value)
            return "Passwords do not match.";

        string questionError = TeacherRecoveryService.ValidateQuestion(questionField.value, answerField.value);
        if (questionError != null)
            return questionError;

        switch (TeacherAccessCode.Verify(accessCodeField.value))
        {
            case TeacherAccessCode.Result.NotConfigured:
                return "Teacher sign-up is not set up on this computer. Ask your school's Interv_You administrator.";
            case TeacherAccessCode.Result.Locked:
                return "Too many wrong access codes. Try again in a minute.";
            case TeacherAccessCode.Result.Invalid:
                accessCodeField.SetValueWithoutNotify("");
                return "This teacher access code is not valid.";
        }
        return null;
    }

    private void ShowError(string message)
    {
        errorLabel.text = message ?? "";
        UI.Show(errorLabel, message != null);
        errorLabel.EnableInClassList("status-error", message != null);
    }

    private void ClearForm()
    {
        foreach (TextField field in new[] { firstNameField, lastNameField, emailField, passwordField, confirmField, answerField, accessCodeField })
            field.value = "";
        questionField.SetValueWithoutNotify(ChooseQuestion);
        ShowError(null);
    }
}

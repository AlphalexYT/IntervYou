using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;

// "My Account" page: profile (name, e-mail), password change and security question.
public class AccountController : MonoBehaviour
{
    private const string ChooseQuestion = "Choose a question...";

    private TextField firstNameField, lastNameField, emailField;
    private TextField currentPasswordField, newPasswordField, confirmPasswordField;
    private Label profileStatus, passwordStatus;
    private DropdownField questionField;
    private TextField answerField, questionPasswordField;
    private Label questionState, questionStatus;
    private readonly TeacherRecoveryService recovery = new TeacherRecoveryService();

    public void Initialize(VisualElement root)
    {
        firstNameField = root.Q<TextField>("lbl-profile-firstname");
        lastNameField = root.Q<TextField>("lbl-profile-lastname");
        emailField = root.Q<TextField>("lbl-profile-email");
        root.Q<TextField>("account-role-label").SetEnabled(false);
        profileStatus = root.Q<Label>("account-profile-status-label");
        root.Q<Button>("btn-save-profile").clicked += SaveProfile;

        currentPasswordField = root.Q<TextField>("current-password-field");
        newPasswordField = root.Q<TextField>("new-password-field");
        confirmPasswordField = root.Q<TextField>("confirm-password-field");
        passwordStatus = root.Q<Label>("password-status-label");
        root.Q<Button>("btn-update-password").clicked += ChangePassword;

        questionField = root.Q<DropdownField>("recovery-question-field");
        questionField.choices = new List<string>(TeacherRecoveryService.Questions);
        answerField = root.Q<TextField>("recovery-answer-field");
        questionPasswordField = root.Q<TextField>("recovery-password-field");
        questionState = root.Q<Label>("account-recovery-state");
        questionStatus = root.Q<Label>("recovery-status-label");
        root.Q<Button>("btn-save-security-question").clicked += SaveQuestion;
    }

    public void SetupProfileData(S_Enseignant teacher) => RefreshProfileData();

    public void RefreshProfileData()
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        S_Enseignant teacher = new AuthService().GetTeacher(teacherId);
        firstNameField.value = teacher.Prenom;
        lastNameField.value = teacher.Nom;
        emailField.value = teacher.Courriel;

        string question = recovery.QuestionOf(teacherId);
        questionField.SetValueWithoutNotify(question ?? ChooseQuestion);
        questionState.text = question != null
            ? "Your security question is set. Write a new answer to change it."
            : "You have no security question yet. Choose one so you can reset a forgotten password.";
        answerField.value = "";
        questionPasswordField.value = "";
        ShowStatus(profileStatus, null, false);
        ShowStatus(passwordStatus, null, false);
        ShowStatus(questionStatus, null, false);
    }

    private void SaveProfile()
    {
        string firstName = firstNameField.value.Trim();
        string lastName = lastNameField.value.Trim();
        string email = emailField.value.Trim();
        int teacherId = TeacherSession.CurrentTeacherId;

        if (firstName == "" || lastName == "" || !EtudiantAuthService.CourrielValide(email))
        {
            ShowStatus(profileStatus, "Enter your first name, last name and a valid email address.", false);
            return;
        }

        using (SqliteConnection db = Db.Open())
        {
            if (db.Number("SELECT COUNT(*) FROM Enseignant WHERE lower(courriel)=lower(@email) AND idEnseignant<>@id",
                    "@email", email, "@id", teacherId) > 0)
            {
                ShowStatus(profileStatus, "This email address is already used by another account.", false);
                return;
            }
            db.Exec("UPDATE Enseignant SET prenom=@first, nom=@last, courriel=@email WHERE idEnseignant=@id",
                "@first", firstName, "@last", lastName, "@email", email, "@id", teacherId);
        }

        GetComponent<NavigationController>().UpdateTeacherHeader(
            new S_Enseignant { IdEnseignant = teacherId, Prenom = firstName, Nom = lastName, Courriel = email });
        ShowStatus(profileStatus, "Profile changes saved.", true);
    }

    private void ChangePassword()
    {
        string newPassword = newPasswordField.value;
        if (newPassword.Length < 8)
        {
            ShowStatus(passwordStatus, "The new password must be at least 8 characters long.", false);
            return;
        }
        if (newPassword != confirmPasswordField.value)
        {
            ShowStatus(passwordStatus, "The new passwords do not match.", false);
            return;
        }

        int teacherId = TeacherSession.CurrentTeacherId;
        using (SqliteConnection db = Db.Open())
        {
            string hash = db.Text("SELECT motDePasseHash FROM Enseignant WHERE idEnseignant=@id", "@id", teacherId);
            if (!PasswordSecurity.Verify(currentPasswordField.value, hash))
            {
                ShowStatus(passwordStatus, "The current password is incorrect.", false);
                return;
            }
            db.Exec("UPDATE Enseignant SET motDePasseHash=@hash WHERE idEnseignant=@id",
                "@hash", PasswordSecurity.Hash(newPassword), "@id", teacherId);
        }

        currentPasswordField.value = newPasswordField.value = confirmPasswordField.value = "";
        ShowStatus(passwordStatus, "Password updated.", true);
    }

    private void SaveQuestion()
    {
        string error = recovery.SetQuestion(TeacherSession.CurrentTeacherId, questionPasswordField.value,
            questionField.value, answerField.value);
        questionPasswordField.value = "";
        if (error != null)
        {
            ShowStatus(questionStatus, error, false);
            return;
        }
        RefreshProfileData();
        ShowStatus(questionStatus, "Your security question has been saved.", true);
    }

    private static void ShowStatus(Label label, string message, bool success)
    {
        label.text = message ?? "";
        UI.Show(label, message != null);
        label.EnableInClassList("status-success", message != null && success);
        label.EnableInClassList("status-error", message != null && !success);
    }
}

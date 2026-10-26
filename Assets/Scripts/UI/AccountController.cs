using System;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;

public class AccountController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private Label firstNameLabel;
    private Label lastNameLabel;
    private Label emailLabel;
    private Label roleLabel;
    private Label profileStatusLabel;
    private Label passwordStatusLabel;
    private TextField currentPasswordField;
    private TextField newPasswordField;
    private TextField confirmPasswordField;
    private Button updatePasswordButton;
    private string connectionString;
    private S_Enseignant activeTeacherProfile;
    private bool isUpdatingPassword;

    private void OnEnable()
    {
        if (rootVisualElement == null)
        {
            UIDocument document = GetComponent<UIDocument>();
            if (document != null && document.rootVisualElement != null)
            {
                Initialize(document.rootVisualElement);
                return;
            }
        }

        RefreshProfileData();
    }
    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

        firstNameLabel = root.Q<Label>("lbl-profile-firstname");
        lastNameLabel = root.Q<Label>("lbl-profile-lastname");
        emailLabel = root.Q<Label>("lbl-profile-email");
        roleLabel = root.Q<Label>("account-role-label");
        profileStatusLabel = root.Q<Label>("account-profile-status-label");
        currentPasswordField = root.Q<TextField>("current-password-field");
        newPasswordField = root.Q<TextField>("new-password-field");
        confirmPasswordField = root.Q<TextField>("confirm-password-field");
        passwordStatusLabel = root.Q<Label>("password-status-label");
        updatePasswordButton = root.Q<Button>("btn-update-password");

        if (firstNameLabel == null || lastNameLabel == null || emailLabel == null)
            Debug.LogError("[ACCOUNT] Profile value labels are missing. Check AccountView.uxml names.");

        BindPasswordField(currentPasswordField, 0);
        BindPasswordField(newPasswordField, 1);
        BindPasswordField(confirmPasswordField, 2);

        if (updatePasswordButton != null)
        {
            updatePasswordButton.tabIndex = 3;
            updatePasswordButton.clicked -= HandlePasswordUpdate;
            updatePasswordButton.clicked += HandlePasswordUpdate;
        }
        else
        {
            Debug.LogError("[ACCOUNT] Password button 'btn-update-password' was not found.");
        }

        SetStatus(string.Empty, false);
        RefreshProfileData();
    }

    private void BindPasswordField(TextField field, int tabIndex)
    {
        if (field == null)
            return;

        field.tabIndex = tabIndex;
        field.UnregisterCallback<KeyDownEvent>(HandlePasswordFieldKeyDown, TrickleDown.TrickleDown);
        field.RegisterCallback<KeyDownEvent>(HandlePasswordFieldKeyDown, TrickleDown.TrickleDown);
    }

    // Kept for LoginController compatibility. The active session ID remains the source of truth.
    public void SetupProfileData(S_Enseignant teacher)
    {
        if (teacher != null && teacher.IdEnseignant > 0 &&
            teacher.IdEnseignant != TeacherSession.CurrentTeacherId)
        {
            activeTeacherProfile = null;
            SetProfileValues("Unknown First Name", "Unknown Last Name", "Email unavailable", "Teacher");
            SetProfileStatus("The active account could not be verified. Please sign in again.");
            updatePasswordButton?.SetEnabled(false);
            return;
        }

        RefreshProfileData();
    }

    public void RefreshProfileData()
    {
        SetProfileValues("Loading...", "Loading...", "Loading...", "Teacher");
        SetProfileStatus(string.Empty);

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
        {
            activeTeacherProfile = null;
            Debug.LogError("[ACCOUNT UI] Cannot load profile because CurrentTeacherId is invalid: " + teacherId);
            if (firstNameLabel != null)
                firstNameLabel.text = "Session Error";
            SetProfileValue(lastNameLabel, "Sign in required", "Sign in required");
            SetProfileValue(emailLabel, "Sign in required", "Sign in required");
            SetProfileValue(roleLabel, "Teacher", "Teacher");
            SetProfileStatus("Sign in to view your account details.");
            updatePasswordButton?.SetEnabled(false);
            return;
        }

        if (string.IsNullOrEmpty(connectionString))
        {
            activeTeacherProfile = null;
            SetProfileValues("Unknown First Name", "Unknown Last Name", "Email unavailable", "Teacher");
            SetProfileStatus("Account data is unavailable. Please try again.");
            updatePasswordButton?.SetEnabled(false);
            return;
        }
        try
        {
            string firstName;
            string lastName;
            string email;

            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = @"
                        SELECT prenom, nom, courriel
                        FROM Enseignant
                        WHERE idEnseignant = @teacherId;";
                    command.Parameters.AddWithValue("@teacherId", teacherId);

                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        if (!reader.Read())
                        {
                            activeTeacherProfile = null;
                            SetProfileValues("Unknown First Name", "Unknown Last Name", "Email unavailable", "Teacher");
                            SetProfileStatus("Account details could not be loaded. Please sign in again.");
                            updatePasswordButton?.SetEnabled(false);
                            return;
                        }

                        firstName = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                        lastName = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                        email = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                    }
                }
            }

            activeTeacherProfile = new S_Enseignant
            {
                IdEnseignant = teacherId,
                Prenom = string.IsNullOrWhiteSpace(firstName) ? "Unknown First Name" : firstName.Trim(),
                Nom = string.IsNullOrWhiteSpace(lastName) ? "Unknown Last Name" : lastName.Trim(),
                Courriel = string.IsNullOrWhiteSpace(email) ? "Email unavailable" : email.Trim()
            };

            SetProfileValues(activeTeacherProfile.Prenom, activeTeacherProfile.Nom,
                activeTeacherProfile.Courriel, "Teacher");
            SetProfileStatus(string.Empty);
            updatePasswordButton?.SetEnabled(true);
            Debug.Log("[ACCOUNT] Profile loaded successfully.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[ACCOUNT UI] SQLite Query Failed: " + exception.ToString());
            activeTeacherProfile = null;
            SetProfileValues("Profile unavailable", "Profile unavailable", "Profile unavailable", "Teacher");
            SetProfileStatus("Account details could not be loaded. Please try again.");
            updatePasswordButton?.SetEnabled(false);
        }
    }

    private static void SetProfileValue(Label label, string value, string fallback)
    {
        if (label == null)
            return;

        label.text = string.IsNullOrWhiteSpace(value) ? fallback : value;
        label.style.display = DisplayStyle.Flex;
        label.style.visibility = Visibility.Visible;
        label.style.minHeight = 20;
    }

    private void SetProfileValues(string firstName, string lastName, string email, string role)
    {
        SetProfileValue(firstNameLabel, firstName, "Unknown First Name");
        SetProfileValue(lastNameLabel, lastName, "Unknown Last Name");
        SetProfileValue(emailLabel, email, "Email unavailable");
        SetProfileValue(roleLabel, role, "Teacher");
    }

    private void HandlePasswordFieldKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
            return;

        evt.StopPropagation();
        HandlePasswordUpdate();
    }

    private void HandlePasswordUpdate()
    {
        if (isUpdatingPassword || updatePasswordButton == null ||
            currentPasswordField == null || newPasswordField == null || confirmPasswordField == null)
            return;

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || activeTeacherProfile == null || activeTeacherProfile.IdEnseignant != teacherId)
        {
            SetStatus("Your session has expired. Please sign in again.", false);
            return;
        }

        string currentPassword = currentPasswordField.value ?? string.Empty;
        string newPassword = newPasswordField.value ?? string.Empty;
        string confirmPassword = confirmPasswordField.value ?? string.Empty;

        if (string.IsNullOrWhiteSpace(currentPassword) ||
            string.IsNullOrWhiteSpace(newPassword) ||
            string.IsNullOrWhiteSpace(confirmPassword))
        {
            SetStatus("Please complete all password fields.", false);
            currentPasswordField.Focus();
            return;
        }

        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
        {
            SetStatus("The new passwords do not match.", false);
            confirmPasswordField.Focus();
            return;
        }

        if (newPassword.Length < 8)
        {
            SetStatus("The new password must be at least 8 characters long.", false);
            newPasswordField.Focus();
            return;
        }

        isUpdatingPassword = true;
        updatePasswordButton.SetEnabled(false);
        string originalButtonText = updatePasswordButton.text;
        updatePasswordButton.text = "Updating...";
        SetStatus(string.Empty, false);

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction transaction = connection.BeginTransaction())
                {
                    string storedHash;
                    using (SqliteCommand getCredential = connection.CreateCommand())
                    {
                        getCredential.Transaction = transaction;
                        getCredential.CommandText = @"
                            SELECT motDePasseHash
                            FROM Enseignant
                            WHERE idEnseignant = @teacherId;";
                        getCredential.Parameters.AddWithValue("@teacherId", teacherId);
                        object result = getCredential.ExecuteScalar();
                        storedHash = result == null || result == DBNull.Value ? null : Convert.ToString(result);
                    }

                    if (string.IsNullOrEmpty(storedHash) || !PasswordSecurity.Verify(currentPassword, storedHash))
                    {
                        SetStatus("The current password is incorrect.", false);
                        currentPasswordField.value = string.Empty;
                        currentPasswordField.Focus();
                        return;
                    }

                    string newPasswordHash = PasswordSecurity.Hash(newPassword);
                    using (SqliteCommand updateCredential = connection.CreateCommand())
                    {
                        updateCredential.Transaction = transaction;
                        updateCredential.CommandText = @"
                            UPDATE Enseignant
                            SET motDePasseHash = @newHash
                            WHERE idEnseignant = @teacherId
                              AND motDePasseHash = @currentHash;";
                        updateCredential.Parameters.AddWithValue("@newHash", newPasswordHash);
                        updateCredential.Parameters.AddWithValue("@teacherId", teacherId);
                        updateCredential.Parameters.AddWithValue("@currentHash", storedHash);

                        if (updateCredential.ExecuteNonQuery() != 1)
                        {
                            SetStatus("The account changed before the password could be updated. Please try again.", false);
                            return;
                        }
                    }

                    if (TeacherSession.CurrentTeacherId != teacherId)
                    {
                        SetStatus("Your session changed. Please sign in again.", false);
                        return;
                    }

                    transaction.Commit();
                }
            }

            ClearPasswordFields();
            SetStatus("Password updated successfully.", true);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetStatus("An error occurred while updating the password. Please try again.", false);
        }
        finally
        {
            isUpdatingPassword = false;
            if (updatePasswordButton != null)
            {
                updatePasswordButton.text = originalButtonText;
                updatePasswordButton.SetEnabled(activeTeacherProfile != null &&
                    TeacherSession.CurrentTeacherId == activeTeacherProfile.IdEnseignant);
            }
        }
    }

    private void SetProfileStatus(string message)
    {
        if (profileStatusLabel == null)
            return;

        profileStatusLabel.text = message ?? string.Empty;
        profileStatusLabel.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private void SetStatus(string message, bool success)
    {
        if (passwordStatusLabel == null)
            return;

        bool hasMessage = !string.IsNullOrEmpty(message);
        passwordStatusLabel.text = message ?? string.Empty;
        passwordStatusLabel.style.display = hasMessage ? DisplayStyle.Flex : DisplayStyle.None;
        passwordStatusLabel.EnableInClassList("status-success", hasMessage && success);
        passwordStatusLabel.EnableInClassList("status-error", hasMessage && !success);
    }

    private void ClearPasswordFields()
    {
        if (currentPasswordField != null)
            currentPasswordField.value = string.Empty;
        if (newPasswordField != null)
            newPasswordField.value = string.Empty;
        if (confirmPasswordField != null)
            confirmPasswordField.value = string.Empty;
    }
}
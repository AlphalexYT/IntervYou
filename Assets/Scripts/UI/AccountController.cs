using System;
using System.Collections;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;

public class AccountController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private TextField firstNameField;
    private TextField lastNameField;
    private TextField emailField;
    private TextField roleField;
    private Label profileStatusLabel;
    private Label passwordStatusLabel;
    private TextField currentPasswordField;
    private TextField newPasswordField;
    private TextField confirmPasswordField;
    private Button saveProfileButton;
    private Button updatePasswordButton;
    private string connectionString;
    private S_Enseignant activeTeacherProfile;
    private NavigationController navigationController;
    private AccountRecoverySection recoverySection;
    private bool isSavingProfile;
    private bool isUpdatingPassword;
    private Coroutine profileToastHideRoutine;
    private Coroutine passwordToastHideRoutine;

    private void OnEnable()
    {
        if (rootVisualElement != null)
        {
            if (TeacherSession.IsAuthenticated)
                RefreshProfileData();
            return;
        }

        UIDocument document = GetComponent<UIDocument>();
        if (document != null && document.rootVisualElement != null)
            Initialize(document.rootVisualElement);
    }

    private void OnDisable()
    {
        if (profileToastHideRoutine != null)
        {
            StopCoroutine(profileToastHideRoutine);
            profileToastHideRoutine = null;
        }

        if (passwordToastHideRoutine != null)
        {
            StopCoroutine(passwordToastHideRoutine);
            passwordToastHideRoutine = null;
        }
    }
    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

        firstNameField = root.Q<TextField>("lbl-profile-firstname");
        lastNameField = root.Q<TextField>("lbl-profile-lastname");
        emailField = root.Q<TextField>("lbl-profile-email");
        roleField = root.Q<TextField>("account-role-label");
        profileStatusLabel = root.Q<Label>("account-profile-status-label");
        currentPasswordField = root.Q<TextField>("current-password-field");
        newPasswordField = root.Q<TextField>("new-password-field");
        confirmPasswordField = root.Q<TextField>("confirm-password-field");
        passwordStatusLabel = root.Q<Label>("password-status-label");
        saveProfileButton = root.Q<Button>("btn-save-profile");
        updatePasswordButton = root.Q<Button>("btn-update-password");
        navigationController = GetComponent<NavigationController>();
        recoverySection = new AccountRecoverySection(root);

        if (firstNameField == null || lastNameField == null || emailField == null)
            Debug.LogError("[ACCOUNT] Profile fields are missing. Check AccountView.uxml names.");

        BindProfileField(firstNameField, 0);
        BindProfileField(lastNameField, 1);
        BindProfileField(emailField, 2);
        if (roleField != null)
        {
            roleField.tabIndex = 3;
            roleField.SetEnabled(false);
        }

        if (saveProfileButton != null)
        {
            saveProfileButton.tabIndex = 4;
            saveProfileButton.clicked -= HandleProfileSave;
            saveProfileButton.clicked += HandleProfileSave;
        }
        else
        {
            Debug.LogError("[ACCOUNT] Profile button 'btn-save-profile' was not found.");
        }

        BindPasswordField(currentPasswordField, 5);
        BindPasswordField(newPasswordField, 6);
        BindPasswordField(confirmPasswordField, 7);

        if (updatePasswordButton != null)
        {
            updatePasswordButton.tabIndex = 8;
            updatePasswordButton.clicked -= HandlePasswordUpdate;
            updatePasswordButton.clicked += HandlePasswordUpdate;
        }
        else
        {
            Debug.LogError("[ACCOUNT] Password button 'btn-update-password' was not found.");
        }

        SetStatus(string.Empty, false);
        if (TeacherSession.IsAuthenticated)
            RefreshProfileData();
        else
        {
            SetProfileValues("Loading...", "Loading...", "Loading...", "Teacher");
            SetProfileStatus(string.Empty);
            saveProfileButton?.SetEnabled(false);
            updatePasswordButton?.SetEnabled(false);
        }
    }

    private void BindProfileField(TextField field, int tabIndex)
    {
        if (field == null)
            return;

        field.tabIndex = tabIndex;
        field.UnregisterCallback<KeyDownEvent>(HandleProfileFieldKeyDown, TrickleDown.TrickleDown);
        field.RegisterCallback<KeyDownEvent>(HandleProfileFieldKeyDown, TrickleDown.TrickleDown);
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
            saveProfileButton?.SetEnabled(false);
            updatePasswordButton?.SetEnabled(false);
            return;
        }

        RefreshProfileData();
    }

    public void RefreshProfileData()
    {
        SetProfileValues("Loading...", "Loading...", "Loading...", "Teacher");
        SetProfileStatus(string.Empty);
        recoverySection?.Refresh();

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
        {
            activeTeacherProfile = null;
            Debug.LogWarning("Account view refreshed but CurrentTeacherId is missing");
            SetProfileStatus("Sign in to view your account details.");
            saveProfileButton?.SetEnabled(false);
            updatePasswordButton?.SetEnabled(false);
            return;
        }

        if (string.IsNullOrEmpty(connectionString))
        {
            activeTeacherProfile = null;
            SetProfileValues("Unknown First Name", "Unknown Last Name", "Email unavailable", "Teacher");
            SetProfileStatus("Account data is unavailable. Please try again.");
            saveProfileButton?.SetEnabled(false);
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
                            saveProfileButton?.SetEnabled(false);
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
            saveProfileButton?.SetEnabled(true);
            updatePasswordButton?.SetEnabled(true);
            Debug.Log("[ACCOUNT] Profile loaded successfully.");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            activeTeacherProfile = null;
            SetProfileValues("Unknown First Name", "Unknown Last Name", "Email unavailable", "Teacher");
            SetProfileStatus("Account details could not be loaded. Please try again.");
            saveProfileButton?.SetEnabled(false);
            updatePasswordButton?.SetEnabled(false);
        }
    }

    private static void SetProfileValue(TextField field, string value, string fallback)
    {
        if (field == null)
            return;

        field.value = string.IsNullOrWhiteSpace(value) ? fallback : value;
        field.style.display = DisplayStyle.Flex;
        field.style.visibility = Visibility.Visible;
        field.style.minHeight = 42;
    }

    private void SetProfileValues(string firstName, string lastName, string email, string role)
    {
        SetProfileValue(firstNameField, firstName, "Unknown First Name");
        SetProfileValue(lastNameField, lastName, "Unknown Last Name");
        SetProfileValue(emailField, email, "Email unavailable");
        SetProfileValue(roleField, role, "Teacher");
    }

    private void HandleProfileFieldKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
            return;

        evt.StopPropagation();
        HandleProfileSave();
    }

    private void HandleProfileSave()
    {
        if (isSavingProfile || saveProfileButton == null ||
            firstNameField == null || lastNameField == null || emailField == null)
            return;

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || activeTeacherProfile == null || activeTeacherProfile.IdEnseignant != teacherId)
        {
            SetProfileStatus("Your session has expired. Please sign in again.");
            return;
        }

        string firstName = (firstNameField.value ?? string.Empty).Trim();
        string lastName = (lastNameField.value ?? string.Empty).Trim();
        string email = (emailField.value ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(firstName) ||
            string.IsNullOrWhiteSpace(lastName) ||
            string.IsNullOrWhiteSpace(email))
        {
            SetProfileStatus("Please complete your first name, last name, and email address.");
            return;
        }

        if (!IsValidEmail(email))
        {
            SetProfileStatus("Enter a valid email address.");
            emailField.Focus();
            return;
        }

        isSavingProfile = true;
        saveProfileButton.SetEnabled(false);
        string originalButtonText = saveProfileButton.text;
        saveProfileButton.text = "Saving...";
        SetProfileStatus(string.Empty);

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction transaction = connection.BeginTransaction())
                {
                    using (SqliteCommand duplicateEmail = connection.CreateCommand())
                    {
                        duplicateEmail.Transaction = transaction;
                        duplicateEmail.CommandText = @"
                            SELECT COUNT(*)
                            FROM Enseignant
                            WHERE lower(courriel) = lower(@email)
                              AND idEnseignant <> @teacherId;";
                        duplicateEmail.Parameters.AddWithValue("@email", email);
                        duplicateEmail.Parameters.AddWithValue("@teacherId", teacherId);

                        if (Convert.ToInt32(duplicateEmail.ExecuteScalar()) > 0)
                        {
                            SetProfileStatus("This email address is already used by another account.");
                            emailField.Focus();
                            return;
                        }
                    }

                    using (SqliteCommand updateProfile = connection.CreateCommand())
                    {
                        updateProfile.Transaction = transaction;
                        updateProfile.CommandText = @"
                            UPDATE Enseignant
                            SET prenom = @firstName,
                                nom = @lastName,
                                courriel = @email
                            WHERE idEnseignant = @teacherId;";
                        updateProfile.Parameters.AddWithValue("@firstName", firstName);
                        updateProfile.Parameters.AddWithValue("@lastName", lastName);
                        updateProfile.Parameters.AddWithValue("@email", email);
                        updateProfile.Parameters.AddWithValue("@teacherId", teacherId);

                        if (updateProfile.ExecuteNonQuery() != 1)
                        {
                            SetProfileStatus("Your profile could not be saved. Please sign in again.");
                            return;
                        }
                    }

                    if (TeacherSession.CurrentTeacherId != teacherId)
                    {
                        SetProfileStatus("Your session changed. Please sign in again.");
                        return;
                    }

                    transaction.Commit();
                }
            }

            activeTeacherProfile.Prenom = firstName;
            activeTeacherProfile.Nom = lastName;
            activeTeacherProfile.Courriel = email;
            navigationController?.UpdateTeacherHeader(activeTeacherProfile);
            SetProfileStatus("Profile changes saved successfully.", true);
        }
        catch (SqliteException exception)
        {
            Debug.LogException(exception);
            SetProfileStatus(exception.SqliteErrorCode == 19
                ? "That email address is already in use."
                : "An error occurred while saving your profile. Please try again.");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetProfileStatus("An error occurred while saving your profile. Please try again.");
        }
        finally
        {
            isSavingProfile = false;
            if (saveProfileButton != null)
            {
                saveProfileButton.text = originalButtonText;
                saveProfileButton.SetEnabled(activeTeacherProfile != null &&
                    TeacherSession.CurrentTeacherId == activeTeacherProfile.IdEnseignant);
            }
        }
    }

    private static bool IsValidEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        int at = email.IndexOf('@');
        int dot = email.LastIndexOf('.');
        return at > 0 && dot > at + 1 && dot < email.Length - 1;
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

    private void SetProfileStatus(string message, bool success = false)
    {
        if (profileToastHideRoutine != null)
        {
            StopCoroutine(profileToastHideRoutine);
            profileToastHideRoutine = null;
        }

        if (profileStatusLabel == null)
            return;

        bool hasMessage = !string.IsNullOrEmpty(message);
        profileStatusLabel.text = message ?? string.Empty;
        profileStatusLabel.style.display = hasMessage ? DisplayStyle.Flex : DisplayStyle.None;
        profileStatusLabel.EnableInClassList("status-success", hasMessage && success);
        profileStatusLabel.EnableInClassList("status-error", hasMessage && !success);

        if (hasMessage && success)
            profileToastHideRoutine = StartCoroutine(HideProfileToastAfterDelay());
    }

    private IEnumerator HideProfileToastAfterDelay()
    {
        yield return new WaitForSecondsRealtime(3f);
        profileToastHideRoutine = null;
        SetProfileStatus(string.Empty);
    }

    private void SetStatus(string message, bool success)
    {
        if (passwordToastHideRoutine != null)
        {
            StopCoroutine(passwordToastHideRoutine);
            passwordToastHideRoutine = null;
        }

        if (passwordStatusLabel == null)
            return;

        bool hasMessage = !string.IsNullOrEmpty(message);
        passwordStatusLabel.text = message ?? string.Empty;
        passwordStatusLabel.style.display = hasMessage ? DisplayStyle.Flex : DisplayStyle.None;
        passwordStatusLabel.EnableInClassList("status-success", hasMessage && success);
        passwordStatusLabel.EnableInClassList("status-error", hasMessage && !success);

        if (hasMessage && success)
            passwordToastHideRoutine = StartCoroutine(HidePasswordToastAfterDelay());
    }

    private IEnumerator HidePasswordToastAfterDelay()
    {
        yield return new WaitForSecondsRealtime(3f);
        passwordToastHideRoutine = null;
        SetStatus(string.Empty, false);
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
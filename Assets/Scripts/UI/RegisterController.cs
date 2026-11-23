using System;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;

public class RegisterController : MonoBehaviour
{
    private static readonly Regex BusinessEmailPattern = new Regex(
        @"^[A-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[A-Z0-9](?:[A-Z0-9-]{0,61}[A-Z0-9])?(?:\.[A-Z0-9](?:[A-Z0-9-]{0,61}[A-Z0-9])?)+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private TextField firstNameField;
    private TextField lastNameField;
    private TextField emailField;
    private TextField passwordField;
    private TextField confirmPasswordField;
    private TextField accessCodeField;
    private DropdownField questionField;
    private TextField answerField;
    private Label errorLabel;
    private Button registerButton;
    private VisualElement registerView;
    private VisualElement rootVisualElement;
    private NavigationController navigationController;
    private LoginController loginController;
    private string connectionString;
    private bool isRegistering;
    private const string ChooseQuestionText = "Choose a question...";

    public void Initialize(VisualElement root, NavigationController nav)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        navigationController = nav;
        loginController = GetComponent<LoginController>();
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

        firstNameField = root.Q<TextField>("reg-firstname-field");
        lastNameField = root.Q<TextField>("reg-lastname-field");
        emailField = root.Q<TextField>("reg-email-field");
        passwordField = root.Q<TextField>("reg-password-field");
        confirmPasswordField = root.Q<TextField>("reg-confirm-field");
        accessCodeField = root.Q<TextField>("reg-access-code-field");
        questionField = root.Q<DropdownField>("reg-question-field");
        answerField = root.Q<TextField>("reg-answer-field");
        if (questionField != null)
        {
            questionField.choices = new System.Collections.Generic.List<string>(TeacherRecoveryService.Questions);
            questionField.SetValueWithoutNotify(ChooseQuestionText);
        }
        errorLabel = root.Q<Label>("reg-error-label");
        registerButton = root.Q<Button>("register-action-button");
        registerView = root.Q<VisualElement>("register-view");

        if (registerButton != null)
        {
            registerButton.clicked -= HandleRegister;
            registerButton.clicked += HandleRegister;
        }
        else
        {
            Debug.LogError("[REGISTER] UXML element 'register-action-button' was not found.");
        }

        BindSubmitKey(firstNameField);
        BindSubmitKey(lastNameField);
        BindSubmitKey(emailField);
        BindSubmitKey(passwordField);
        BindSubmitKey(confirmPasswordField);
        BindSubmitKey(answerField);
        BindSubmitKey(accessCodeField);
        SetError(string.Empty);
    }

    private void BindSubmitKey(TextField field)
    {
        if (field == null)
            return;

        field.UnregisterCallback<KeyDownEvent>(HandleSubmitKey, TrickleDown.TrickleDown);
        field.RegisterCallback<KeyDownEvent>(HandleSubmitKey, TrickleDown.TrickleDown);
    }

    private void HandleSubmitKey(KeyDownEvent evt)
    {
        if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
            return;

        evt.StopPropagation();
        HandleRegister();
    }

    private void HandleRegister()
    {
        if (isRegistering)
            return;

        if (firstNameField == null || lastNameField == null || emailField == null ||
            passwordField == null || confirmPasswordField == null || registerButton == null)
        {
            SetError("The registration form could not be initialized. Please reopen this screen.");
            return;
        }

        string firstName = firstNameField.value == null ? string.Empty : firstNameField.value.Trim();
        string lastName = lastNameField.value == null ? string.Empty : lastNameField.value.Trim();
        string email = emailField.value == null ? string.Empty : emailField.value.Trim();
        string password = passwordField.value ?? string.Empty;
        string confirmPassword = confirmPasswordField.value ?? string.Empty;

        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName) ||
            string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(confirmPassword))
        {
            SetError("Please fill in all fields.");
            FocusFirstEmptyField(firstName, lastName, email, password, confirmPassword);
            return;
        }

        if (email.Length > 254 || !BusinessEmailPattern.IsMatch(email))
        {
            SetError("Please enter a valid business email address.");
            emailField.Focus();
            return;
        }

        if (password.Length < 8)
        {
            SetError("Password must be at least 8 characters long.");
            passwordField.Focus();
            return;
        }

        if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
        {
            SetError("Passwords do not match.");
            confirmPasswordField.Focus();
            return;
        }

        // The security question is what lets the teacher reset a forgotten password later (rule checked by the service).
        string question = questionField != null ? questionField.value : null;
        string answer = answerField != null ? answerField.value ?? string.Empty : string.Empty;
        string invalidQuestion = TeacherRecoveryService.ValidateQuestion(question, answer);
        if (invalidQuestion.Length > 0)
        {
            SetError(invalidQuestion);
            if (Array.IndexOf(TeacherRecoveryService.Questions, question) < 0) questionField?.Focus();
            else answerField?.Focus();
            return;
        }

        // Only teachers may create an account: the school's access code is required (checked against its hash).
        string accessCode = accessCodeField != null ? accessCodeField.value ?? string.Empty : string.Empty;
        switch (TeacherAccessCode.Verify(accessCode))
        {
            case TeacherAccessCode.Result.NotConfigured:
                SetError("Teacher sign-up is not set up on this computer. Ask your school's Interv_You administrator.");
                return;
            case TeacherAccessCode.Result.Locked:
                SetError("Too many wrong access codes. Try again in " + TeacherAccessCode.LockSecondsLeft + " seconds.");
                accessCodeField?.SetValueWithoutNotify(string.Empty);
                return;
            case TeacherAccessCode.Result.Invalid:
                SetError(string.IsNullOrWhiteSpace(accessCode)
                    ? "Enter the teacher access code provided by your school."
                    : "This teacher access code is not valid.");
                accessCodeField?.SetValueWithoutNotify(string.Empty);
                accessCodeField?.Focus();
                return;
        }

        if (loginController == null || navigationController == null || string.IsNullOrEmpty(connectionString))
        {
            SetError("Registration is temporarily unavailable. Please try again.");
            return;
        }

        isRegistering = true;
        registerButton.SetEnabled(false);
        string originalButtonText = registerButton.text;
        registerButton.text = "Creating account...";
        SetError(string.Empty);

        bool accountCreated = false;
        string normalizedEmail = email.ToLowerInvariant();
        string passwordHash = null;
        int teacherId = 0;

        try
        {
            passwordHash = PasswordSecurity.Hash(password);
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction transaction = connection.BeginTransaction())
                {
                    using (SqliteCommand checkEmail = connection.CreateCommand())
                    {
                        checkEmail.Transaction = transaction;
                        checkEmail.CommandText = @"
                            SELECT COUNT(*)
                            FROM Enseignant
                            WHERE lower(courriel) = lower(@email);";
                        checkEmail.Parameters.AddWithValue("@email", normalizedEmail);

                        if (Convert.ToInt32(checkEmail.ExecuteScalar()) > 0)
                        {
                            SetError("This email address is already registered.");
                            emailField.Focus();
                            return;
                        }
                    }

                    // Persist only the PBKDF2-derived hash, never the plaintext password.
                    using (SqliteCommand insertTeacher = connection.CreateCommand())
                    {
                        insertTeacher.Transaction = transaction;
                        insertTeacher.CommandText = @"
                            INSERT INTO Enseignant(prenom, nom, courriel, motDePasseHash)
                            VALUES(@firstName, @lastName, @email, @passwordHash);";
                        insertTeacher.Parameters.AddWithValue("@firstName", firstName);
                        insertTeacher.Parameters.AddWithValue("@lastName", lastName);
                        insertTeacher.Parameters.AddWithValue("@email", normalizedEmail);
                        insertTeacher.Parameters.AddWithValue("@passwordHash", passwordHash);
                        insertTeacher.ExecuteNonQuery();
                    }

                    using (SqliteCommand getTeacherId = connection.CreateCommand())
                    {
                        getTeacherId.Transaction = transaction;
                        getTeacherId.CommandText = "SELECT last_insert_rowid();";
                        teacherId = Convert.ToInt32(getTeacherId.ExecuteScalar());
                    }

                    // Same transaction: the account never exists without its security question.
                    TeacherRecoveryService.SaveQuestion(connection, transaction, teacherId, question, answer);

                    transaction.Commit();
                    accountCreated = true;
                }
            }

            S_Enseignant teacher = new S_Enseignant
            {
                IdEnseignant = teacherId,
                Prenom = firstName,
                Nom = lastName,
                Courriel = normalizedEmail,
                MotDePasseHash = passwordHash
            };

            loginController.CompleteTeacherSession(teacher);
            if (registerView != null)
                registerView.style.display = DisplayStyle.None;
            ClearForm();
        }
        catch (SqliteException exception)
        {
            Debug.LogError("[REGISTER] SQLite registration/setup failed with error code " + exception.SqliteErrorCode + ":\n" + exception);
            SetError(accountCreated
                ? "Your account was created, but workspace setup could not be completed. Please sign in or contact support."
                : exception.SqliteErrorCode == 19
                    ? "This email address is already registered."
                    : "An account could not be created. Please try again.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[REGISTER] Teacher registration/setup failed:\n" + exception);
            SetError(accountCreated
                ? "Your account was created, but workspace setup could not be completed. Please sign in or contact support."
                : "An account could not be created. Please try again.");
        }
        finally
        {
            isRegistering = false;
            if (registerButton != null)
            {
                registerButton.text = originalButtonText;
                registerButton.SetEnabled(true);
            }
        }
    }

    private void FocusFirstEmptyField(string firstName, string lastName, string email, string password, string confirmPassword)
    {
        if (string.IsNullOrWhiteSpace(firstName)) firstNameField?.Focus();
        else if (string.IsNullOrWhiteSpace(lastName)) lastNameField?.Focus();
        else if (string.IsNullOrWhiteSpace(email)) emailField?.Focus();
        else if (string.IsNullOrWhiteSpace(password)) passwordField?.Focus();
        else confirmPasswordField?.Focus();
    }

    private void SetError(string message)
    {
        if (errorLabel == null)
            return;

        errorLabel.text = message ?? string.Empty;
        bool hasError = !string.IsNullOrEmpty(errorLabel.text);
        errorLabel.style.display = hasError ? DisplayStyle.Flex : DisplayStyle.None;
        errorLabel.EnableInClassList("status-error", hasError);
    }

    private void ClearForm()
    {
        if (firstNameField != null) firstNameField.value = string.Empty;
        if (lastNameField != null) lastNameField.value = string.Empty;
        if (emailField != null) emailField.value = string.Empty;
        if (passwordField != null) passwordField.value = string.Empty;
        if (confirmPasswordField != null) confirmPasswordField.value = string.Empty;
        if (accessCodeField != null) accessCodeField.value = string.Empty;
        questionField?.SetValueWithoutNotify(ChooseQuestionText);
        if (answerField != null) answerField.value = string.Empty;
        SetError(string.Empty);
    }
}
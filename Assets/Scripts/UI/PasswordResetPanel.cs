using System;
using UnityEngine;
using UnityEngine.UIElements;

// "Forgot password?" card of the teacher sign-in screen (LoginView.uxml).
// The teacher proves who they are with the security question or the school's access code;
// the rules are in TeacherRecoveryService.
public class PasswordResetPanel
{
    private readonly VisualElement loginBox, resetBox;
    private readonly TextField loginEmailField, emailField, secretField, newPasswordField, confirmField;
    private readonly Label secretLabel, questionLabel, hintLabel, errorLabel;
    private readonly Button questionOption, codeOption;
    private readonly Action<string> onPasswordChanged;
    private readonly TeacherRecoveryService service = new TeacherRecoveryService();
    private bool useAccessCode;

    // onOpen: called when the card opens; onPasswordChanged: message to show on the sign-in card.
    public PasswordResetPanel(VisualElement root, Action onOpen, Action<string> onPasswordChanged)
    {
        this.onPasswordChanged = onPasswordChanged;
        loginBox = root.Q("login-box");
        resetBox = root.Q("reset-box");
        loginEmailField = root.Q<TextField>("email-field");
        emailField = root.Q<TextField>("reset-email-field");
        secretField = root.Q<TextField>("reset-secret-field");
        newPasswordField = root.Q<TextField>("reset-new-password-field");
        confirmField = root.Q<TextField>("reset-confirm-password-field");
        secretLabel = root.Q<Label>("reset-secret-label");
        questionLabel = root.Q<Label>("reset-question-text");
        hintLabel = root.Q<Label>("reset-secret-hint");
        errorLabel = root.Q<Label>("reset-error-label");
        questionOption = root.Q<Button>("reset-method-question");
        codeOption = root.Q<Button>("reset-method-code");

        root.Q<Button>("forgot-password-link").clicked += () =>
        {
            onOpen();
            Open();
        };
        root.Q<Button>("reset-back-link").clicked += Close;
        questionOption.clicked += () => SetMethod(false);
        codeOption.clicked += () => SetMethod(true);
        root.Q<Button>("reset-submit-button").clicked += Submit;
        emailField.RegisterValueChangedCallback(e => RefreshQuestion());
    }

    private void Open()
    {
        ClearFields();
        emailField.value = loginEmailField.value.Trim();
        SetMethod(false);
        UI.Show(loginBox, false);
        UI.Show(resetBox, true);
    }

    private void Close()
    {
        ClearFields();
        UI.Show(resetBox, false);
        UI.Show(loginBox, true);
    }

    private void SetMethod(bool accessCode)
    {
        useAccessCode = accessCode;
        questionOption.EnableInClassList("reset-method-option--active", !accessCode);
        codeOption.EnableInClassList("reset-method-option--active", accessCode);
        secretField.value = "";
        secretField.isPasswordField = accessCode;
        secretLabel.text = accessCode ? "School teacher access code" : "Your security question";
        hintLabel.text = accessCode
            ? "The code your school gives to teachers (the same one used to create an account)."
            : "Write your answer. If you never chose a question, use the school access code.";
        RefreshQuestion();
        ShowError(null);
    }

    private void RefreshQuestion()
    {
        UI.Show(questionLabel, !useAccessCode);
        if (useAccessCode)
            return;
        string question = emailField.value.Trim() == "" ? null : service.QuestionForEmail(emailField.value);
        questionLabel.text = question ?? "Enter the e-mail of your account above to see your question.";
    }

    private void Submit()
    {
        string email = emailField.value.Trim();
        string error = useAccessCode
            ? service.ResetWithAccessCode(email, secretField.value, newPasswordField.value, confirmField.value)
            : service.ResetWithSecurityAnswer(email, secretField.value, newPasswordField.value, confirmField.value);
        if (error != null)
        {
            ShowError(error);
            secretField.value = "";
            return;
        }

        Close();
        loginEmailField.value = email;
        onPasswordChanged("Your password has been changed. Sign in with your new password.");
    }

    private void ClearFields()
    {
        foreach (TextField field in new[] { emailField, secretField, newPasswordField, confirmField })
            field.SetValueWithoutNotify("");
        ShowError(null);
    }

    private void ShowError(string message)
    {
        errorLabel.text = message ?? "";
        UI.Show(errorLabel, message != null);
        errorLabel.EnableInClassList("status-error", message != null);
    }
}

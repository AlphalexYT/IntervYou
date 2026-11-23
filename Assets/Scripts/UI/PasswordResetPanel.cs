using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// "Forgot password?" card of the teacher sign-in screen. Only the form lives here; every rule
/// (proof, password length, lock after failures) is enforced by TeacherRecoveryService.
/// Two ways to prove it is you, like the student path: the security question, or the school's teacher access code.
/// </summary>
public class PasswordResetPanel
{
    private enum Method { SecurityQuestion, AccessCode }

    private readonly VisualElement loginBox;
    private readonly VisualElement resetBox;
    private readonly TextField loginEmailField;
    private readonly TextField loginPasswordField;
    private readonly TextField emailField;
    private readonly TextField secretField;
    private readonly TextField newPasswordField;
    private readonly TextField confirmPasswordField;
    private readonly Label secretLabel;
    private readonly Label questionLabel;
    private readonly Label secretHint;
    private readonly Label errorLabel;
    private readonly Button questionOption;
    private readonly Button codeOption;
    private readonly Button submitButton;
    private readonly Action clearLoginError;
    private readonly Action<string> showLoginMessage;
    private readonly TeacherRecoveryService service = new TeacherRecoveryService();
    private Method method = Method.SecurityQuestion;
    private bool busy;

    public bool IsAvailable => loginBox != null && resetBox != null && submitButton != null;

    public PasswordResetPanel(VisualElement root, Action clearLoginError, Action<string> showLoginMessage = null)
    {
        this.clearLoginError = clearLoginError;
        this.showLoginMessage = showLoginMessage;
        loginBox = root.Q<VisualElement>("login-box");
        resetBox = root.Q<VisualElement>("reset-box");
        loginEmailField = root.Q<TextField>("email-field");
        loginPasswordField = root.Q<TextField>("password-field");
        emailField = root.Q<TextField>("reset-email-field");
        secretField = root.Q<TextField>("reset-secret-field");
        newPasswordField = root.Q<TextField>("reset-new-password-field");
        confirmPasswordField = root.Q<TextField>("reset-confirm-password-field");
        secretLabel = root.Q<Label>("reset-secret-label");
        questionLabel = root.Q<Label>("reset-question-text");
        secretHint = root.Q<Label>("reset-secret-hint");
        errorLabel = root.Q<Label>("reset-error-label");
        questionOption = root.Q<Button>("reset-method-question");
        codeOption = root.Q<Button>("reset-method-code");
        submitButton = root.Q<Button>("reset-submit-button");

        if (!IsAvailable || emailField == null || secretField == null || questionOption == null || codeOption == null)
        {
            Debug.LogError("[RESET] LoginView.uxml: the reset card elements were not found.");
            submitButton = null;
            return;
        }

        Bind(root.Q<Button>("forgot-password-link"), ShowReset);
        Bind(root.Q<Button>("reset-back-link"), ShowSignIn);
        Bind(questionOption, () => SetMethod(Method.SecurityQuestion));
        Bind(codeOption, () => SetMethod(Method.AccessCode));
        Bind(submitButton, Submit);
        // The question follows the e-mail as it is typed (an unknown e-mail gets a decoy question from the service).
        emailField.RegisterValueChangedCallback(evt => RefreshQuestion());
        foreach (TextField field in new[] { emailField, secretField, newPasswordField, confirmPasswordField })
            field?.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
                    return;
                evt.StopPropagation();
                Submit();
            }, TrickleDown.TrickleDown);
        SetError(string.Empty);
    }

    private static void Bind(Button button, Action action)
    {
        if (button != null)
            button.clicked += action;
    }

    public void ShowReset()
    {
        if (!IsAvailable)
            return;
        clearLoginError?.Invoke();
        ClearFields();
        emailField.SetValueWithoutNotify(loginEmailField?.value?.Trim() ?? string.Empty);
        SetMethod(Method.SecurityQuestion);
        loginBox.style.display = DisplayStyle.None;
        resetBox.style.display = DisplayStyle.Flex;
        (string.IsNullOrEmpty(emailField.value) ? emailField : secretField).Focus();
    }

    public void ShowSignIn()
    {
        if (!IsAvailable)
            return;
        ClearFields();
        resetBox.style.display = DisplayStyle.None;
        loginBox.style.display = DisplayStyle.Flex;
    }

    private void SetMethod(Method value)
    {
        method = value;
        questionOption.EnableInClassList("reset-method-option--active", value == Method.SecurityQuestion);
        codeOption.EnableInClassList("reset-method-option--active", value == Method.AccessCode);
        secretField.value = string.Empty;
        secretField.isPasswordField = value == Method.AccessCode;
        if (secretLabel != null)
            secretLabel.text = value == Method.SecurityQuestion ? "Your security question" : "School teacher access code";
        if (secretHint != null)
            secretHint.text = value == Method.SecurityQuestion
                ? "Write your answer. Capitals and accents are ignored. If you never chose a question, use the school access code."
                : "The code your school gives to teachers (the same one used to create an account).";
        RefreshQuestion();
        SetError(string.Empty);
    }

    private void RefreshQuestion()
    {
        if (questionLabel == null)
            return;
        bool show = method == Method.SecurityQuestion;
        questionLabel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (!show)
            return;
        string question = service.QuestionForEmail(emailField.value);
        questionLabel.text = question ?? "Enter your e-mail address above to see your question.";
    }

    private void Submit()
    {
        if (busy || !IsAvailable)
            return;
        busy = true;
        submitButton.SetEnabled(false);
        try
        {
            string email = emailField.value?.Trim() ?? string.Empty;
            RecoveryResult result = method == Method.SecurityQuestion
                ? service.ResetWithSecurityAnswer(email, secretField.value, newPasswordField.value, confirmPasswordField.value)
                : service.ResetWithAccessCode(email, secretField.value, newPasswordField.value, confirmPasswordField.value);

            if (!result.Success)
            {
                SetError(result.Error);
                secretField.value = string.Empty;
                return;
            }

            ShowSignIn();
            if (loginEmailField != null) loginEmailField.value = email;
            if (loginPasswordField != null)
            {
                loginPasswordField.value = string.Empty;
                loginPasswordField.Focus();
            }
            showLoginMessage?.Invoke("Your password has been changed. Sign in with your new password.");
        }
        finally
        {
            busy = false;
            submitButton.SetEnabled(true);
        }
    }

    private void ClearFields()
    {
        foreach (TextField field in new[] { emailField, secretField, newPasswordField, confirmPasswordField })
            field?.SetValueWithoutNotify(string.Empty);
        SetError(string.Empty);
    }

    private void SetError(string message)
    {
        if (errorLabel == null)
            return;
        errorLabel.text = message ?? string.Empty;
        bool visible = !string.IsNullOrEmpty(errorLabel.text);
        errorLabel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        errorLabel.EnableInClassList("status-error", visible);
    }
}

using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// "Forgot password?" card of the teacher sign-in screen. Only the form lives here; every rule
/// (proof, password length, lock after failures, new key) is enforced by TeacherRecoveryService.
/// </summary>
public class PasswordResetPanel
{
    private enum Method { RecoveryKey, AccessCode }

    private readonly VisualElement root;
    private readonly VisualElement loginBox;
    private readonly VisualElement resetBox;
    private readonly TextField loginEmailField;
    private readonly TextField loginPasswordField;
    private readonly TextField emailField;
    private readonly TextField secretField;
    private readonly TextField newPasswordField;
    private readonly TextField confirmPasswordField;
    private readonly Label secretLabel;
    private readonly Label secretHint;
    private readonly Label errorLabel;
    private readonly Button keyOption;
    private readonly Button codeOption;
    private readonly Button submitButton;
    private readonly Action clearLoginError;
    private readonly TeacherRecoveryService service = new TeacherRecoveryService();
    private Method method = Method.RecoveryKey;
    private bool busy;

    public bool IsAvailable => loginBox != null && resetBox != null && submitButton != null;

    public PasswordResetPanel(VisualElement root, Action clearLoginError)
    {
        this.root = root;
        this.clearLoginError = clearLoginError;
        loginBox = root.Q<VisualElement>("login-box");
        resetBox = root.Q<VisualElement>("reset-box");
        loginEmailField = root.Q<TextField>("email-field");
        loginPasswordField = root.Q<TextField>("password-field");
        emailField = root.Q<TextField>("reset-email-field");
        secretField = root.Q<TextField>("reset-secret-field");
        newPasswordField = root.Q<TextField>("reset-new-password-field");
        confirmPasswordField = root.Q<TextField>("reset-confirm-password-field");
        secretLabel = root.Q<Label>("reset-secret-label");
        secretHint = root.Q<Label>("reset-secret-hint");
        errorLabel = root.Q<Label>("reset-error-label");
        keyOption = root.Q<Button>("reset-method-key");
        codeOption = root.Q<Button>("reset-method-code");
        submitButton = root.Q<Button>("reset-submit-button");

        if (!IsAvailable)
        {
            Debug.LogError("[RESET] LoginView.uxml: the reset card elements were not found.");
            return;
        }

        Bind(root.Q<Button>("forgot-password-link"), ShowReset);
        Bind(root.Q<Button>("reset-back-link"), ShowSignIn);
        Bind(keyOption, () => SetMethod(Method.RecoveryKey));
        Bind(codeOption, () => SetMethod(Method.AccessCode));
        Bind(submitButton, Submit);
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
        emailField.value = loginEmailField?.value?.Trim() ?? string.Empty;
        SetMethod(Method.RecoveryKey);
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
        keyOption.EnableInClassList("reset-method-option--active", value == Method.RecoveryKey);
        codeOption.EnableInClassList("reset-method-option--active", value == Method.AccessCode);
        secretField.value = string.Empty;
        secretField.isPasswordField = value == Method.AccessCode;
        if (secretLabel != null)
            secretLabel.text = value == Method.RecoveryKey ? "Recovery key" : "School teacher access code";
        if (secretHint != null)
            secretHint.text = value == Method.RecoveryKey
                ? "The key you saved when you created your account, for example ABCD-EFGH-JKLM-NPQR."
                : "The code your school gives to teachers (the same one used to create an account).";
        SetError(string.Empty);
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
            RecoveryResult result = method == Method.RecoveryKey
                ? service.ResetWithRecoveryKey(email, secretField.value, newPasswordField.value, confirmPasswordField.value)
                : service.ResetWithAccessCode(email, secretField.value, newPasswordField.value, confirmPasswordField.value);

            if (!result.Success)
            {
                SetError(result.Error);
                secretField.value = string.Empty;
                return;
            }

            ShowSignIn();
            if (loginEmailField != null) loginEmailField.value = email;
            if (loginPasswordField != null) loginPasswordField.value = string.Empty;
            RecoveryKeyDialog.Show(root, result.NewRecoveryKey,
                "Your password has been changed. Your previous recovery key no longer works: save this new one, then sign in with your new password.",
                () => loginPasswordField?.Focus());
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

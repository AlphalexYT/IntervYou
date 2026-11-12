using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// "Recovery key" block of My account. Creating a key requires the current password; the rule is enforced
/// by TeacherRecoveryService.CreateKeyWithPassword, not by this form.
/// </summary>
public class AccountRecoverySection
{
    private static readonly Color OkColor = new Color32(22, 101, 52, 255);
    private static readonly Color MissingColor = new Color32(146, 64, 14, 255);
    private static readonly Color ErrorColor = new Color32(153, 27, 27, 255);

    private readonly VisualElement root;
    private readonly Label stateLabel;
    private readonly Label statusLabel;
    private readonly TextField passwordField;
    private readonly Button createButton;
    private readonly TeacherRecoveryService service = new TeacherRecoveryService();

    public AccountRecoverySection(VisualElement root)
    {
        this.root = root;
        stateLabel = root.Q<Label>("account-recovery-state");
        statusLabel = root.Q<Label>("recovery-status-label");
        passwordField = root.Q<TextField>("recovery-password-field");
        createButton = root.Q<Button>("btn-create-recovery-key");
        if (createButton == null || passwordField == null)
        {
            Debug.LogError("[ACCOUNT] AccountView.uxml: the recovery key section was not found.");
            return;
        }
        createButton.clicked += Create;
        passwordField.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
                return;
            evt.StopPropagation();
            Create();
        }, TrickleDown.TrickleDown);
        if (statusLabel != null)
        {
            statusLabel.style.whiteSpace = WhiteSpace.Normal;
            statusLabel.style.marginTop = 8;
            statusLabel.style.color = ErrorColor;
        }
        if (stateLabel != null)
        {
            stateLabel.style.whiteSpace = WhiteSpace.Normal;
            stateLabel.style.marginBottom = 8;
            stateLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
        }
        VisualElement section = root.Q<VisualElement>("account-recovery-section");
        if (section != null)
        {
            section.style.marginTop = 24;
            section.style.paddingTop = 20;
            section.style.borderTopWidth = 1;
            section.style.borderTopColor = (Color)new Color32(226, 232, 240, 255);
        }
    }

    public void Refresh()
    {
        if (createButton == null)
            return;
        passwordField.SetValueWithoutNotify(string.Empty);
        SetStatus(string.Empty);
        int teacherId = TeacherSession.CurrentTeacherId;
        createButton.SetEnabled(teacherId > 0);
        if (stateLabel == null)
            return;
        string createdAt = null;
        try
        {
            if (teacherId > 0)
                createdAt = service.KeyCreatedAt(teacherId);
        }
        catch (Exception exception)
        {
            Debug.LogError("[ACCOUNT] Recovery key state could not be read: " + exception.Message);
        }
        stateLabel.text = createdAt != null
            ? "A recovery key is active (created " + createdAt + ")."
            : "You have no recovery key yet. Create one now so you can reset a forgotten password.";
        stateLabel.style.color = createdAt != null ? OkColor : MissingColor;
    }

    private void Create()
    {
        RecoveryResult result = service.CreateKeyWithPassword(TeacherSession.CurrentTeacherId, passwordField.value);
        passwordField.SetValueWithoutNotify(string.Empty);
        if (!result.Success)
        {
            SetStatus(result.Error);
            return;
        }
        RecoveryKeyDialog.Show(root, result.NewRecoveryKey,
            "Your new recovery key is ready. The previous key no longer works.", Refresh);
    }

    private void SetStatus(string message)
    {
        if (statusLabel == null)
            return;
        statusLabel.text = message ?? string.Empty;
        statusLabel.style.display = string.IsNullOrEmpty(statusLabel.text) ? DisplayStyle.None : DisplayStyle.Flex;
    }
}

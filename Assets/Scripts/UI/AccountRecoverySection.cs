using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// "Security question" block of My account. Setting or changing the question requires the current password;
/// the rules are enforced by TeacherRecoveryService.SetQuestionWithPassword, not by this form.
/// </summary>
public class AccountRecoverySection
{
    private const string ChooseQuestionText = "Choose a question...";
    private static readonly Color OkColor = new Color32(22, 101, 52, 255);
    private static readonly Color MissingColor = new Color32(146, 64, 14, 255);
    private static readonly Color ErrorColor = new Color32(153, 27, 27, 255);

    private readonly Label stateLabel;
    private readonly Label statusLabel;
    private readonly DropdownField questionField;
    private readonly TextField answerField;
    private readonly TextField passwordField;
    private readonly Button saveButton;
    private readonly TeacherRecoveryService service = new TeacherRecoveryService();

    public AccountRecoverySection(VisualElement root)
    {
        stateLabel = root.Q<Label>("account-recovery-state");
        statusLabel = root.Q<Label>("recovery-status-label");
        questionField = root.Q<DropdownField>("recovery-question-field");
        answerField = root.Q<TextField>("recovery-answer-field");
        passwordField = root.Q<TextField>("recovery-password-field");
        saveButton = root.Q<Button>("btn-save-security-question");
        if (saveButton == null || passwordField == null || questionField == null || answerField == null)
        {
            Debug.LogError("[ACCOUNT] AccountView.uxml: the security question section was not found.");
            saveButton = null;
            return;
        }
        questionField.choices = new List<string>(TeacherRecoveryService.Questions);
        saveButton.clicked += Save;
        foreach (TextField field in new[] { answerField, passwordField })
            field.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
                    return;
                evt.StopPropagation();
                Save();
            }, TrickleDown.TrickleDown);
        if (statusLabel != null)
        {
            statusLabel.style.whiteSpace = WhiteSpace.Normal;
            statusLabel.style.marginTop = 8;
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
        if (saveButton == null)
            return;
        Refresh(clearStatus: true);
    }

    private void Refresh(bool clearStatus)
    {
        answerField.SetValueWithoutNotify(string.Empty);
        passwordField.SetValueWithoutNotify(string.Empty);
        if (clearStatus)
            SetStatus(string.Empty, false);
        int teacherId = TeacherSession.CurrentTeacherId;
        saveButton.SetEnabled(teacherId > 0);

        string question = null;
        string setOn = null;
        try
        {
            if (teacherId > 0)
                question = service.QuestionOf(teacherId, out setOn);
        }
        catch (Exception exception)
        {
            Debug.LogError("[ACCOUNT] Security question could not be read: " + exception.Message);
        }
        questionField.SetValueWithoutNotify(question ?? ChooseQuestionText);
        if (stateLabel == null)
            return;
        stateLabel.text = question != null
            ? "Your security question is set" + (string.IsNullOrEmpty(setOn) ? "." : " (since " + setOn + ").") + " Write a new answer to change it."
            : "You have no security question yet. Choose one now so you can reset a forgotten password.";
        stateLabel.style.color = question != null ? OkColor : MissingColor;
    }

    private void Save()
    {
        if (saveButton == null)
            return;
        RecoveryResult result = service.SetQuestionWithPassword(
            TeacherSession.CurrentTeacherId, passwordField.value, questionField.value, answerField.value);
        passwordField.SetValueWithoutNotify(string.Empty);
        if (!result.Success)
        {
            SetStatus(result.Error, false);
            return;
        }
        Refresh(clearStatus: false);
        SetStatus("Your security question has been saved.", true);
    }

    private void SetStatus(string message, bool success)
    {
        if (statusLabel == null)
            return;
        statusLabel.text = message ?? string.Empty;
        statusLabel.style.color = success ? OkColor : ErrorColor;
        statusLabel.style.display = string.IsNullOrEmpty(statusLabel.text) ? DisplayStyle.None : DisplayStyle.Flex;
    }
}

using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Full-screen dialog that shows a teacher's recovery key once. Built in code with its own styles so it does not
/// depend on (or change) ModalWindowFactory or any shared style sheet. The key is never stored in clear text:
/// once this dialog is closed it cannot be shown again (a new one can be created in My account).
/// </summary>
public static class RecoveryKeyDialog
{
    public const string OverlayName = "recovery-key-overlay";

    private static readonly Color Backdrop = new Color(0.01f, 0.04f, 0.12f, 0.82f);
    private static readonly Color CardColor = new Color32(8, 20, 50, 255);
    private static readonly Color CardBorder = new Color32(56, 189, 248, 120);
    private static readonly Color TextColor = new Color32(248, 250, 252, 255);
    private static readonly Color MutedText = new Color32(203, 213, 225, 255);
    private static readonly Color KeyBackground = new Color32(11, 19, 43, 255);
    private static readonly Color Accent = new Color32(14, 165, 233, 255);
    private static readonly Color Warning = new Color32(253, 230, 138, 255);

    public static VisualElement Show(VisualElement root, string key, string message, Action onClosed)
    {
        if (root == null || string.IsNullOrEmpty(key))
        {
            onClosed?.Invoke();
            return null;
        }
        root.Q<VisualElement>(OverlayName)?.RemoveFromHierarchy();

        VisualElement overlay = new VisualElement { name = OverlayName };
        overlay.style.position = Position.Absolute;
        overlay.style.left = 0; overlay.style.top = 0; overlay.style.right = 0; overlay.style.bottom = 0;
        overlay.style.backgroundColor = Backdrop;
        overlay.style.alignItems = Align.Center;
        overlay.style.justifyContent = Justify.Center;
        overlay.pickingMode = PickingMode.Position;

        VisualElement card = new VisualElement { name = "recovery-key-card" };
        card.style.width = 480;
        card.style.maxWidth = Length.Percent(92);
        card.style.paddingLeft = 32; card.style.paddingRight = 32; card.style.paddingTop = 28; card.style.paddingBottom = 28;
        card.style.backgroundColor = CardColor;
        SetBorder(card, CardBorder, 1, 18);
        overlay.Add(card);

        Label title = MakeLabel("Save your recovery key", 20, TextColor, true);
        title.style.marginBottom = 8;
        card.Add(title);

        Label intro = MakeLabel(message, 14, MutedText, false);
        intro.style.marginBottom = 18;
        card.Add(intro);

        Label keyLabel = MakeLabel(key, 24, TextColor, true);
        keyLabel.name = "recovery-key-value";
        keyLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
        keyLabel.style.letterSpacing = 2;
        keyLabel.style.paddingTop = 16; keyLabel.style.paddingBottom = 16;
        keyLabel.style.backgroundColor = KeyBackground;
        keyLabel.selection.isSelectable = true;
        SetBorder(keyLabel, CardBorder, 1, 10);
        card.Add(keyLabel);

        Label warning = MakeLabel("This key is shown only once. Write it down or keep it in a safe place. " +
                                  "With your e-mail and this key you can set a new password if you forget yours.", 13, Warning, false);
        warning.style.marginTop = 14;
        warning.style.marginBottom = 20;
        card.Add(warning);

        VisualElement buttons = new VisualElement();
        buttons.style.flexDirection = FlexDirection.Row;
        buttons.style.justifyContent = Justify.FlexEnd;
        card.Add(buttons);

        Button copy = MakeButton("Copy key", false);
        copy.name = "recovery-key-copy";
        copy.clicked += () =>
        {
            GUIUtility.systemCopyBuffer = key;
            copy.text = "Copied";
        };
        buttons.Add(copy);

        Button done = MakeButton("I have saved my key", true);
        done.name = "recovery-key-done";
        done.style.marginLeft = 10;
        done.clicked += () =>
        {
            overlay.RemoveFromHierarchy();
            onClosed?.Invoke();
        };
        buttons.Add(done);

        // Keyboard and mouse events must not reach the screen behind the dialog.
        overlay.RegisterCallback<KeyDownEvent>(evt => evt.StopPropagation());
        root.Add(overlay);
        overlay.BringToFront();
        done.schedule.Execute(() => done.Focus());
        return overlay;
    }

    private static Label MakeLabel(string text, int size, Color color, bool bold)
    {
        Label label = new Label(text ?? string.Empty);
        label.style.fontSize = size;
        label.style.color = color;
        label.style.whiteSpace = WhiteSpace.Normal;
        label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
        label.style.marginLeft = 0; label.style.marginRight = 0; label.style.marginTop = 0;
        return label;
    }

    private static Button MakeButton(string text, bool primary)
    {
        Button button = new Button { text = text };
        button.style.height = 42;
        button.style.paddingLeft = 18; button.style.paddingRight = 18;
        button.style.marginLeft = 0; button.style.marginRight = 0;
        button.style.fontSize = 14;
        button.style.unityFontStyleAndWeight = FontStyle.Bold;
        button.style.color = TextColor;
        button.style.backgroundColor = primary ? Accent : new Color(0, 0, 0, 0);
        SetBorder(button, primary ? Accent : CardBorder, 1, 8);
        return button;
    }

    private static void SetBorder(VisualElement element, Color color, float width, float radius)
    {
        element.style.borderLeftColor = color; element.style.borderRightColor = color;
        element.style.borderTopColor = color; element.style.borderBottomColor = color;
        element.style.borderLeftWidth = width; element.style.borderRightWidth = width;
        element.style.borderTopWidth = width; element.style.borderBottomWidth = width;
        element.style.borderTopLeftRadius = radius; element.style.borderTopRightRadius = radius;
        element.style.borderBottomLeftRadius = radius; element.style.borderBottomRightRadius = radius;
    }
}

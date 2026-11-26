using System;
using UnityEngine.UIElements;

// Small helpers to build the teacher screens in code with fewer lines.
// Example: card.Add(UI.Label("Title", "card-title"));
public static class UI
{
    public static VisualElement Box(params string[] classes)
    {
        VisualElement box = new VisualElement();
        foreach (string c in classes)
            box.AddToClassList(c);
        return box;
    }

    public static Label Label(string text, params string[] classes)
    {
        Label label = new Label(text ?? string.Empty);
        foreach (string c in classes)
            label.AddToClassList(c);
        return label;
    }

    public static Button Button(string text, Action onClick, params string[] classes)
    {
        Button button = new Button { text = text };
        if (onClick != null)
            button.clicked += onClick;
        foreach (string c in classes)
            button.AddToClassList(c);
        return button;
    }

    public static void Show(VisualElement element, bool visible)
    {
        if (element != null)
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }

    // "1 question", "3 questions"
    public static string Count(int count, string noun)
    {
        return count + " " + noun + (count == 1 ? "" : "s");
    }

    // Message shown in a list that has nothing to show (with an optional button).
    public static VisualElement EmptyState(string title, string message, string actionText = null, Action onAction = null)
    {
        VisualElement state = Box("empty-state");
        state.Add(Label(title, "empty-state-title"));
        state.Add(Label(message, "empty-state-description"));
        if (actionText != null && onAction != null)
            state.Add(Button(actionText, onAction, "empty-state-action"));
        return state;
    }
}

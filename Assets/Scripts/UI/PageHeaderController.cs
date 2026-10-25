using System;
using UnityEngine.UIElements;

public sealed class PageHeaderController
{
    private readonly Label breadcrumbLabel;
    private readonly Label pageTitle;
    private readonly Label pageSubtitle;

    public PageHeaderController(Label breadcrumb, Label title, Label subtitle)
    {
        breadcrumbLabel = breadcrumb;
        pageTitle = title;
        pageSubtitle = subtitle;
    }

    public void Update(string breadcrumb, string title, string subtitle)
    {
        if (breadcrumbLabel != null)
            breadcrumbLabel.text = breadcrumb ?? string.Empty;
        if (pageTitle != null)
            pageTitle.text = title ?? string.Empty;
        if (pageSubtitle != null)
            pageSubtitle.text = subtitle ?? string.Empty;
    }
}

public static class UIEmptyStateFactory
{
    public static VisualElement Create(string title, string message, string actionText = null, Action onAction = null)
    {
        VisualElement state = new VisualElement();
        state.AddToClassList("empty-state");

        Label titleLabel = new Label(title ?? string.Empty);
        titleLabel.AddToClassList("empty-state-title");
        state.Add(titleLabel);

        Label messageLabel = new Label(message ?? string.Empty);
        messageLabel.AddToClassList("empty-state-description");
        state.Add(messageLabel);

        if (!string.IsNullOrWhiteSpace(actionText) && onAction != null)
        {
            Button actionButton = new Button { text = actionText };
            actionButton.clicked += onAction;
            actionButton.AddToClassList("empty-state-action");
            state.Add(actionButton);
        }

        return state;
    }
}

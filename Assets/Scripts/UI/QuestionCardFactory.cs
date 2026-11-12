using System;
using UnityEngine;
using UnityEngine.UIElements;

public static class QuestionCardFactory
{
    public static VisualElement Create(
        S_Questions question,
        int displayIndex,
        Action onOpen,
        Action onEdit,
        Action onDelete,
        VisualElement actionMenuHost)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("question-card");

        string questionText = question == null || string.IsNullOrWhiteSpace(question.Texte)
            ? "Untitled question"
            : question.Texte;

        VisualElement numberBadge = new VisualElement();
        numberBadge.AddToClassList("question-number-badge");

        Label numberLabel = new Label(displayIndex.ToString());
        numberLabel.AddToClassList("question-number-label");
        numberBadge.Add(numberLabel);
        card.Add(numberBadge);

        Label textLabel = new Label(questionText);
        textLabel.AddToClassList("question-text");
        card.Add(textLabel);

        card.Add(CardActionsMenuFactory.Create(
            actionMenuHost,
            "question-actions",
            "TRIGGER",
            "question-btn",
            "btn-open-question",
            onOpen,
            onEdit,
            onDelete));

        return card;
    }
}

internal static class CardActionsMenuFactory
{
    private const float MenuWidth = 164f;
    private const float MenuHeight = 88f;
    private const float ViewportGutter = 8f;
    private const float AnchorGap = 8f;

    private static VisualElement activeOverlay;
    private static VisualElement activeAnchor;
    private static VisualElement activePopover;
    private static VisualElement activeShadow;
    private static VisualElement activePanelRoot;
    private static EventCallback<PointerDownEvent> outsideClickCallback;
    private static EventCallback<WheelEvent> scrollCallback;
    private static EventCallback<GeometryChangedEvent> geometryCallback;

    public static VisualElement Create(
        VisualElement overlayHost,
        string actionsClass,
        string primaryText,
        string primaryBaseClass,
        string primaryVariantClass,
        Action onPrimary,
        Action onEdit,
        Action onDelete)
    {
        VisualElement actions = new VisualElement();
        actions.AddToClassList("card-actions");
        actions.AddToClassList(actionsClass);

        Button primaryButton = new Button { text = primaryText };
        primaryButton.AddToClassList("card-primary-action");
        primaryButton.AddToClassList(primaryBaseClass);
        primaryButton.AddToClassList(primaryVariantClass);
        if (onPrimary != null)
            primaryButton.clicked += onPrimary;
        actions.Add(primaryButton);

        VisualElement menuAnchor = new VisualElement();
        menuAnchor.AddToClassList("card-actions-anchor");

        VisualElement shadow = new VisualElement();
        shadow.AddToClassList("card-actions-popover-shadow");
        shadow.pickingMode = PickingMode.Ignore;
        shadow.style.position = Position.Absolute;
        shadow.style.width = MenuWidth;
        shadow.style.height = MenuHeight;
        shadow.style.display = DisplayStyle.None;

        VisualElement popover = new VisualElement();
        popover.AddToClassList("card-actions-popover");
        popover.pickingMode = PickingMode.Position;
        popover.style.position = Position.Absolute;
        popover.style.width = MenuWidth;
        popover.style.height = MenuHeight;
        popover.style.display = DisplayStyle.None;
        popover.Add(CreateMenuItem("Modifier", false, onEdit, popover));
        popover.Add(CreateMenuItem("Supprimer", true, onDelete, popover));

        Button menuToggle = new Button { tooltip = "More actions" };
        menuToggle.pickingMode = PickingMode.Position;
        menuToggle.AddToClassList("card-actions-menu-toggle");
        menuToggle.Add(CreateKebabIcon());
        menuToggle.clicked += () =>
        {
            if (activePopover == popover)
                CloseActiveMenu();
            else
                OpenMenu(overlayHost, menuAnchor, popover, shadow);
        };

        menuAnchor.Add(menuToggle);
        actions.Add(menuAnchor);
        return actions;
    }

    private static void OpenMenu(
        VisualElement overlay,
        VisualElement anchor,
        VisualElement popover,
        VisualElement shadow)
    {
        CloseActiveMenu();

        if (overlay == null && anchor.panel != null)
            overlay = anchor.panel.visualTree.Q<VisualElement>("card-actions-overlay");

        if (overlay == null || anchor.panel == null || overlay.panel != anchor.panel)
        {
            Debug.LogError("[CARD MENU] The dropdown overlay is missing or is not attached to the active UI panel.");
            return;
        }

        overlay.style.display = DisplayStyle.Flex;
        overlay.Add(shadow);
        overlay.Add(popover);
        overlay.BringToFront();


        activeOverlay = overlay;
        activeAnchor = anchor;
        activePopover = popover;
        activeShadow = shadow;
        activePanelRoot = anchor.panel.visualTree;

        outsideClickCallback = evt =>
        {
            Vector2 pointerPosition = new Vector2(evt.position.x, evt.position.y);
            bool clickedMenu = activePopover != null &&
                activePopover.worldBound.Contains(pointerPosition);
            bool clickedAnchor = activeAnchor != null &&
                activeAnchor.worldBound.Contains(pointerPosition);
            if (!clickedMenu && !clickedAnchor)
                CloseActiveMenu();
        };
        scrollCallback = evt => CloseActiveMenu();
        geometryCallback = evt =>
        {
            if (activeAnchor != null && activePopover != null && activeShadow != null)
                PositionMenu(activeOverlay, activeAnchor, activePopover, activeShadow);
        };

        activePanelRoot.RegisterCallback(outsideClickCallback);
        activePanelRoot.RegisterCallback(scrollCallback);
        activePanelRoot.RegisterCallback(geometryCallback);

        // Run after the display change so the overlay has valid panel geometry.
        overlay.schedule.Execute(() =>
        {
            if (activePopover == popover)
            {
                PositionMenu(overlay, anchor, popover, shadow);
                shadow.style.display = DisplayStyle.Flex;
                popover.style.display = DisplayStyle.Flex;
            }
        });
    }

    private static void PositionMenu(
        VisualElement overlay,
        VisualElement anchor,
        VisualElement popover,
        VisualElement shadow)
    {
        if (overlay == null || anchor == null || popover == null || shadow == null ||
            overlay.panel == null || anchor.panel != overlay.panel)
            return;

        Rect anchorBounds = anchor.worldBound;
        Vector2 anchorBottomRight = overlay.WorldToLocal(
            new Vector2(anchorBounds.xMax, anchorBounds.yMax));

        float hostWidth = overlay.resolvedStyle.width;
        float hostHeight = overlay.resolvedStyle.height;
        if (float.IsNaN(hostWidth) || hostWidth <= 0f)
            hostWidth = overlay.panel.visualTree.resolvedStyle.width;
        if (float.IsNaN(hostHeight) || hostHeight <= 0f)
            hostHeight = overlay.panel.visualTree.resolvedStyle.height;

        float popupWidth = popover.resolvedStyle.width;
        float popupHeight = popover.resolvedStyle.height;
        if (float.IsNaN(popupWidth) || popupWidth <= 0f)
            popupWidth = MenuWidth;
        if (float.IsNaN(popupHeight) || popupHeight <= 0f)
            popupHeight = MenuHeight;

        float left = Mathf.Clamp(
            anchorBottomRight.x - popupWidth,
            ViewportGutter,
            Mathf.Max(ViewportGutter, hostWidth - popupWidth - ViewportGutter));
        float top = anchorBottomRight.y + AnchorGap;
        if (hostHeight > 0f && top + popupHeight > hostHeight - ViewportGutter)
            top = Mathf.Max(ViewportGutter, anchorBottomRight.y - popupHeight - AnchorGap);

        popover.style.left = left;
        popover.style.top = top;
        shadow.style.left = left + 2f;
        shadow.style.top = top + 3f;
        shadow.style.width = popupWidth;
        shadow.style.height = popupHeight;
    }

    private static void CloseActiveMenu()
    {
        if (activePanelRoot != null)
        {
            if (outsideClickCallback != null)
                activePanelRoot.UnregisterCallback(outsideClickCallback);
            if (scrollCallback != null)
                activePanelRoot.UnregisterCallback(scrollCallback);
            if (geometryCallback != null)
                activePanelRoot.UnregisterCallback(geometryCallback);
        }

        activePopover?.RemoveFromHierarchy();
        activeShadow?.RemoveFromHierarchy();
        if (activeOverlay != null)
            activeOverlay.style.display = DisplayStyle.None;

        activeOverlay = null;
        activeAnchor = null;
        activePopover = null;
        activeShadow = null;
        activePanelRoot = null;
        outsideClickCallback = null;
        scrollCallback = null;
        geometryCallback = null;
    }

    private static VisualElement CreateMenuItem(string text, bool isDelete, Action callback, VisualElement popover)
    {
        Button item = new Button();
        item.pickingMode = PickingMode.Position;
        item.AddToClassList("card-actions-menu-item");
        if (isDelete)
            item.AddToClassList("is-danger");

        item.Add(isDelete ? CreateTrashIcon() : CreatePencilIcon());

        Label label = new Label(text);
        label.AddToClassList("card-actions-menu-label");
        item.Add(label);

        item.clicked += () =>
        {
            Debug.Log("[CARD MENU] " + text + " action clicked.");
            if (activePopover == popover)
                CloseActiveMenu();
            callback?.Invoke();
        };

        return item;
    }

    private static VisualElement CreateKebabIcon()
    {
        VisualElement icon = new VisualElement();
        icon.AddToClassList("card-actions-kebab-icon");
        for (int i = 0; i < 3; i++)
        {
            VisualElement dot = new VisualElement();
            dot.AddToClassList("card-actions-kebab-dot");
            icon.Add(dot);
        }

        return icon;
    }

    private static VisualElement CreatePencilIcon()
    {
        VisualElement icon = new VisualElement();
        icon.AddToClassList("card-menu-icon");
        Label glyph = new Label("✎");
        glyph.AddToClassList("card-menu-pencil-glyph");
        icon.Add(glyph);
        return icon;
    }

    private static VisualElement CreateTrashIcon()
    {
        VisualElement icon = new VisualElement();
        icon.AddToClassList("card-menu-icon");

        VisualElement lid = new VisualElement();
        lid.AddToClassList("card-menu-icon-trash-lid");

        VisualElement handle = new VisualElement();
        handle.AddToClassList("card-menu-icon-trash-handle");

        VisualElement body = new VisualElement();
        body.AddToClassList("card-menu-icon-trash-body");
        for (int i = 0; i < 2; i++)
        {
            VisualElement line = new VisualElement();
            line.AddToClassList("card-menu-icon-trash-line");
            body.Add(line);
        }

        icon.Add(handle);
        icon.Add(lid);
        icon.Add(body);
        return icon;
    }
}
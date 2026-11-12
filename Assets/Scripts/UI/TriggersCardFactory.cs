using System;
using UnityEngine.UIElements;

public static class TriggerCardFactory
{
    private static VisualElement openMenu;

    public static void CloseOpenMenu()
    {
        if (openMenu != null)
            openMenu.style.display = DisplayStyle.None;
        openMenu = null;
    }

    public static VisualElement Create(
        S_Declencheur declencheur,
        Action onEdit,
        Action onDelete,
        Action onConfigureDestination = null)
    {
        if (declencheur == null)
            throw new ArgumentNullException(nameof(declencheur));

        VisualElement card = new VisualElement();
        card.AddToClassList("trigger-card");
        VisualElement topRow = new VisualElement();
        topRow.AddToClassList("trigger-card-top");
        VisualElement heading = new VisualElement();
        heading.AddToClassList("trigger-card-heading");


        Label keywordLabel = new Label("Keyword: " + (declencheur.MotCle ?? string.Empty));
        keywordLabel.AddToClassList("trigger-keyword");
        heading.Add(keywordLabel);
        Label pointsLabel = new Label(declencheur.Points == 1 ? "1 pt" : declencheur.Points + " pts");
        pointsLabel.AddToClassList("trigger-points");
        heading.Add(pointsLabel);
        topRow.Add(heading);

        VisualElement menuAnchor = new VisualElement();
        menuAnchor.AddToClassList("trigger-menu-anchor");
        VisualElement menu = new VisualElement();
        menu.AddToClassList("trigger-menu-dropdown");
        menu.style.display = DisplayStyle.None;

        Button menuButton = new Button { text = "⋮", tooltip = "More trigger actions" };
        menuButton.AddToClassList("trigger-menu-button");
        menuButton.pickingMode = PickingMode.Position;
        menuButton.clicked += () =>
        {
            if (menu.resolvedStyle.display == DisplayStyle.Flex)
            {
                CloseOpenMenu();
                return;
            }
            CloseOpenMenu();
            menu.style.display = DisplayStyle.Flex;
            menu.BringToFront();
            openMenu = menu;
        };
        menuAnchor.Add(menuButton);

        Button editButton = new Button(() =>
        {
            CloseOpenMenu();
            onEdit?.Invoke();
        }) { text = "Edit" };
        editButton.AddToClassList("trigger-menu-action");
        editButton.AddToClassList("btn-edit-trigger");
        editButton.pickingMode = PickingMode.Position;
        menu.Add(editButton);

        Button deleteButton = new Button(() =>
        {
            CloseOpenMenu();
            onDelete?.Invoke();
        }) { text = "Delete" };
        deleteButton.AddToClassList("trigger-menu-action");
        deleteButton.AddToClassList("btn-delete-trigger");
        deleteButton.pickingMode = PickingMode.Position;
        menu.Add(deleteButton);
        menuAnchor.Add(menu);
        topRow.Add(menuAnchor);
        card.Add(topRow);

        if (declencheur.IdQuestionDestination.HasValue && onConfigureDestination != null)
        {
            VisualElement followUpRow = new VisualElement();
            followUpRow.AddToClassList("trigger-follow-up-row");

            Button configureButton = new Button(onConfigureDestination) { text = "Configure follow-up" };
            configureButton.AddToClassList("trigger-btn");
            configureButton.AddToClassList("btn-configure-follow-up");
            followUpRow.Add(configureButton);
            card.Add(followUpRow);
        }
        return card;
    }
}
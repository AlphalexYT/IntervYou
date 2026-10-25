using System;
using UnityEngine.UIElements;

public static class TriggerCardFactory
{
    public static VisualElement Create(S_Declencheur declencheur, Action onEdit, Action onDelete)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("trigger-card");

        VisualElement infoSection = new VisualElement();
        infoSection.AddToClassList("trigger-info");

        Label keywordLabel = new Label($"Keyword: {declencheur.MotCle}");
        keywordLabel.AddToClassList("trigger-keyword");
        infoSection.Add(keywordLabel);

        Label pointsLabel = new Label($"Points: {declencheur.Points}");
        pointsLabel.AddToClassList("trigger-points");
        infoSection.Add(pointsLabel);

        string destinationText = declencheur.IdQuestionDestination.HasValue
            ? $"Follow-up question: {declencheur.IdQuestionDestination}"
            : "No follow-up question";
        Label destinationLabel = new Label(destinationText);
        destinationLabel.AddToClassList("trigger-destination");
        infoSection.Add(destinationLabel);
        card.Add(infoSection);

        VisualElement actionsSection = new VisualElement();
        actionsSection.AddToClassList("trigger-actions");

        Button editButton = new Button(onEdit) { text = "Edit" };
        editButton.AddToClassList("trigger-btn");
        editButton.AddToClassList("btn-edit-trigger");
        actionsSection.Add(editButton);

        Button deleteButton = new Button(onDelete) { text = "Delete" };
        deleteButton.AddToClassList("trigger-btn");
        deleteButton.AddToClassList("btn-delete-trigger");
        actionsSection.Add(deleteButton);

        card.Add(actionsSection);
        return card;
    }
}
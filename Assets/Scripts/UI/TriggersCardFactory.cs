using System;
using UnityEngine.UIElements;

public static class TriggerCardFactory
{
    public static VisualElement Create(S_Declencheur declencheur, Action onEdit, Action onDelete)
    {
        // 1. Le conteneur principal (La Carte)
        VisualElement card = new VisualElement();
        card.AddToClassList("trigger-card");

        // 2. Section Gauche : Informations (Groupement des textes)
        VisualElement infoSection = new VisualElement();
        infoSection.AddToClassList("trigger-info");

        Label keywordLabel = new Label($"Keyword: {declencheur.MotCle}");
        keywordLabel.AddToClassList("trigger-keyword");
        infoSection.Add(keywordLabel);

        Label pointsLabel = new Label($"Points: {declencheur.Points}");
        pointsLabel.AddToClassList("trigger-points");
        infoSection.Add(pointsLabel);

        string destText = declencheur.IdQuestionDestination.HasValue
            ? $"Rebound Question ID: {declencheur.IdQuestionDestination}"
            : "No rebound";
        Label destinationLabel = new Label(destText);
        destinationLabel.AddToClassList("trigger-destination");
        infoSection.Add(destinationLabel);

        card.Add(infoSection); // Ajout des textes à la carte

        // 3. Section Droite : Actions (Groupement des boutons en ligne)
        VisualElement actionsSection = new VisualElement();
        actionsSection.AddToClassList("trigger-actions");

        Button editBtn = new Button(onEdit) { text = "Edit" };
        editBtn.AddToClassList("trigger-btn");
        editBtn.AddToClassList("btn-edit-trigger");
        actionsSection.Add(editBtn);

        Button deleteBtn = new Button(onDelete) { text = "Delete" };
        deleteBtn.AddToClassList("trigger-btn");
        deleteBtn.AddToClassList("btn-delete-trigger");
        actionsSection.Add(deleteBtn);

        card.Add(actionsSection); // Ajout des boutons à la carte

        return card;
    }
}

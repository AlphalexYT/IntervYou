using System;
using UnityEngine.UIElements;

public static class QuestionCardFactory
{
    public static VisualElement Create(S_Questions question, Action onOpen, Action onEdit, Action onDelete)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("question-card");

        // 1. Section Informations (Texte de la question à gauche)
        VisualElement infoSection = new VisualElement();
        infoSection.AddToClassList("question-info");

        Label textLabel = new Label(question.Texte);
        textLabel.AddToClassList("question-text");
        infoSection.Add(textLabel);

        card.Add(infoSection);

        // 2. Section Actions (Boutons alignés horizontalement à droite)
        VisualElement actionsSection = new VisualElement();
        actionsSection.AddToClassList("question-actions");

        Button openBtn = new Button(onOpen) { text = "Triggers" };
        openBtn.AddToClassList("question-btn");
        openBtn.AddToClassList("btn-open-question");
        actionsSection.Add(openBtn);

        Button editBtn = new Button(onEdit) { text = "Edit" };
        editBtn.AddToClassList("question-btn");
        editBtn.AddToClassList("btn-edit-question");
        actionsSection.Add(editBtn);

        Button deleteBtn = new Button(onDelete) { text = "Delete" };
        deleteBtn.AddToClassList("question-btn");
        deleteBtn.AddToClassList("btn-delete-question");
        actionsSection.Add(deleteBtn);

        card.Add(actionsSection);

        return card;
    }
}

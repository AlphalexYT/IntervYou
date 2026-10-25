using System;
using UnityEngine.UIElements;

public static class QuestionCardFactory
{
    public static VisualElement Create(S_Questions question, Action onOpen, Action onEdit, Action onDelete)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("question-card");

        VisualElement infoSection = new VisualElement();
        infoSection.AddToClassList("question-info");

        Label textLabel = new Label(question.Texte);
        textLabel.AddToClassList("question-text");
        infoSection.Add(textLabel);
        card.Add(infoSection);

        VisualElement actionsSection = new VisualElement();
        actionsSection.AddToClassList("question-actions");

        Button openButton = new Button(onOpen) { text = "Criteria" };
        openButton.AddToClassList("question-btn");
        openButton.AddToClassList("btn-open-question");
        actionsSection.Add(openButton);

        Button editButton = new Button(onEdit) { text = "Edit" };
        editButton.AddToClassList("question-btn");
        editButton.AddToClassList("btn-edit-question");
        actionsSection.Add(editButton);

        Button deleteButton = new Button(onDelete) { text = "Delete" };
        deleteButton.AddToClassList("question-btn");
        deleteButton.AddToClassList("btn-delete-question");
        actionsSection.Add(deleteButton);

        card.Add(actionsSection);
        return card;
    }
}
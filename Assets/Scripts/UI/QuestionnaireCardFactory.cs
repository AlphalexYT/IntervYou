using System;
using UnityEngine.UIElements;

public static class QuestionnaireCardFactory
{
    // Ajout du paramètre int questionCount dans la méthode
    public static VisualElement Create(S_Questionnaire questionnaire, int questionCount, Action onOpen, Action onEdit, Action onDelete)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("questionnaire-card");

        // 1. NOUVEAU : Bloc pour grouper les textes à gauche
        VisualElement textGroup = new VisualElement();
        textGroup.AddToClassList("questionnaire-info");

        Label title = new Label(questionnaire.Titre);
        title.AddToClassList("questionnaire-title");
        textGroup.Add(title);

        Label description = new Label(questionnaire.Description);
        description.AddToClassList("questionnaire-description"); // Conservé de votre ancien script
        textGroup.Add(description);

        // Injection du vrai nombre calculé
        Label stats = new Label($"❓ {questionCount} Questions");
        stats.AddToClassList("questionnaire-stat"); // Conservé de votre ancien script
        textGroup.Add(stats);

        card.Add(textGroup); // Ajout du groupe de texte à la carte

        // 2. Bloc Actions (Boutons à droite)
        VisualElement actions = new VisualElement();
        actions.AddToClassList("questionnaire-actions");

        Button openButton = new Button { text = "Open" };
        openButton.AddToClassList("questionnaire-btn");
        openButton.AddToClassList("btn-open");
        openButton.clicked += onOpen;

        Button editButton = new Button { text = "Edit" };
        editButton.AddToClassList("questionnaire-btn");
        editButton.AddToClassList("btn-edit");
        editButton.clicked += onEdit;

        Button deleteButton = new Button { text = "Delete" };
        deleteButton.AddToClassList("questionnaire-btn");
        deleteButton.AddToClassList("btn-delete");
        deleteButton.clicked += onDelete;

        actions.Add(openButton);
        actions.Add(editButton);
        actions.Add(deleteButton);
        card.Add(actions);

        return card;
    }
}

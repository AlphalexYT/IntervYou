using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

public static class LevelCardFactory
{
    // Ajout du paramètre int questionCount dans la signature
    public static VisualElement Create(S_Niveau level, int questionnaireCount, int questionCount, Action onOpenClicked)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("level-card");

        Label title = new Label(level.Nom);
        title.AddToClassList("card-title");
        card.Add(title);

        // Correction automatique de la faute de frappe "Expart" -> "Expert"
        string displayDescription = level.Description == "Expart" ? "Expert" : level.Description;
        Label description = new Label(displayDescription);
        description.AddToClassList("card-description");
        card.Add(description);

        Label questionnaires = new Label($"📋 {questionnaireCount} Questionnaires");
        questionnaires.AddToClassList("card-stat");
        card.Add(questionnaires);

        // Injection du vrai nombre de questions ici
        Label questions = new Label($"❓ {questionCount} Questions");
        questions.AddToClassList("card-stat");
        card.Add(questions);

        Button openButton = new Button { text = "Open Level" };
        openButton.AddToClassList("level-open-button");
        openButton.clicked += onOpenClicked;
        card.Add(openButton);

        return card;
    }
}

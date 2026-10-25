using System;
using UnityEngine.UIElements;

public static class LevelCardFactory
{
    public static VisualElement Create(S_Niveau level, int questionnaireCount, int questionCount, Action onOpenClicked)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("level-card");

        Label title = new Label(level.Nom ?? string.Empty);
        title.AddToClassList("card-title");
        card.Add(title);

        string displayDescription = level.Description == "Expart" ? "Expert" : level.Description;
        Label description = new Label(displayDescription ?? string.Empty);
        description.AddToClassList("card-description");
        card.Add(description);

        int safeQuestionnaireCount = Math.Max(0, questionnaireCount);
        int safeQuestionCount = Math.Max(0, questionCount);
        string questionnaireNoun = safeQuestionnaireCount == 1 ? "questionnaire" : "questionnaires";
        string questionNoun = safeQuestionCount == 1 ? "question" : "questions";

        Label questionnaires = new Label($"📋 {safeQuestionnaireCount} {questionnaireNoun}");
        questionnaires.AddToClassList("card-stat");
        card.Add(questionnaires);

        Label questions = new Label($"❓ {safeQuestionCount} {questionNoun}");
        questions.AddToClassList("card-stat");
        card.Add(questions);

        Button openButton = new Button { text = "Open level" };
        openButton.AddToClassList("level-open-button");
        if (onOpenClicked != null)
            openButton.clicked += onOpenClicked;
        card.Add(openButton);

        return card;
    }
}
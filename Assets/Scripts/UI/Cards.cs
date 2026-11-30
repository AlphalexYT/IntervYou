using System;
using UnityEngine.UIElements;

// The cards shown in the teacher lists: levels, questionnaires, levels to grade.
public static class Cards
{
    // Level card (dashboard and Levels page).
    public static VisualElement Level(S_Niveau level, int questionnaireCount, int questionCount, Action onOpen)
    {
        VisualElement card = UI.Box("level-card");
        card.Add(UI.Label(level.Nom, "card-title"));
        card.Add(UI.Label(level.Description, "card-description"));
        card.Add(UI.Label(UI.Count(questionnaireCount, "questionnaire"), "card-stat"));
        card.Add(UI.Label(UI.Count(questionCount, "question"), "card-stat"));
        card.Add(UI.Button("Open level", onOpen, "level-open-button"));
        return card;
    }

    // Questionnaire card with Open / Edit / Delete.
    public static VisualElement Questionnaire(S_Questionnaire questionnaire, int number, int questionCount,
        Action onOpen, Action onEdit, Action onDelete)
    {
        VisualElement card = UI.Box("questionnaire-card");
        VisualElement info = UI.Box("questionnaire-info");
        info.Add(UI.Label("Questionnaire " + number + ": " + questionnaire.Titre, "questionnaire-title"));
        info.Add(UI.Label(string.IsNullOrWhiteSpace(questionnaire.Description) ? "No description." : questionnaire.Description,
            "questionnaire-description"));
        info.Add(UI.Label(UI.Count(questionCount, "question"), "questionnaire-stat"));
        card.Add(info);

        VisualElement actions = UI.Box("questionnaire-actions");
        actions.Add(UI.Button("Open", onOpen, "questionnaire-btn", "btn-open"));
        actions.Add(UI.Button("Edit", onEdit, "questionnaire-btn"));
        actions.Add(UI.Button("Delete", onDelete, "questionnaire-btn", "btn-delete"));
        card.Add(actions);
        return card;
    }

    // Level card of the Evaluations page: how many submissions are left to grade.
    public static VisualElement LevelToGrade(S_Niveau level, int toGrade, int total, Action onOpen)
    {
        string text = total == 0 ? "No submissions yet"
            : toGrade == 0 ? "All submissions graded"
            : UI.Count(toGrade, "submission") + " to grade";
        string state = total == 0 ? "eval-level-count-empty"
            : toGrade == 0 ? "eval-level-count-complete"
            : "eval-level-count-pending";

        VisualElement card = UI.Box("eval-level-card");
        VisualElement info = UI.Box();
        info.Add(UI.Label(level.Nom, "eval-level-title"));
        info.Add(UI.Label(text, "eval-level-count", state));
        card.Add(info);
        card.Add(UI.Button("Grade level →", onOpen, "eval-level-btn"));
        return card;
    }
}

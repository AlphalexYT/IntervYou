using System;
using UnityEngine.UIElements;

public static class QuestionnaireCardFactory
{
    public static VisualElement Create(
        S_Questionnaire questionnaire,
        int displayIndex,
        int questionCount,
        Action onOpen,
        Action onEdit,
        Action onDelete,
        VisualElement actionMenuHost)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("questionnaire-card");

        VisualElement infoSection = new VisualElement();
        infoSection.AddToClassList("questionnaire-info");

        string titleText = questionnaire == null || string.IsNullOrWhiteSpace(questionnaire.Titre)
            ? "Untitled questionnaire"
            : questionnaire.Titre;
        Label title = new Label("Questionnaire " + displayIndex + " : " + titleText);
        title.AddToClassList("questionnaire-title");
        infoSection.Add(title);

        string descriptionText = questionnaire == null || string.IsNullOrWhiteSpace(questionnaire.Description)
            ? "No description provided."
            : questionnaire.Description;
        Label description = new Label(descriptionText);
        description.AddToClassList("questionnaire-description");
        infoSection.Add(description);

        int safeQuestionCount = Math.Max(0, questionCount);
        string questionNoun = safeQuestionCount == 1 ? "question" : "questions";
        VisualElement statRow = new VisualElement();
        statRow.AddToClassList("questionnaire-stat-row");

        VisualElement folderIcon = new VisualElement();
        folderIcon.AddToClassList("questionnaire-folder-icon");
        VisualElement folderTab = new VisualElement();
        folderTab.AddToClassList("questionnaire-folder-tab");
        VisualElement folderBody = new VisualElement();
        folderBody.AddToClassList("questionnaire-folder-body");
        folderIcon.Add(folderTab);
        folderIcon.Add(folderBody);
        statRow.Add(folderIcon);

        Label stats = new Label(safeQuestionCount + " " + questionNoun);
        stats.AddToClassList("questionnaire-stat");
        statRow.Add(stats);
        infoSection.Add(statRow);

        card.Add(infoSection);
        card.Add(CardActionsMenuFactory.Create(
            actionMenuHost,
            "questionnaire-actions",
            "Open",
            "questionnaire-btn",
            "btn-open",
            onOpen,
            onEdit,
            onDelete));

        return card;
    }
}
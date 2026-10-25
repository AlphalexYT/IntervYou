using System;
using UnityEngine.UIElements;

public static class EvalLevelCardFactory
{
    public static VisualElement Create(
        S_Niveau level,
        int pendingSubmissionsCount,
        int totalSubmissionsCount,
        Action onOpen)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("eval-level-card");

        VisualElement infoSection = new VisualElement();
        Label titleLabel = new Label(level == null ? string.Empty : level.Nom);
        titleLabel.AddToClassList("eval-level-title");
        infoSection.Add(titleLabel);

        int totalCount = Math.Max(0, totalSubmissionsCount);
        int pendingCount = Math.Min(totalCount, Math.Max(0, pendingSubmissionsCount));
        string countText;
        string countClass;

        if (totalCount == 0)
        {
            countText = "No submissions yet";
            countClass = "eval-level-count-empty";
        }
        else if (pendingCount > 0)
        {
            string noun = pendingCount == 1 ? "submission" : "submissions";
            countText = $"{pendingCount} {noun} to grade";
            countClass = "eval-level-count-pending";
        }
        else
        {
            string noun = totalCount == 1 ? "submission" : "submissions";
            countText = $"{totalCount} {noun} graded";
            countClass = "eval-level-count-complete";
        }

        Label countLabel = new Label(countText);
        countLabel.AddToClassList("eval-level-count");
        countLabel.AddToClassList(countClass);
        infoSection.Add(countLabel);
        card.Add(infoSection);

        Button openButton = new Button(onOpen) { text = "Grade Level →" };
        openButton.AddToClassList("eval-level-btn");
        card.Add(openButton);
        return card;
    }
}
using System;
using UnityEngine.UIElements;

public static class EvalLevelCardFactory
{
    public static VisualElement Create(S_Niveau level, int pendingSubmissionsCount, Action onOpen)
    {
        // 1. Conteneur principal (La Carte)
        VisualElement card = new VisualElement();
        card.AddToClassList("eval-level-card");

        // 2. Section Informations
        VisualElement infoSection = new VisualElement();

        Label titleLabel = new Label(level.Nom);
        titleLabel.AddToClassList("eval-level-title");
        infoSection.Add(titleLabel);

        // Affiche dynamiquement le nombre de devoirs d'étudiants importés pour ce niveau
        string countText = pendingSubmissionsCount > 0
            ? $"📂 {pendingSubmissionsCount} Submissions to grade"
            : "✅ All graded / No files";
        Label countLabel = new Label(countText);
        countLabel.AddToClassList("eval-level-count");
        infoSection.Add(countLabel);

        card.Add(infoSection);

        // 3. Bouton d'action pour ouvrir l'Écran 2
        Button openBtn = new Button(onOpen) { text = "Open Level" };
        openBtn.AddToClassList("eval-level-btn");
        card.Add(openBtn);

        return card;
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public class DashboardController : MonoBehaviour
{
    private Label totalLevelsLabel;
    private Label totalQuestionsLabel;
    private Label totalPendingLabel;

    // Conteneur de la grille du bas définie dans ton DashboardView.uxml
    private VisualElement dashboardLevelsGrid;

    private DashboardService dashboardService;
    private LevelService levelService;
    private NavigationController navigationController;

    public void Initialize(VisualElement root)
    {
        dashboardService = new DashboardService();
        levelService = new LevelService();
        navigationController = GetComponent<NavigationController>();

        // Liaison des compteurs de statistiques
        totalLevelsLabel = root.Q<Label>("total-levels");
        totalQuestionsLabel = root.Q<Label>("total-questions");
        totalPendingLabel = root.Q<Label>("total-evaluations");

        // Liaison de la grille du bas d'après ton DashboardView.uxml
        dashboardLevelsGrid = root.Q<VisualElement>("dashboard-levels-grid");

        // Lancement synchronisé des briques graphiques
        RefreshDashboardStats();
        LoadDashboardLevelsGrid();
    }

    public void RefreshDashboardStats()
    {
        if (dashboardService == null) return;
        var stats = dashboardService.GetDashboardStats();

        if (totalLevelsLabel != null) totalLevelsLabel.text = stats.levels.ToString();
        if (totalQuestionsLabel != null) totalQuestionsLabel.text = stats.questions.ToString();
        if (totalPendingLabel != null) totalPendingLabel.text = stats.evaluations.ToString();
    }

    // 📚 ALIMENTE LA GRILLE AVEC LES VRAIS NIVEAUX DE TA BASE DE DONNÉES !
    public void LoadDashboardLevelsGrid()
    {
        if (dashboardLevelsGrid == null || levelService == null) return;
        dashboardLevelsGrid.Clear();

        // Récupération des 4 niveaux insérés par ton SeedNiveaux
        List<S_Niveau> listLevels = levelService.GetLevels();

        foreach (var level in listLevels)
        {
            // 1. Instanciation du bloc de carte adaptatif configuré dans ton USS
            VisualElement card = new VisualElement();
            card.AddToClassList("level-card");

            // 2. Section de contenu textuel
            VisualElement topSection = new VisualElement();

            Label title = new Label(level.Nom);
            title.style.fontSize = 18;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = new StyleColor(new Color(0.12f, 0.22f, 0.39f)); // var(--primary)
            topSection.Add(title);

            Label desc = new Label(string.IsNullOrEmpty(level.Description) ? "Proficiency training content." : level.Description);
            desc.style.color = new StyleColor(new Color(0.39f, 0.45f, 0.55f));
            desc.style.fontSize = 13;
            desc.style.marginTop = 6;
            desc.style.whiteSpace = WhiteSpace.Normal; // Retour automatique à la ligne responsive
            topSection.Add(desc);

            card.Add(topSection);

            // 3. Bouton "Open" ancré de façon rectiligne au bas de la carte
            Button btnOpen = new Button(() => {
                if (navigationController != null) navigationController.ShowQuestionnaires(level.Nom);
            })
            { text = "Open Content →" };

            // 🌟 VERSION STRICTEMENT CONFORME AUX PROPRIÉTÉS DE L'INTERFACE ISTYLE :
            btnOpen.style.backgroundColor = new StyleColor(new Color(0.18f, 0.36f, 0.6f)); // var(--secondary)
            btnOpen.style.color = new StyleColor(Color.white);

            // En UI Toolkit, on applique le rayon sur chaque coin pour faire un arrondi propre
            btnOpen.style.borderTopLeftRadius = new StyleLength(6f);
            btnOpen.style.borderTopRightRadius = new StyleLength(6f);
            btnOpen.style.borderBottomLeftRadius = new StyleLength(6f);
            btnOpen.style.borderBottomRightRadius = new StyleLength(6f);

            // Les largeurs de bordures s'appliquent également par côté
            btnOpen.style.borderLeftWidth = new StyleFloat(0f);
            btnOpen.style.borderRightWidth = new StyleFloat(0f);
            btnOpen.style.borderTopWidth = new StyleFloat(0f);
            btnOpen.style.borderBottomWidth = new StyleFloat(0f);

            // Espacements internes et externes conformes
            btnOpen.style.paddingTop = new StyleLength(8f);
            btnOpen.style.paddingBottom = new StyleLength(8f);
            btnOpen.style.marginTop = new StyleLength(16f);

            // Typographie et curseur d'action de souris
            btnOpen.style.unityFontStyleAndWeight = new StyleEnum<FontStyle>(FontStyle.Bold);
            // 🌟 LA CORRECTION DÉFINITIVE POUR LE CURSEUR :
            // On utilise la classe Cursor du package UI Elements, ce qui évite d'utiliser UnityEditor !
            // 🌟 LA LIGNE SÉCURISÉE AVEC LE CHEMIN EXPLICITE :


            card.Add(btnOpen);

            // Ajout de la carte complétée dans ta grille adaptative infinie
            dashboardLevelsGrid.Add(card);
        }

        Debug.Log($"[DASHBOARD GRILLE] {listLevels.Count} cartes de niveaux générées avec succès de manière responsive.");
    }
}

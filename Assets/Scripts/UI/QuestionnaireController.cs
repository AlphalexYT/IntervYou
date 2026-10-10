using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class QuestionnaireController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private VisualElement questionnairesGrid;
    private QuestionnaireService questionnaireService;
    private NavigationController navigationController;
    private QuestionController questionController;
    private S_Niveau currentLevel;

    public void Initialize(VisualElement root, NavigationController nav, QuestionController questionCtrl)
    {
        rootVisualElement = root; // Mémorisation pour injecter le Pop-up par-dessus l'UI actuelle
        navigationController = nav;
        questionController = questionCtrl;
        questionnaireService = new QuestionnaireService();
        questionnairesGrid = root.Q<VisualElement>("questionnaires-grid");

        var backBtn = root.Q<Button>("back-to-dashboard-button");
        if (backBtn != null) backBtn.clicked += BackToDashboard;
    }

    public void LoadQuestionnaires(S_Niveau level)
    {
        currentLevel = level;

        // Configuration dynamique du bouton supérieur "+ Add Questionnaire" dans la bannière fixe
        navigationController.ConfigureHeaderButton("+ Add Questionnaire", () => OpenCreateQuestionnaireModal());

        // On appelle la méthode exacte du NavigationController pour l'écran 3 (Questionnaires)
        navigationController.ShowQuestionnaires(level.Nom);

        questionnairesGrid.Clear();

        List<S_Questionnaire> questionnaires = questionnaireService.GetQuestionnairesByLevel(level.IdNiveau);

        foreach (var questionnaire in questionnaires)
        {
            // 1. Récupération du vrai nombre de questions via le service
            int realQuestionCount = questionnaireService.GetQuestionCountByQuestionnaire(questionnaire.IdQuestionnaire);

            // 2. Envoi à la Factory avec les fonctions d'actions réelles branchées
            VisualElement card = QuestionnaireCardFactory.Create(
                questionnaire,
                realQuestionCount,
                onOpen: () => OpenQuestionnaire(questionnaire),
                onEdit: () => OpenEditQuestionnaireModal(questionnaire),
                onDelete: () => ConfirmDeleteQuestionnaire(questionnaire)
            );

            questionnairesGrid.Add(card);
        }
    }

    // ➕ FORMULAIRE D'AJOUT (Pop-up)
    private void OpenCreateQuestionnaireModal()
    {
        List<string> fields = new() { "Title", "Description" };

        ModalWindowFactory.OpenForm(rootVisualElement, "New Questionnaire", fields, null, (results) =>
        {
            string title = results["Title"];
            string desc = results["Description"];

            if (!string.IsNullOrEmpty(title))
            {
                // Insertion SQLite
                questionnaireService.AddQuestionnaire(title, desc, currentLevel.IdNiveau);
                // Rafraîchissement immédiat de la grille
                LoadQuestionnaires(currentLevel);
            }
        });
    }

    // ✏️ FORMULAIRE DE MODIFICATION (Pop-up)
    private void OpenEditQuestionnaireModal(S_Questionnaire questionnaire)
    {
        List<string> fields = new() { "Title", "Description" };

        // Pré-remplissage avec les valeurs existantes
        Dictionary<string, string> existingData = new()
        {
            { "Title", questionnaire.Titre },
            { "Description", questionnaire.Description }
        };

        ModalWindowFactory.OpenForm(rootVisualElement, "Edit Questionnaire", fields, existingData, (results) =>
        {
            questionnaire.Titre = results["Title"];
            questionnaire.Description = results["Description"];

            if (!string.IsNullOrEmpty(questionnaire.Titre))
            {
                // Mise à jour SQLite
                questionnaireService.UpdateQuestionnaire(questionnaire);
                LoadQuestionnaires(currentLevel);
            }
        });
    }

    // 🗑️ CONFIRMATION DE SUPPRESSION
    private void ConfirmDeleteQuestionnaire(S_Questionnaire questionnaire)
    {
        // Utilisation de la structure de formulaire sans champ pour faire une boîte de dialogue de confirmation
        ModalWindowFactory.OpenForm(rootVisualElement, $"Delete '{questionnaire.Titre}'?", new List<string>(), null, (results) =>
        {
            // Suppression SQLite
            questionnaireService.DeleteQuestionnaire(questionnaire.IdQuestionnaire);
            LoadQuestionnaires(currentLevel);
        });
    }

    private void OpenQuestionnaire(S_Questionnaire questionnaire)
    {
        // On appelle la méthode exacte du NavigationController pour l'écran 4 (Questions)
        navigationController.ShowQuestions(currentLevel.Nom, questionnaire.Titre);

        // On passe l'identifiant du questionnaire au QuestionController pour qu'il affiche sa liste
        questionController.LoadQuestions(questionnaire.IdQuestionnaire, currentLevel);
    }

    private void BackToDashboard()
    {
        // Si l'utilisateur clique sur Retour depuis la liste des questionnaires, il retourne à l'écran principal
        navigationController.ShowDashboard();
    }
}

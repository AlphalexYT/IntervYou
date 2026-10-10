using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class TriggerController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private VisualElement triggersGrid;
    private DeclencheurService declencheurService;
    private NavigationController navigationController;
    private QuestionController questionController;

    // Sauvegardes contextuelles pour le retour arrière et l'ajout SQLite
    private int currentQuestionnaireId;
    private int currentQuestionId;

    public void Initialize(VisualElement root, NavigationController nav, QuestionController questionCtrl)
    {
        rootVisualElement = root; // Mémorisation pour pouvoir injecter le Pop-up par-dessus l'UI
        navigationController = nav;
        questionController = questionCtrl;
        declencheurService = new DeclencheurService();
        triggersGrid = root.Q<VisualElement>("triggers-grid");

        // LIAISON DU BOUTON RETOUR INTELLIGENT
        var backBtn = root.Q<Button>("back-to-questions-button");
        if (backBtn != null)
        {
            backBtn.clicked += BackToQuestions;
        }
    }

    // Version surchargée appelée par le QuestionController
    public void LoadDeclencheurs(int idQuestion, int idQuestionnaire)
    {
        currentQuestionnaireId = idQuestionnaire;
        currentQuestionId = idQuestion;

        // Configuration dynamique du bouton "+ Add Trigger" dans l'en-tête fixe
        navigationController.ConfigureHeaderButton("+ Add Trigger", () => OpenCreateTriggerModal());

        LoadDeclencheurs(idQuestion);
    }

    public void LoadDeclencheurs(int idQuestion)
    {
        if (triggersGrid == null) return;
        triggersGrid.Clear();

        var declencheurs = declencheurService.GetDeclencheursByQuestion(idQuestion);

        foreach (var declencheur in declencheurs)
        {
            // Appel à la Factory en injectant les vraies fonctions d'action
            VisualElement card = TriggerCardFactory.Create(
                declencheur,
                onEdit: () => OpenEditTriggerModal(declencheur),
                onDelete: () => ConfirmDeleteTrigger(declencheur)
            );

            triggersGrid.Add(card);
        }
    }

    // ➕ FORMULAIRE D'AJOUT (Pop-up)
    private void OpenCreateTriggerModal()
    {
        List<string> fields = new() { "Keyword", "Points", "Rebound Question ID" };

        ModalWindowFactory.OpenForm(rootVisualElement, "New Trigger", fields, null, (results) =>
        {
            string keyword = results["Keyword"];

            // Sécurité de parsing pour le champ numérique "Points"
            int.TryParse(results["Points"], out int points);

            // Sécurité de parsing pour le champ optionnel (rebond)
            int? reboundId = null;
            if (int.TryParse(results["Rebound Question ID"], out int parsedRebound))
            {
                reboundId = parsedRebound;
            }

            if (!string.IsNullOrEmpty(keyword))
            {
                // Insertion SQLite
                declencheurService.AddDeclencheur(keyword, points, currentQuestionId, reboundId);
                // Rechargement immédiat
                LoadDeclencheurs(currentQuestionId);
            }
        });
    }

    // ✏️ FORMULAIRE DE MODIFICATION (Pop-up)
    private void OpenEditTriggerModal(S_Declencheur declencheur)
    {
        List<string> fields = new() { "Keyword", "Points", "Rebound Question ID" };

        // Pré-remplissage des champs textuels du formulaire
        Dictionary<string, string> existingData = new()
        {
            { "Keyword", declencheur.MotCle },
            { "Points", declencheur.Points.ToString() },
            { "Rebound Question ID", declencheur.IdQuestionDestination.HasValue ? declencheur.IdQuestionDestination.ToString() : string.Empty }
        };

        ModalWindowFactory.OpenForm(rootVisualElement, "Edit Trigger", fields, existingData, (results) =>
        {
            declencheur.MotCle = results["Keyword"];

            int.TryParse(results["Points"], out int points);
            declencheur.Points = points;

            if (int.TryParse(results["Rebound Question ID"], out int parsedRebound))
            {
                declencheur.IdQuestionDestination = parsedRebound;
            }
            else
            {
                declencheur.IdQuestionDestination = null;
            }

            if (!string.IsNullOrEmpty(declencheur.MotCle))
            {
                // Mise à jour SQLite
                declencheurService.UpdateDeclencheur(declencheur);
                LoadDeclencheurs(currentQuestionId);
            }
        });
    }

    // 🗑️ DIALOGUE DE SUPPRESSION
    private void ConfirmDeleteTrigger(S_Declencheur declencheur)
    {
        // On réutilise la ModalWindowFactory sans champs de saisie pour en faire une boîte de confirmation
        ModalWindowFactory.OpenForm(rootVisualElement, $"Delete '{declencheur.MotCle}'?", new List<string>(), null, (results) =>
        {
            // Suppression SQLite effective
            declencheurService.DeleteDeclencheur(declencheur.IdDeclencheur);
            LoadDeclencheurs(currentQuestionId);
        });
    }

    private void BackToQuestions()
    {
        if (currentQuestionnaireId != 0)
        {
            navigationController.ShowQuestions("Levels", "Questionnaire");
            questionController.LoadQuestions(currentQuestionnaireId);
        }
        else
        {
            navigationController.ShowDashboard();
        }
    }
}

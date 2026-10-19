using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class QuestionController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private VisualElement questionsGrid;
    private QuestionService questionService;
    private NavigationController navigationController;
    private TriggerController triggerController;

    // Sauvegardes contextuelles pour le retour arrière et le rafraîchissement SQLite
    private int currentLevelId;
    private string currentLevelNom;
    private int currentQuestionnaireId;

    public void Initialize(VisualElement root, NavigationController nav, TriggerController triggerCtrl)
    {
        rootVisualElement = root; // Mémorisation essentielle pour afficher les pop-ups par-dessus l'UI
        navigationController = nav;
        triggerController = triggerCtrl;
        questionService = new QuestionService();
        questionsGrid = root.Q<VisualElement>("questions-grid");

        // Liaison du bouton retour
        var backBtn = root.Q<Button>("back-to-questionnaires-button");
        if (backBtn != null)
        {
            backBtn.clicked += BackToQuestionnaires;
        }
    }

    // Version surchargée pour recevoir le contexte du niveau actuel (appelée par QuestionnaireController)
    public void LoadQuestions(int idQuestionnaire, S_Niveau level)
    {
        currentLevelId = level.IdNiveau;
        currentLevelNom = level.Nom;

        LoadQuestions(idQuestionnaire);
    }

    public void LoadQuestions(int idQuestionnaire)
    {
        currentQuestionnaireId = idQuestionnaire;

        // Configuration dynamique du bouton supérieur "+ Add Question" dans la bannière d'en-tête fixe
        navigationController.ConfigureHeaderButton("+ Add Question", () => OpenCreateQuestionModal());

        if (questionsGrid == null) return;
        questionsGrid.Clear();

        // Récupération de la liste des questions depuis votre service SQLite
        List<S_Questions> questions = questionService.GetQuestionsByQuestionnaire(idQuestionnaire);

        foreach (var question in questions)
        {
            // Appel à la Factory pour générer la carte propre avec ses boutons alignés et branchés
            VisualElement card = QuestionCardFactory.Create(
                question,
                onOpen: () => OpenQuestion(question),
                onEdit: () => OpenEditQuestionModal(question),
                onDelete: () => ConfirmDeleteQuestion(question)
            );

            questionsGrid.Add(card);
        }
    }

    // ➕ FORMULAIRE D'AJOUT (Pop-up)
    private void OpenCreateQuestionModal()
    {
        List<string> fields = new() { "Question Text", "Display Order" };

        ModalWindowFactory.OpenForm(rootVisualElement, "New Question", fields, null, (results) =>
        {
            string texte = results["Question Text"];

            // Sécurité de parsing pour le champ de tri numérique "Ordre"
            int.TryParse(results["Display Order"], out int ordre);

            if (!string.IsNullOrEmpty(texte))
            {
                // Insertion SQLite
                questionService.AddQuestion(texte, ordre, currentQuestionnaireId);
                // Rafraîchissement immédiat de la grille
                LoadQuestions(currentQuestionnaireId);
            }
        });
    }

    // ✏️ FORMULAIRE DE MODIFICATION (Pop-up)
    private void OpenEditQuestionModal(S_Questions question)
    {
        List<string> fields = new() { "Question Text", "Display Order" };

        // Pré-remplissage avec les valeurs existantes
        Dictionary<string, string> existingData = new()
        {
            { "Question Text", question.Texte },
            { "Display Order", question.Ordre.ToString() }
        };

        ModalWindowFactory.OpenForm(rootVisualElement, "Edit Question", fields, existingData, (results) =>
        {
            question.Texte = results["Question Text"];

            int.TryParse(results["Display Order"], out int ordre);
            question.Ordre = ordre;

            if (!string.IsNullOrEmpty(question.Texte))
            {
                // Mise à jour SQLite
                questionService.UpdateQuestion(question);
                LoadQuestions(currentQuestionnaireId);
            }
        });
    }

    // 🗑️ CONFIRMATION DE SUPPRESSION
    private void ConfirmDeleteQuestion(S_Questions question)
    {
        // Utilisation de la structure de formulaire vide pour agir comme boîte de dialogue de confirmation
        ModalWindowFactory.OpenForm(rootVisualElement, $"Delete this question?", new List<string>(), null, (results) =>
        {
            // Suppression SQLite
            questionService.DeleteQuestion(question.IdQuestion);
            LoadQuestions(currentQuestionnaireId);
        });
    }

    private void OpenQuestion(S_Questions question)
    {
        navigationController.ShowTriggers(question.Texte);
        triggerController.LoadDeclencheurs(question.IdQuestion, question.IdQuestionnaire);
    }

    private void BackToQuestionnaires()
    {
        if (!string.IsNullOrEmpty(currentLevelNom))
        {
            // Retour intelligent : recharge et réaffiche les questionnaires de ce niveau
            navigationController.ShowQuestionnaires(currentLevelNom);
        }
        else
        {
            // Sécurité si le contexte a été perdu
            navigationController.ShowDashboard();
        }
    }
}

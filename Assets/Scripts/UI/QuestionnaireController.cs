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
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        navigationController = nav;
        questionController = questionCtrl;
        questionnaireService = new QuestionnaireService();
        questionnairesGrid = root.Q<VisualElement>("questionnaires-grid");

        Button backButton = root.Q<Button>("back-to-dashboard-button");
        if (backButton != null)
        {
            backButton.clicked -= BackToLevels;
            backButton.clicked += BackToLevels;
        }

        questionController?.SetQuestionnaireController(this);
    }

    public void LoadQuestionnaires(S_Niveau level)
    {
        if (level == null)
            return;

        currentLevel = level;
        navigationController?.ShowQuestionnaires(level.Nom);
        navigationController?.ConfigureHeaderButton("+ Add Questionnaire", OpenCreateQuestionnaireModal);

        if (questionnairesGrid == null || questionnaireService == null)
            return;

        questionnairesGrid.Clear();
        List<S_Questionnaire> questionnaires = questionnaireService.GetQuestionnairesByLevel(level.IdNiveau);

        foreach (S_Questionnaire questionnaire in questionnaires)
        {
            int questionCount = questionnaireService.GetQuestionCountByQuestionnaire(questionnaire.IdQuestionnaire);
            VisualElement card = QuestionnaireCardFactory.Create(
                questionnaire,
                questionCount,
                onOpen: () => OpenQuestionnaire(questionnaire),
                onEdit: () => OpenEditQuestionnaireModal(questionnaire),
                onDelete: () => ConfirmDeleteQuestionnaire(questionnaire));
            questionnairesGrid.Add(card);
        }

        if (questionnaires.Count == 0)
        {
            questionnairesGrid.Add(UIEmptyStateFactory.Create(
                "No questionnaires available yet",
                "Create a questionnaire to organize the interview questions for this level.",
                "+ Create your first questionnaire",
                OpenCreateQuestionnaireModal));
        }
    }

    private void OpenCreateQuestionnaireModal()
    {
        if (currentLevel == null)
            return;

        List<string> fields = new List<string> { "Title", "Description" };
        ModalWindowFactory.OpenForm(rootVisualElement, "New questionnaire", fields, null, results =>
        {
            string title = results["Title"];
            if (string.IsNullOrWhiteSpace(title))
                return;

            questionnaireService.AddQuestionnaire(title, results["Description"], currentLevel.IdNiveau);
            LoadQuestionnaires(currentLevel);
        });
    }

    private void OpenEditQuestionnaireModal(S_Questionnaire questionnaire)
    {
        List<string> fields = new List<string> { "Title", "Description" };
        Dictionary<string, string> existingData = new Dictionary<string, string>
        {
            { "Title", questionnaire.Titre },
            { "Description", questionnaire.Description }
        };

        ModalWindowFactory.OpenForm(rootVisualElement, "Edit questionnaire", fields, existingData, results =>
        {
            string title = results["Title"];
            if (string.IsNullOrWhiteSpace(title))
                return;

            questionnaire.Titre = title;
            questionnaire.Description = results["Description"];
            questionnaireService.UpdateQuestionnaire(questionnaire);
            LoadQuestionnaires(currentLevel);
        });
    }

    private void ConfirmDeleteQuestionnaire(S_Questionnaire questionnaire)
    {
        ModalWindowFactory.OpenForm(
            rootVisualElement,
            $"Delete '{questionnaire.Titre}'?",
            new List<string>(),
            null,
            results =>
            {
                questionnaireService.DeleteQuestionnaire(questionnaire.IdQuestionnaire);
                LoadQuestionnaires(currentLevel);
            },
            "Delete");
    }

    private void OpenQuestionnaire(S_Questionnaire questionnaire)
    {
        navigationController?.ShowQuestions(currentLevel.Nom, questionnaire.Titre);
        questionController?.LoadQuestions(questionnaire.IdQuestionnaire, currentLevel, questionnaire.Titre);
    }

    private void BackToLevels()
    {
        navigationController?.ShowLevelsPage();
    }
}

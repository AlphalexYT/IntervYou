using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class QuestionnaireController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private VisualElement questionnairesGrid;
    private VisualElement cardActionsOverlay;
    private QuestionnaireService questionnaireService;
    private NavigationController navigationController;
    private QuestionController questionController;
    private QuestionFlowController questionFlowController;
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
        cardActionsOverlay = root.Q<VisualElement>("card-actions-overlay");
        if (cardActionsOverlay == null && root.panel != null)
            cardActionsOverlay = root.panel.visualTree.Q<VisualElement>("card-actions-overlay");

        Button backButton = root.Q<Button>("back-to-dashboard-button");
        if (backButton != null)
        {
            backButton.clicked -= BackToLevels;
            backButton.clicked += BackToLevels;
        }

        questionController?.SetQuestionnaireController(this);
        questionFlowController = new QuestionFlowController(
            root,
            navigationController,
            onBack: () => LoadQuestionnaires(currentLevel));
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

        for (int index = 0; index < questionnaires.Count; index++)
        {
            S_Questionnaire questionnaire = questionnaires[index];
            int questionCount = questionnaireService.GetQuestionCountByQuestionnaire(questionnaire.IdQuestionnaire);
            VisualElement card = QuestionnaireCardFactory.Create(
                questionnaire,
                index + 1,
                questionCount,
                onOpen: () => OpenQuestionnaire(questionnaire),
                onEdit: () => OpenEditQuestionnaireModal(questionnaire),
                onDelete: () => ConfirmDeleteQuestionnaire(questionnaire),
                actionMenuHost: cardActionsOverlay);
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

        Debug.Log("[QUESTIONNAIRE UI] Opening create form for level " + currentLevel.IdNiveau + ".");
        List<string> fields = new List<string> { "Title", "Description" };
        ModalWindowFactory.OpenFormWithResult(
            rootVisualElement,
            "New questionnaire",
            fields,
            null,
            results =>
            {
                if (!results.TryGetValue("Title", out string title) || string.IsNullOrWhiteSpace(title))
                    return "Enter a questionnaire title before saving.";

                results.TryGetValue("Description", out string description);
                bool created = questionnaireService.AddQuestionnaire(
                    title.Trim(),
                    description ?? string.Empty,
                    currentLevel.IdNiveau);
                if (!created)
                {
                    Debug.LogWarning("[QUESTIONNAIRE] Create returned no saved row for the active teacher.");
                    return "The questionnaire could not be created. Please try again.";
                }

                LoadQuestionnaires(currentLevel);
                return null;
            });
    }

    private void OpenEditQuestionnaireModal(S_Questionnaire questionnaire)
    {
        if (questionnaire == null)
            return;

        Debug.Log("[QUESTIONNAIRE UI] Opening edit form for questionnaire " + questionnaire.IdQuestionnaire + ".");
        List<string> fields = new List<string> { "Title", "Description" };
        Dictionary<string, string> existingData = new Dictionary<string, string>
        {
            { "Title", questionnaire.Titre ?? string.Empty },
            { "Description", questionnaire.Description ?? string.Empty }
        };

        ModalWindowFactory.OpenFormWithResult(
            rootVisualElement,
            "Edit questionnaire",
            fields,
            existingData,
            results =>
            {
                if (!results.TryGetValue("Title", out string title) || string.IsNullOrWhiteSpace(title))
                    return "Enter a questionnaire title before saving.";

                results.TryGetValue("Description", out string description);
                bool updated = questionnaireService.UpdateQuestionnaire(
                    questionnaire.IdQuestionnaire,
                    title.Trim(),
                    description ?? string.Empty);
                if (!updated)
                {
                    Debug.LogWarning("[QUESTIONNAIRE] Update did not affect a questionnaire owned by the active teacher.");
                    return "The changes could not be saved. Refresh the page and try again.";
                }

                LoadQuestionnaires(currentLevel);
                return null;
            });
    }
    private void ConfirmDeleteQuestionnaire(S_Questionnaire questionnaire)
    {
        // Student results are never deleted: a questionnaire with submissions cannot be deleted
        // (the service enforces the same rule).
        int submissions = 0;
        try
        {
            submissions = questionnaireService.CountStudentSubmissions(questionnaire.IdQuestionnaire);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[QUESTIONNAIRE UI] Could not count submissions: " + exception.Message);
        }

        if (submissions > 0)
        {
            ModalWindowFactory.OpenForm(
                rootVisualElement,
                // Short title: the shared modal shows the title on one line.
                $"Can't delete: {submissions} student submission{(submissions == 1 ? " uses" : "s use")} it",
                new List<string>(),
                null,
                results => { },
                "OK");
            return;
        }

        ModalWindowFactory.OpenFormWithResult(
            rootVisualElement,
            $"Delete '{questionnaire.Titre}'?",
            new List<string>(),
            null,
            results =>
            {
                string error = questionnaireService.TryDeleteQuestionnaire(questionnaire.IdQuestionnaire);
                if (error != null)
                    return error;
                LoadQuestionnaires(currentLevel);
                return null;
            },
            "Delete");
    }

    // Opening a questionnaire shows its workspace (questions, triggers and follow-up questions).
    private void OpenQuestionnaire(S_Questionnaire questionnaire)
    {
        if (questionFlowController == null)
        {
            Debug.LogError("[QUESTIONNAIRES] The questionnaire workspace is not available.");
            return;
        }

        questionFlowController.Open(currentLevel, questionnaire);
    }

    private void BackToLevels()
    {
        navigationController?.ShowLevelsPage();
    }
}

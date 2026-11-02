using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class QuestionController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private VisualElement questionsGrid;
    private VisualElement cardActionsOverlay;
    private QuestionService questionService;
    private NavigationController navigationController;
    private TriggerController triggerController;
    private QuestionnaireController questionnaireController;

    private S_Niveau currentLevel;
    private string currentLevelName;
    private string currentQuestionnaireTitle;
    private int currentQuestionnaireId;

    public void Initialize(VisualElement root, NavigationController nav, TriggerController triggerCtrl)
    {
        Initialize(root, nav, triggerCtrl, null);
    }

    public void Initialize(
        VisualElement root,
        NavigationController nav,
        TriggerController triggerCtrl,
        QuestionnaireController questionnaireCtrl)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        navigationController = nav;
        triggerController = triggerCtrl;
        questionnaireController = questionnaireCtrl;
        questionService = new QuestionService();
        questionsGrid = root.Q<VisualElement>("questions-grid");
        cardActionsOverlay = root.Q<VisualElement>("card-actions-overlay");
        if (cardActionsOverlay == null && root.panel != null)
            cardActionsOverlay = root.panel.visualTree.Q<VisualElement>("card-actions-overlay");

        Button backButton = root.Q<Button>("back-to-questionnaires-button");
        if (backButton != null)
        {
            backButton.clicked -= BackToQuestionnaires;
            backButton.clicked += BackToQuestionnaires;
        }
    }

    public void SetQuestionnaireController(QuestionnaireController controller)
    {
        questionnaireController = controller;
    }

    public void LoadQuestions(int idQuestionnaire, S_Niveau level)
    {
        LoadQuestions(idQuestionnaire, level, navigationController != null
            ? navigationController.CurrentQuestionnaireTitle
            : null);
    }

    public void LoadQuestions(int idQuestionnaire, S_Niveau level, string questionnaireTitle)
    {
        currentLevel = level;
        currentLevelName = level != null ? level.Nom : currentLevelName;
        currentQuestionnaireTitle = questionnaireTitle;
        LoadQuestions(idQuestionnaire);
    }

    public void LoadQuestions(int idQuestionnaire)
    {
        currentQuestionnaireId = idQuestionnaire;
        if (string.IsNullOrWhiteSpace(currentQuestionnaireTitle) && navigationController != null)
            currentQuestionnaireTitle = navigationController.CurrentQuestionnaireTitle;

        navigationController?.ConfigureHeaderButton("+ Add Question", OpenCreateQuestionModal);

        if (questionsGrid == null || questionService == null)
            return;

        questionsGrid.Clear();
        List<S_Questions> questions = questionService.GetQuestionsByQuestionnaire(idQuestionnaire);

        for (int index = 0; index < questions.Count; index++)
        {
            S_Questions question = questions[index];
            int questionIndex = index + 1;
            VisualElement card = QuestionCardFactory.Create(
                question,
                questionIndex,
                onOpen: () => OpenQuestion(question, questionIndex),
                onEdit: () => OpenEditQuestionModal(question),
                onDelete: () => ConfirmDeleteQuestion(question),
                actionMenuHost: cardActionsOverlay);
            questionsGrid.Add(card);
        }

        if (questions.Count == 0)
        {
            questionsGrid.Add(UIEmptyStateFactory.Create(
                "No questions yet",
                "Add the first question to build this questionnaire.",
                "Add question",
                OpenCreateQuestionModal));
        }
    }

    private void OpenCreateQuestionModal()
    {
        List<string> fields = new List<string> { "Question text", "Display order" };
        ModalWindowFactory.OpenForm(rootVisualElement, "New question", fields, null, results =>
        {
            string text = results["Question text"];
            int.TryParse(results["Display order"], out int order);
            if (string.IsNullOrWhiteSpace(text))
                return;

            questionService.AddQuestion(text, order, currentQuestionnaireId);
            LoadQuestions(currentQuestionnaireId);
        });
    }

    private void OpenEditQuestionModal(S_Questions question)
    {
        List<string> fields = new List<string> { "Question text", "Display order" };
        Dictionary<string, string> existingData = new Dictionary<string, string>
        {
            { "Question text", question.Texte },
            { "Display order", question.Ordre.ToString() }
        };

        ModalWindowFactory.OpenForm(rootVisualElement, "Edit question", fields, existingData, results =>
        {
            string text = results["Question text"];
            if (string.IsNullOrWhiteSpace(text))
                return;

            question.Texte = text;
            int.TryParse(results["Display order"], out int order);
            question.Ordre = order;
            questionService.UpdateQuestion(question);
            LoadQuestions(currentQuestionnaireId);
        });
    }

    private void ConfirmDeleteQuestion(S_Questions question)
    {
        ModalWindowFactory.OpenFormWithResult(
            rootVisualElement,
            "Delete this question and its follow-up tree?",
            new List<string>(),
            null,
            results =>
            {
                if (!questionService.DeleteQuestion(question.IdQuestion))
                    return "The question and its follow-up tree could not be deleted. Refresh the page and try again.";

                LoadQuestions(currentQuestionnaireId);
                return null;
            },
            "Delete");
    }
    private void OpenQuestion(S_Questions question, int questionIndex)
    {
        triggerController?.LoadDeclencheurs(
            question.IdQuestion,
            question.IdQuestionnaire,
            currentLevelName,
            currentQuestionnaireTitle,
            question.Texte,
            questionIndex.ToString());
    }

    public void ShowQuestionnairesForCurrentLevel()
    {
        BackToQuestionnaires();
    }

    public void ShowQuestionList()
    {
        if (currentQuestionnaireId <= 0)
            return;

        navigationController?.ShowQuestions(currentLevelName, currentQuestionnaireTitle);
        LoadQuestions(currentQuestionnaireId);
    }

    private void BackToQuestionnaires()
    {
        if (currentLevel != null && questionnaireController != null)
        {
            questionnaireController.LoadQuestionnaires(currentLevel);
            return;
        }

        if (!string.IsNullOrWhiteSpace(currentLevelName))
        {
            navigationController?.ShowQuestionnaires(currentLevelName);
            return;
        }

        navigationController?.ShowLevelsPage();
    }
}

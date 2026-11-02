using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class TriggerController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private VisualElement triggersGrid;
    private Label targetQuestionLabel;
    private DeclencheurService declencheurService;
    private NavigationController navigationController;
    private QuestionController questionController;

    private int currentQuestionnaireId;
    private int currentQuestionId;
    private string currentLevelName;
    private string currentQuestionnaireTitle;
    private string currentQuestionText;

    public void Initialize(VisualElement root, NavigationController nav, QuestionController questionCtrl)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        navigationController = nav;
        questionController = questionCtrl;
        declencheurService = new DeclencheurService();
        triggersGrid = root.Q<VisualElement>("triggers-grid");
        targetQuestionLabel = root.Q<Label>("target-question-label");

        Button backButton = root.Q<Button>("back-to-questions-button");
        if (backButton != null)
        {
            backButton.clicked -= BackToQuestions;
            backButton.clicked += BackToQuestions;
        }
    }

    public void LoadDeclencheurs(int idQuestion, int idQuestionnaire)
    {
        LoadDeclencheurs(
            idQuestion,
            idQuestionnaire,
            navigationController != null ? navigationController.CurrentLevelName : null,
            navigationController != null ? navigationController.CurrentQuestionnaireTitle : null,
            null);
    }

    public void LoadDeclencheurs(int idQuestion, int idQuestionnaire, string levelName, string questionnaireTitle)
    {
        LoadDeclencheurs(idQuestion, idQuestionnaire, levelName, questionnaireTitle, null);
    }

    public void LoadDeclencheurs(
        int idQuestion,
        int idQuestionnaire,
        string levelName,
        string questionnaireTitle,
        string questionText)
    {
        currentQuestionId = idQuestion;
        currentQuestionnaireId = idQuestionnaire;
        currentLevelName = levelName;
        currentQuestionnaireTitle = questionnaireTitle;
        currentQuestionText = questionText;

        if (targetQuestionLabel != null)
        {
            string targetQuestion = string.IsNullOrWhiteSpace(currentQuestionText)
                ? "Question text unavailable."
                : currentQuestionText.Trim();
            targetQuestionLabel.text = "Target Question: " + targetQuestion;
        }

        navigationController?.ConfigureHeaderButton("+ Add Trigger", OpenCreateTriggerModal);
        LoadDeclencheurs(idQuestion);
    }
    public void LoadDeclencheurs(int idQuestion)
    {
        if (triggersGrid == null || declencheurService == null)
            return;

        triggersGrid.Clear();
        List<S_Declencheur> triggers = declencheurService.GetDeclencheursByQuestion(idQuestion);

        foreach (S_Declencheur trigger in triggers)
        {
            VisualElement card = TriggerCardFactory.Create(
                trigger,
                onEdit: () => OpenEditTriggerModal(trigger),
                onDelete: () => ConfirmDeleteTrigger(trigger));
            triggersGrid.Add(card);
        }

        if (triggers.Count == 0)
        {
            triggersGrid.Add(UIEmptyStateFactory.Create(
                "No triggers defined",
                "Add keywords and scoring rules to identify relevant answers.",
                "Add a trigger",
                OpenCreateTriggerModal));
        }
    }

    private void OpenCreateTriggerModal()
    {
        List<string> fields = new List<string> { "Keyword", "Points", "Follow-up question ID" };
        ModalWindowFactory.OpenForm(rootVisualElement, "New trigger", fields, null, results =>
        {
            string keyword = results["Keyword"];
            int.TryParse(results["Points"], out int points);
            int? reboundId = int.TryParse(results["Follow-up question ID"], out int parsedId)
                ? parsedId
                : (int?)null;

            if (string.IsNullOrWhiteSpace(keyword))
                return;

            declencheurService.AddDeclencheur(keyword, points, currentQuestionId, reboundId);
            LoadDeclencheurs(currentQuestionId);
        });
    }

    private void OpenEditTriggerModal(S_Declencheur trigger)
    {
        List<string> fields = new List<string> { "Keyword", "Points", "Follow-up question ID" };
        Dictionary<string, string> existingData = new Dictionary<string, string>
        {
            { "Keyword", trigger.MotCle },
            { "Points", trigger.Points.ToString() },
            { "Follow-up question ID", trigger.IdQuestionDestination.HasValue
                ? trigger.IdQuestionDestination.Value.ToString()
                : string.Empty }
        };

        ModalWindowFactory.OpenForm(rootVisualElement, "Edit trigger", fields, existingData, results =>
        {
            string keyword = results["Keyword"];
            if (string.IsNullOrWhiteSpace(keyword))
                return;

            trigger.MotCle = keyword;
            int.TryParse(results["Points"], out int points);
            trigger.Points = points;
            trigger.IdQuestionDestination = int.TryParse(results["Follow-up question ID"], out int parsedId)
                ? parsedId
                : (int?)null;

            declencheurService.UpdateDeclencheur(trigger);
            LoadDeclencheurs(currentQuestionId);
        });
    }

    private void ConfirmDeleteTrigger(S_Declencheur trigger)
    {
        ModalWindowFactory.OpenForm(
            rootVisualElement,
            $"Delete trigger '{trigger.MotCle}'?",
            new List<string>(),
            null,
            results =>
            {
                declencheurService.DeleteDeclencheur(trigger.IdDeclencheur);
                LoadDeclencheurs(currentQuestionId);
            },
            "Delete");
    }

    private void BackToQuestions()
    {
        if (currentQuestionnaireId == 0)
        {
            navigationController?.ShowLevelsPage();
            return;
        }

        if (!string.IsNullOrWhiteSpace(currentLevelName) &&
            !string.IsNullOrWhiteSpace(currentQuestionnaireTitle))
        {
            navigationController?.ShowQuestions(currentLevelName, currentQuestionnaireTitle);
        }
        else
        {
            navigationController?.ShowQuestions("Levels", "Questionnaire");
        }

        questionController?.LoadQuestions(currentQuestionnaireId);
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class TriggerController : MonoBehaviour
{
    private VisualElement rootVisualElement;
    private VisualElement triggersGrid;
    private VisualElement emptyStateElement;
    private DeclencheurService declencheurService;
    private QuestionService questionService;
    private NavigationController navigationController;
    private QuestionController questionController;

    private int currentQuestionnaireId;
    private int currentQuestionId;
    private string currentLevelName;
    private string currentQuestionnaireTitle;
    private string currentQuestionText;
    private string currentQuestionType = "Principale";
    private string currentQuestionIndexPath = "1";
    private Label triggerQuestionTitle;
    private Button editQuestionTextButton;
    private Button deleteQuestionButton;
    private Button backButton;
    private readonly Stack<TriggerNavigationContext> parentQuestions = new Stack<TriggerNavigationContext>();
    private readonly List<string> questionTrail = new List<string>();

    private sealed class TriggerNavigationContext
    {
        public int QuestionId;
        public string QuestionText;
        public string QuestionType;
        public string QuestionIndexPath;
        public List<string> Trail;
    }

    public void Initialize(VisualElement root, NavigationController nav, QuestionController questionCtrl)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        navigationController = nav;
        questionController = questionCtrl;
        declencheurService = new DeclencheurService();
        questionService = new QuestionService();
        triggersGrid = root.Q<VisualElement>("triggers-grid");
        triggerQuestionTitle = root.Q<Label>("trigger-question-title");
        editQuestionTextButton = root.Q<Button>("edit-rebound-question-button");
        deleteQuestionButton = root.Q<Button>("delete-rebound-question-button");
        if (deleteQuestionButton != null)
        {
            deleteQuestionButton.clicked -= ConfirmDeleteCurrentReboundQuestion;
            deleteQuestionButton.clicked += ConfirmDeleteCurrentReboundQuestion;
        }
        if (editQuestionTextButton != null)
        {
            editQuestionTextButton.clicked -= OpenEditCurrentReboundQuestion;
            editQuestionTextButton.clicked += OpenEditCurrentReboundQuestion;
        }

        backButton = root.Q<Button>("back-to-questions-button");
        if (backButton != null)
        {
            backButton.clicked -= BackToQuestions;
            backButton.clicked += BackToQuestions;
        }
    }

    public void LoadDeclencheurs(int idQuestion, int idQuestionnaire)
    {
        LoadDeclencheurs(idQuestion, idQuestionnaire,
            navigationController != null ? navigationController.CurrentLevelName : null,
            navigationController != null ? navigationController.CurrentQuestionnaireTitle : null);
    }

    public void LoadDeclencheurs(int idQuestion, int idQuestionnaire, string levelName, string questionnaireTitle)
    {
        S_Questions question = questionService.GetQuestionById(idQuestion, idQuestionnaire);
        LoadDeclencheurs(idQuestion, idQuestionnaire, levelName, questionnaireTitle,
            question != null ? question.Texte : string.Empty,
            navigationController != null ? navigationController.CurrentQuestionIndexPath : "1");
    }

    public void LoadDeclencheurs(
        int idQuestion,
        int idQuestionnaire,
        string levelName,
        string questionnaireTitle,
        string questionText)
    {
        string indexPath = navigationController != null &&
                           !string.IsNullOrWhiteSpace(navigationController.CurrentQuestionIndexPath)
            ? navigationController.CurrentQuestionIndexPath
            : "1";
        LoadDeclencheurs(idQuestion, idQuestionnaire, levelName, questionnaireTitle, questionText, indexPath);
    }

    public void LoadDeclencheurs(
        int idQuestion,
        int idQuestionnaire,
        string levelName,
        string questionnaireTitle,
        string questionText,
        string questionIndexPath)
    {
        S_Questions selectedQuestion = questionService != null
            ? questionService.GetQuestionById(idQuestion, idQuestionnaire)
            : null;
        currentQuestionId = idQuestion;
        currentQuestionnaireId = idQuestionnaire;
        currentLevelName = levelName;
        currentQuestionnaireTitle = questionnaireTitle;
        currentQuestionType = selectedQuestion != null && !string.IsNullOrWhiteSpace(selectedQuestion.TypeQuestion)
            ? selectedQuestion.TypeQuestion
            : "Principale";
        currentQuestionIndexPath = NormalizeQuestionIndexPath(questionIndexPath);

        string resolvedQuestionText = selectedQuestion != null ? selectedQuestion.Texte : questionText;
        currentQuestionText = string.IsNullOrWhiteSpace(resolvedQuestionText)
            ? "Question " + idQuestion
            : resolvedQuestionText.Trim();

        parentQuestions.Clear();
        questionTrail.Clear();
        questionTrail.Add(FormatCurrentQuestionTrailEntry());
        UpdateTriggerNavigation();
        navigationController?.ConfigureHeaderButton("+ Add Trigger", OpenCreateTriggerModal);
        RefreshTriggerList();
    }

    private string NormalizeQuestionIndexPath(string indexPath)
    {
        if (string.IsNullOrWhiteSpace(indexPath))
            return "1";
        string normalized = indexPath.Trim();
        if (normalized.StartsWith("Q", System.StringComparison.OrdinalIgnoreCase))
            normalized = normalized.Substring(1);
        return string.IsNullOrWhiteSpace(normalized) ? "1" : normalized;
    }

    private string FormatCurrentQuestionTrailEntry()
    {
        return "Q" + currentQuestionIndexPath + ". " + currentQuestionText;
    }
    public void LoadDeclencheurs(int idQuestion)
    {
        S_Questions question = questionService.GetQuestionById(idQuestion, currentQuestionnaireId);
        LoadDeclencheurs(
            idQuestion,
            question != null ? question.IdQuestionnaire : currentQuestionnaireId,
            currentLevelName,
            currentQuestionnaireTitle,
            question != null ? question.Texte : string.Empty,
            navigationController != null ? navigationController.CurrentQuestionIndexPath : "1");
    }

    private void UpdateTriggerNavigation()
    {
        if (backButton != null)
            backButton.text = parentQuestions.Count > 0
                ? "← Back to parent question"
                : "← Back to questions";

        if (triggerQuestionTitle != null)
            triggerQuestionTitle.text = "Target Question: " + FormatCurrentQuestionTrailEntry();
        DisplayStyle reboundActionDisplay = currentQuestionType == "Rebond"
            ? DisplayStyle.Flex
            : DisplayStyle.None;
        if (editQuestionTextButton != null)
            editQuestionTextButton.style.display = reboundActionDisplay;
        if (deleteQuestionButton != null)
            deleteQuestionButton.style.display = reboundActionDisplay;

        navigationController?.ShowTriggers(
            currentQuestionText,
            BuildTriggerBreadcrumb(),
            currentQuestionIndexPath,
            new List<string>(questionTrail),
            NavigateToBreadcrumbSegment);
    }

    private void NavigateToBreadcrumbSegment(int segmentIndex)
    {
        const int firstQuestionSegment = 5;

        if (segmentIndex == 0)
        {
            parentQuestions.Clear();
            questionTrail.Clear();
            navigationController?.ShowDashboard();
            return;
        }

        if (segmentIndex == 1)
        {
            parentQuestions.Clear();
            questionTrail.Clear();
            navigationController?.ShowLevelsPage();
            return;
        }

        if (segmentIndex == 2)
        {
            parentQuestions.Clear();
            questionTrail.Clear();
            questionController?.ShowQuestionnairesForCurrentLevel();
            return;
        }

        if (segmentIndex == 3 || segmentIndex == 4)
        {
            parentQuestions.Clear();
            questionTrail.Clear();
            questionController?.ShowQuestionList();
            return;
        }

        int targetQuestionIndex = segmentIndex < 0
            ? -segmentIndex - 1
            : segmentIndex - firstQuestionSegment;
        if (targetQuestionIndex < 0 || targetQuestionIndex >= questionTrail.Count)
            return;

        while (questionTrail.Count - 1 > targetQuestionIndex && parentQuestions.Count > 0)
        {
            TriggerNavigationContext parent = parentQuestions.Pop();
            currentQuestionId = parent.QuestionId;
            currentQuestionText = parent.QuestionText;
            currentQuestionType = parent.QuestionType;
            currentQuestionIndexPath = parent.QuestionIndexPath;
            questionTrail.Clear();
            questionTrail.AddRange(parent.Trail);
        }

        UpdateTriggerNavigation();
        navigationController?.ConfigureHeaderButton("+ Add Trigger", OpenCreateTriggerModal);
        RefreshTriggerList();
    }

    private string BuildTriggerBreadcrumb()
    {
        string breadcrumb = "Dashboard > Levels";
        if (!string.IsNullOrWhiteSpace(currentLevelName))
            breadcrumb += " > " + currentLevelName;
        if (!string.IsNullOrWhiteSpace(currentQuestionnaireTitle))
            breadcrumb += " > " + currentQuestionnaireTitle;
        breadcrumb += " > Questions";
        foreach (string question in questionTrail)
            breadcrumb += " > " + question;
        return breadcrumb + " > Triggers";
    }

    private void OpenDestinationTriggers(S_Declencheur trigger, string destinationIndexPath)
    {
        if (trigger == null || !trigger.IdQuestionDestination.HasValue)
            return;

        S_Questions destination = questionService.GetQuestionById(
            trigger.IdQuestionDestination.Value, currentQuestionnaireId);
        if (destination == null || destination.TypeQuestion != "Rebond")
        {
            Debug.LogWarning("[TRIGGERS] The selected follow-up question is unavailable or is not a rebound question.");
            return;
        }

        parentQuestions.Push(new TriggerNavigationContext
        {
            QuestionId = currentQuestionId,
            QuestionText = currentQuestionText,
            QuestionType = currentQuestionType,
            QuestionIndexPath = currentQuestionIndexPath,
            Trail = new List<string>(questionTrail)
        });

        currentQuestionId = destination.IdQuestion;
        currentQuestionText = destination.Texte;
        currentQuestionType = destination.TypeQuestion;
        currentQuestionIndexPath = destinationIndexPath;
        questionTrail.Add(FormatCurrentQuestionTrailEntry());
        UpdateTriggerNavigation();
        navigationController?.ConfigureHeaderButton("+ Add Trigger", OpenCreateTriggerModal);
        RefreshTriggerList();
    }
    public void RefreshTriggerList()
    {
        if (triggersGrid == null || declencheurService == null)
            return;

        // Remove the old empty state before rebuilding so it cannot remain over new rows.
        if (emptyStateElement != null)
        {
            emptyStateElement.style.display = DisplayStyle.None;
            emptyStateElement.RemoveFromHierarchy();
            emptyStateElement = null;
        }

        TriggerCardFactory.CloseOpenMenu();
        triggersGrid.Clear();
        List<S_Declencheur> triggers = declencheurService.GetDeclencheursByQuestion(currentQuestionId);

        for (int index = 0; index < triggers.Count; index++)
        {
            S_Declencheur trigger = triggers[index];
            string triggerIndexPath = currentQuestionIndexPath + "." + (index + 1);
            string followUpQuestionIndexPath = triggerIndexPath + ".A";
            VisualElement card = TriggerCardFactory.Create(
                trigger,
                onEdit: () => OpenEditTriggerModal(trigger),
                onDelete: () => ConfirmDeleteTrigger(trigger),
                onConfigureDestination: () => OpenDestinationTriggers(trigger, followUpQuestionIndexPath));
            triggersGrid.Add(card);
        }
        if (triggers.Count == 0)
        {
            emptyStateElement = UIEmptyStateFactory.Create(
                "No triggers defined",
                "Add keywords and scoring rules to identify relevant answers.",
                "Add a trigger",
                OpenCreateTriggerModal);
            triggersGrid.Add(emptyStateElement);
        }
    }

    private void ConfirmDeleteCurrentReboundQuestion()
    {
        if (currentQuestionId <= 0 || currentQuestionType != "Rebond")
            return;

        ModalWindowFactory.OpenFormWithResult(
            rootVisualElement,
            "Delete this rebound question and its nested follow-ups?",
            new List<string>(),
            null,
            results =>
            {
                if (!questionService.DeleteQuestion(currentQuestionId))
                    return "The rebound question tree could not be deleted. Refresh the page and try again.";

                BackToQuestions();
                return null;
            },
            "Delete question");
    }
    private void OpenEditCurrentReboundQuestion()
    {
        if (currentQuestionId <= 0 || currentQuestionType != "Rebond")
            return;

        Dictionary<string, string> existingData = new Dictionary<string, string>
        {
            { "Question text", currentQuestionText ?? string.Empty }
        };
        ModalWindowFactory.OpenFormWithResult(
            rootVisualElement,
            "Edit rebound question",
            new List<string> { "Question text" },
            existingData,
            results =>
            {
                string updatedText = results.TryGetValue("Question text", out string value)
                    ? value.Trim()
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(updatedText))
                    return "Enter the rebound question text.";
                if (!questionService.UpdateReboundQuestionText(
                        currentQuestionId, currentQuestionnaireId, updatedText))
                    return "The rebound question could not be updated. Refresh the page and try again.";

                currentQuestionText = updatedText;
                if (questionTrail.Count > 0)
                    questionTrail[questionTrail.Count - 1] = FormatCurrentQuestionTrailEntry();
                UpdateTriggerNavigation();
                RefreshTriggerList();
                return null;
            },
            "Save changes");
    }

    private const string NoFollowUpChoice = "No follow-up question";
    private const string CreateReboundChoice = "[ + Create a new rebound question... ]";

    private void OpenCreateTriggerModal()
    {
        if (currentQuestionId <= 0 || currentQuestionnaireId <= 0)
        {
            Debug.LogWarning("[TRIGGERS] Cannot create a trigger without an active question and questionnaire.");
            return;
        }

        List<S_Questions> destinations =
            questionService.GetQuestionDestinationOptions(currentQuestionnaireId, currentQuestionId);
        List<string> choices = new List<string> { CreateReboundChoice, NoFollowUpChoice };
        Dictionary<string, int> destinationIdsByChoice = new Dictionary<string, int>();
        foreach (S_Questions destination in destinations)
        {
            string choice = "Question " + destination.IdQuestion + ": " + destination.Texte;
            choices.Add(choice);
            destinationIdsByChoice[choice] = destination.IdQuestion;
        }

        ModalWindowFactory.OpenFormWithDropdown(
            rootVisualElement,
            "New trigger",
            new List<string> { "Keyword", "Points" },
            "Follow-up question",
            choices,
            NoFollowUpChoice,
            CreateReboundChoice,
            "New Rebound Question Text",
            results =>
            {
                string keyword = results.TryGetValue("Keyword", out string keywordValue)
                    ? keywordValue
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(keyword))
                    return "Enter a keyword before creating the trigger.";

                int.TryParse(results.TryGetValue("Points", out string pointsValue) ? pointsValue : null, out int points);
                string selected = results.TryGetValue("Follow-up question", out string selectedValue)
                    ? selectedValue
                    : NoFollowUpChoice;

                bool saved;
                if (selected == CreateReboundChoice)
                {
                    string reboundText = results.TryGetValue("New Rebound Question Text", out string textValue)
                        ? textValue
                        : string.Empty;
                    if (string.IsNullOrWhiteSpace(reboundText))
                        return "Enter the text for the new rebound question.";

                    saved = declencheurService.AddDeclencheurWithNewReboundQuestion(
                        keyword, points, currentQuestionId, currentQuestionnaireId, reboundText);
                }
                else
                {
                    int? destinationId = null;
                    if (destinationIdsByChoice.TryGetValue(selected, out int parsedId))
                        destinationId = parsedId;
                    else if (selected != NoFollowUpChoice)
                        return "Select a valid follow-up question.";

                    saved = declencheurService.AddDeclencheur(
                        keyword, points, currentQuestionId, destinationId);
                }

                if (!saved)
                {
                    Debug.LogWarning("[TRIGGERS] Trigger insert failed for question " + currentQuestionId + ".");
                    return "The trigger could not be saved. Check the selected follow-up question and try again.";
                }

                RefreshTriggerList();
                return null;
            });
    }
    private void OpenEditTriggerModal(S_Declencheur trigger)
    {
        List<string> fields = new List<string> { "Keyword", "Points" };
        List<string> choices = new List<string> { NoFollowUpChoice };
        Dictionary<string, int> destinationIdsByChoice = new Dictionary<string, int>();
        foreach (S_Questions destination in questionService.GetQuestionDestinationOptions(
                     currentQuestionnaireId, currentQuestionId))
        {
            string choice = "Question " + destination.IdQuestion + ": " + destination.Texte;
            choices.Add(choice);
            destinationIdsByChoice[choice] = destination.IdQuestion;
        }

        string initialChoice = NoFollowUpChoice;
        if (trigger.IdQuestionDestination.HasValue)
        {
            foreach (KeyValuePair<string, int> choice in destinationIdsByChoice)
            {
                if (choice.Value == trigger.IdQuestionDestination.Value)
                {
                    initialChoice = choice.Key;
                    break;
                }
            }
        }

        ModalWindowFactory.OpenFormWithDropdown(
            rootVisualElement,
            "Edit trigger",
            fields,
            "Follow-up question",
            choices,
            initialChoice,
            null,
            null,
            results =>
            {
                string keyword = results.TryGetValue("Keyword", out string keywordValue)
                    ? keywordValue
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(keyword))
                    return "Enter a keyword before saving the trigger.";

                int.TryParse(results.TryGetValue("Points", out string pointsValue) ? pointsValue : null, out int points);
                string selected = results.TryGetValue("Follow-up question", out string selectedValue)
                    ? selectedValue
                    : NoFollowUpChoice;
                int? destinationId = null;
                if (destinationIdsByChoice.TryGetValue(selected, out int selectedId))
                    destinationId = selectedId;
                else if (selected != NoFollowUpChoice)
                    return "Select a valid rebound question.";

                S_Declencheur updated = new S_Declencheur
                {
                    IdDeclencheur = trigger.IdDeclencheur,
                    MotCle = keyword,
                    Points = points,
                    IdQuestionSource = trigger.IdQuestionSource,
                    IdQuestionDestination = destinationId
                };
                if (!declencheurService.UpdateDeclencheur(updated))
                    return "The trigger could not be updated. Check the follow-up question and try again.";

                RefreshTriggerList();
                return null;
            });
    }
    private void ConfirmDeleteTrigger(S_Declencheur trigger)
    {
        ModalWindowFactory.OpenFormWithResult(
            rootVisualElement,
            $"Delete trigger '{trigger.MotCle}'?",
            new List<string>(),
            null,
            results =>
            {
                if (!declencheurService.DeleteDeclencheur(trigger.IdDeclencheur))
                    return "The trigger could not be deleted. Refresh the page and try again.";

                RefreshTriggerList();
                return null;
            },
            "Delete");
    }

    private void BackToQuestions()
    {
        if (parentQuestions.Count > 0)
        {
            TriggerNavigationContext parent = parentQuestions.Pop();
            currentQuestionId = parent.QuestionId;
            currentQuestionText = parent.QuestionText;
            currentQuestionType = parent.QuestionType;
            currentQuestionIndexPath = parent.QuestionIndexPath;
            questionTrail.Clear();
            questionTrail.AddRange(parent.Trail);
            UpdateTriggerNavigation();
            navigationController?.ConfigureHeaderButton("+ Add Trigger", OpenCreateTriggerModal);
            RefreshTriggerList();
            return;
        }

        if (currentQuestionnaireId == 0)
        {
            navigationController?.ShowLevelsPage();
            return;
        }

        if (!string.IsNullOrWhiteSpace(currentLevelName) &&
            !string.IsNullOrWhiteSpace(currentQuestionnaireTitle))
            navigationController?.ShowQuestions(currentLevelName, currentQuestionnaireTitle);
        else
            navigationController?.ShowQuestions("Levels", "Questionnaire");

        questionController?.LoadQuestions(currentQuestionnaireId);
    }
}
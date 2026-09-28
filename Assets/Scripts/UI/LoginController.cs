using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class LoginController : MonoBehaviour
{
    private UIDocument uiDocument;

    private TextField emailField;
    private TextField passwordField;

    private Button loginButton;

    private VisualElement loginView;
    private VisualElement dashboardView;

    private VisualElement loginContainer;

    private Label errorLabel;

    private AuthService authService;
    private VisualElement levelsGrid;
    private LevelService levelService;

    private VisualElement dashboardPage;
    private VisualElement levelsPage;

    private VisualElement questionnairesGrid;
    private QuestionnaireService questionnaireService;

    private Label pageTitle;
    private Label pageSubtitle;
    private Button backToDashboardButton;

    private Label breadcrumbLabel;

    private VisualElement questionnairePage;

    private VisualElement questionsGrid;

    private Button backToQuestionnairesButton;

    private QuestionService questionService;
    private S_Niveau currentLevel;

    private void OnEnable()
    {
        Debug.Log("LoginController chargé");

        uiDocument = GetComponent<UIDocument>();

        var root = uiDocument.rootVisualElement;

        loginView = root.Q<VisualElement>("login-view");
        dashboardView = root.Q<VisualElement>("dashboard-view");

        emailField = root.Q<TextField>("email-field");
        passwordField = root.Q<TextField>("password-field");

        loginButton = root.Q<Button>("login-button");

        errorLabel = root.Q<Label>("error-label");
        levelsGrid = root.Q<VisualElement>("levels-grid");
        loginContainer = root.Q<VisualElement>("login-container");

        dashboardPage =
             root.Q<VisualElement>("dashboard-page");

        levelsPage =
            root.Q<VisualElement>("levels-page");

        questionnairesGrid =
            root.Q<VisualElement>("questionnaires-grid");

        pageTitle =
             root.Q<Label>("page-title");

        pageSubtitle =
            root.Q<Label>("page-subtitle");
        backToDashboardButton =
          root.Q<Button>("back-to-dashboard-button");

        breadcrumbLabel =
                  root.Q<Label>("breadcrumb-label");

        questionnairePage =
            root.Q<VisualElement>("questionnaire-page");

        questionsGrid =
            root.Q<VisualElement>("questions-grid");

        backToQuestionnairesButton =
            root.Q<Button>("back-to-questionnaires-button");

        backToQuestionnairesButton.clicked +=
            BackToQuestionnaires;

        backToDashboardButton.clicked += BackToDashboard;

        authService = new AuthService();
        levelService = new LevelService();
        questionnaireService =
               new QuestionnaireService();

        questionService =
           new QuestionService();

        questionnairePage.style.display =
          DisplayStyle.None;

        levelsPage.style.display =
            DisplayStyle.None;



        Debug.Log(loginButton == null
            ? "Bouton introuvable"
            : "Bouton trouvé");

        loginButton.clicked += Login;
    }

    private void LoadQuestions(
    int idQuestionnaire
)
    {
        questionsGrid.Clear();

        var questions =
            questionService
            .GetQuestionsByQuestionnaire(
                idQuestionnaire
            );

        foreach (var question in questions)
        {
            VisualElement card =
                new VisualElement();

            card.AddToClassList(
                "question-card"
            );

            Label title =
                new Label(question.Texte);

            title.AddToClassList(
                "question-title"
            );

            card.Add(title);

            questionsGrid.Add(card);
        }
    }

    private void BackToQuestionnaires()
    {
        questionnairePage.style.display =
            DisplayStyle.None;

        levelsPage.style.display =
            DisplayStyle.Flex;

        pageTitle.text =
            currentLevel.Nom;

        pageSubtitle.text =
            "Manage questionnaires for this level.";

        breadcrumbLabel.text =
            $"Dashboard > {currentLevel.Nom}";
    }

    private void BackToDashboard()
    {
        questionnairePage.style.display =
         DisplayStyle.None;

        levelsPage.style.display =
            DisplayStyle.None;

        dashboardPage.style.display =
            DisplayStyle.Flex;

        breadcrumbLabel.text =
              "Dashboard";

        pageTitle.text =
            "Dashboard";

        pageSubtitle.text =
            "Manage interview content and student evaluations.";
    }

    private void OpenQuestionnaire(
     S_Questionnaire questionnaire
 )
    {
        levelsPage.style.display =
            DisplayStyle.None;

        questionnairePage.style.display =
            DisplayStyle.Flex;

        breadcrumbLabel.text =
            $"Dashboard > {currentLevel.Nom} > {questionnaire.Titre}";

        pageTitle.text =
            questionnaire.Titre;

        pageSubtitle.text =
            "Manage questions for this questionnaire.";

        LoadQuestions(
            questionnaire.IdQuestionnaire
        );
    }

    private void LoadQuestionnaires(int idNiveau)
    {
        questionnairesGrid.Clear();

        List<S_Questionnaire> questionnaires =
         questionnaireService.GetQuestionnairesByLevel(idNiveau);

        foreach (var questionnaire in questionnaires)
        {
            VisualElement card =
                new VisualElement();

            card.AddToClassList(
                "questionnaire-card"
            );

            Label title =
                new Label(questionnaire.Titre);

            title.AddToClassList(
                "questionnaire-title"
            );

            card.Add(title);

            Label description =
                new Label(
                    questionnaire.Description
                );

            description.AddToClassList(
                "questionnaire-description"
            );

            card.Add(description);

            Label stats =
                new Label("❓ 0 Questions");

            stats.AddToClassList(
                "questionnaire-stat"
            );

            card.Add(stats);

            VisualElement actions =
                new VisualElement();

            actions.AddToClassList(
                "questionnaire-actions"
            );

            Button openButton =
                new Button();

            openButton.text =
                "Open";

            openButton.clicked += () =>
            {
                OpenQuestionnaire(questionnaire);
            };

            Button editButton =
                new Button();

            editButton.text =
                "Edit";

            Button deleteButton =
                new Button();

            deleteButton.text =
                "Delete";

            actions.Add(openButton);
            actions.Add(editButton);
            actions.Add(deleteButton);

            card.Add(actions);

            questionnairesGrid.Add(card);
        }
    }

    private void OpenLevel(S_Niveau level)
    {
        Debug.Log(
            $"Ouverture du niveau : {level.Nom}"
        );

        dashboardPage.style.display =
            DisplayStyle.None;

        levelsPage.style.display =
            DisplayStyle.Flex;

        currentLevel = level;

        breadcrumbLabel.text =
            $"Dashboard > {level.Nom}";

        pageTitle.text =
            level.Nom;

        pageSubtitle.text =
            "Manage questionnaires for this level.";

        LoadQuestionnaires(level.IdNiveau);
    }

    private void LoadLevels()
    {
        levelsGrid.Clear();

        List<S_Niveau> levels =
                    levelService.GetLevels();

        Debug.Log("Nombre de niveaux : " + levels.Count);

        foreach (var level in levels)
        {
            QuestionnaireService questionnaireService =
                        new QuestionnaireService();

            var questionnairesDuNiveau =
                        questionnaireService
                       .GetQuestionnairesByLevel(
                         level.IdNiveau
                     );

            VisualElement card =
                           new VisualElement();

            card.AddToClassList("level-card");

            Label title =
                new Label(level.Nom);

            title.AddToClassList("card-title");

            card.Add(title);

            Label description =
                new Label(level.Description);

            description.AddToClassList(
                "card-description"
            );

            card.Add(description);

            Label questionnaires =
                               new Label(
                            $"📋 {questionnairesDuNiveau.Count} Questionnaires"
                );

            questionnaires.AddToClassList(
                "card-stat"
            );

            card.Add(questionnaires);

            Label questions =
                new Label("❓ 0 Questions");

            questions.AddToClassList(
                "card-stat"
            );

            card.Add(questions);

            Button openButton =
                new Button();

            openButton.text =
                "Open Level";

              openButton.clicked += () =>
                {
                    OpenLevel(level);
                };

            openButton.AddToClassList(
                "level-open-button"
            );

            card.Add(openButton);

            levelsGrid.Add(card);
        }
    }

    private void Login()
    {
        string email = emailField.value.Trim();
        string password = passwordField.value;

        if (string.IsNullOrWhiteSpace(email))
        {
            errorLabel.text =
                "Veuillez entrer un courriel.";

            return;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            errorLabel.text =
                "Veuillez entrer un mot de passe.";

            return;
        }

        bool authenticated =
            authService.Authenticate(
                email,
                password
            );

        if (authenticated)
        {
            errorLabel.text = "";

            Debug.Log("Connexion réussie");

            loginView.style.display =
                DisplayStyle.None;

            

            loginContainer.style.display = DisplayStyle.None;

            dashboardView.style.display = DisplayStyle.Flex;

            LoadLevels();

        }
        else
        {
            errorLabel.text =
                "Courriel ou mot de passe invalide.";
        }
    }


}
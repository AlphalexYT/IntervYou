using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement; 

public class LoginController : MonoBehaviour
{
    private UIDocument uiDocument;
    private TextField emailField;
    private TextField passwordField;
    private Button loginButton;
    private Label errorLabel;
    private VisualElement levelsGrid;

    private AuthService authService;
    private LevelService levelService;

    private NavigationController navigationController;
    private QuestionnaireController questionnaireController;
    private QuestionController questionController;
    private TriggerController triggerController;
    private DashboardController dashboardController;
    private ExportExamController exportExamController;
    private AccountController accountController;
    private GlossaryController glossaryController;

    // 1. Ajoutez la variable en haut du script avec les autres contrôleurs
    private EvaluationController evaluationController;

    private ImportSubmissionsController importSubmissionsController;


    private void OnEnable()
    {
        Debug.Log("LoginController initialisé (Architecture Unifiée Propre)");

        uiDocument = GetComponent<UIDocument>();
        if (uiDocument == null)
        {
            Debug.LogError("[DEBUG LOGIN] Composant UIDocument manquant sur ce GameObject !");
            return;
        }

        VisualElement root = uiDocument.rootVisualElement;

        // 1. Récupération automatique de TOUS les sous-modules attachés au même GameObject
        navigationController = GetComponent<NavigationController>();
        triggerController = GetComponent<TriggerController>();
        questionController = GetComponent<QuestionController>();
        questionnaireController = GetComponent<QuestionnaireController>();
        evaluationController = GetComponent<EvaluationController>();
        dashboardController = GetComponent<DashboardController>();
        exportExamController = GetComponent<ExportExamController>();
        importSubmissionsController = GetComponent<ImportSubmissionsController>();
        accountController = GetComponent<AccountController>();
        var registerController = GetComponent<RegisterController>();
        glossaryController = GetComponent<GlossaryController>();

        // 2. Diagnostics de sécurité de présence des scripts dans l'Inspecteur
        if (navigationController == null) Debug.LogError("[DEBUG LOGIN] ERREUR : Le composant NavigationController est INTROUVABLE sur ce GameObject !");
        else Debug.Log("[DEBUG LOGIN] SUCCÈS : NavigationController trouvé et prêt.");

        if (evaluationController == null) Debug.LogError("[DEBUG LOGIN] ERREUR : Le composant EvaluationController est INTROUVABLE sur ce GameObject ! Vous avez oublié de l'ajouter dans l'Inspecteur !");
        else Debug.Log("[DEBUG LOGIN] SUCCÈS : EvaluationController trouvé et prêt.");

        // 3. Liaison et programmation du lien "Sign Up" pour basculer vers l'inscription
        var signUpLink = root.Q<Label>("go-to-register-link");
        if (signUpLink != null)
        {
            signUpLink.RegisterCallback<ClickEvent>(evt =>
            {
                Debug.Log("[LOGIN] Clic sur 'Sign Up'. Bascule vers l'écran d'inscription...");
                if (navigationController != null)
                {
                    navigationController.ShowRegisterScreenOnly();
                }
            });
            Debug.Log("[DEBUG LOGIN] SUCCÈS : Le lien 'go-to-register-link' est branché.");
        }
        else
        {
            Debug.LogError("[DEBUG LOGIN] ERREUR UXML : Impossible de localiser 'go-to-register-link' dans LoginView.uxml !");
        }

        // 4. CHAÎNAGE STRICT ET INITIALISATION UNIQUE DE TOUS LES CONTROLEURS
        if (navigationController != null) navigationController.Initialize(root);

        if (registerController != null) registerController.Initialize(root, navigationController);
        if (accountController != null) accountController.Initialize(root);
        if (importSubmissionsController != null) importSubmissionsController.Initialize(root);
        if (evaluationController != null) evaluationController.Initialize(root, navigationController);
        if (exportExamController != null) exportExamController.Initialize(root);
        if (dashboardController != null) dashboardController.Initialize(root);
        if (glossaryController != null)
        {
            glossaryController.Initialize(root);
        }


        // Initialisation croisée et étanche de la gestion de contenu (Niveaux / Questions / Triggers)
        if (questionController != null)
            questionController.Initialize(root, navigationController, triggerController);

        if (triggerController != null)
        {
            triggerController.Initialize(root, navigationController, questionController);
        }
        else
        {
            Debug.LogError("[DEBUG LOGIN] ERREUR : Le composant TriggerController est manquant sur ce GameObject !");
        }

        if (questionnaireController != null)
            questionnaireController.Initialize(root, navigationController, questionController);

          glossaryController.Initialize(root);

        // 5. Liaison des éléments d'authentification du formulaire de Login
        emailField = root.Q<TextField>("email-field");
        passwordField = root.Q<TextField>("password-field");
        loginButton = root.Q<Button>("login-button");
        errorLabel = root.Q<Label>("error-label");
        levelsGrid = root.Q<VisualElement>("levels-grid");

        // Initialisation des services de données réels
        authService = new AuthService();
        levelService = new LevelService();

        // Raccordement de l'événement de connexion sur le bouton bleu Sign In
        if (loginButton != null)
        {
            loginButton.clicked += Login;
            Debug.Log("[DEBUG LOGIN] Bouton login trouvé et raccordé au clic.");
        }
        else
        {
            Debug.LogError("[DEBUG LOGIN] ERREUR UXML : Le bouton 'login-button' est introuvable ! Vérifie ton LoginView.uxml.");
        }

        // 🌟 RACORDEMENT DES BOUTONS DE RETOUR DE SCÈNE :
        var backCreditsLogin = root.Q<Button>("back-to-credits-login-btn");
        if (backCreditsLogin != null)
        {
            backCreditsLogin.clicked += LoadCreditsScene;
        }

        var backCreditsRegister = root.Q<Button>("back-to-credits-register-btn");
        if (backCreditsRegister != null)
        {
            backCreditsRegister.clicked += LoadCreditsScene;
        }

    }

    private void Login()
    {
        Debug.Log("LOGIN CLIQUÉ");
        string email = emailField.value.Trim();
        string password = passwordField.value;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            errorLabel.text = "Veuillez remplir tous les champs.";
            return;
        }

        if (authService.Authenticate(email, password))
        {
            errorLabel.text = "";
            S_Enseignant currentTeacher = authService.GetTeacherProfile(email);
            if (currentTeacher != null)
            {
                navigationController.UpdateTeacherHeader(currentTeacher);

                // 🌟 AJOUT : On transmet le profil au module Mon Compte
                if (accountController != null)
                {
                    accountController.SetupProfileData(currentTeacher);
                }
            }
            navigationController.ShowDashboard();

            LoadLevels();
        }

        else
        {
            errorLabel.text = "Courriel ou mot de passe invalide.";
        }
    }

    private void LoadCreditsScene()
    {
        Debug.Log("[SCENE] Clic sur retour. Chargement de la scène de crédits...");

        // 🌟 REMPLACE "CreditsScene" par le NOM EXACT de ton autre scène dans Unity !
        SceneManager.LoadScene("Credits");
    }


    private void LoadLevels()
    {
        // 1. Aller chercher les deux grilles distinctes dans le root global
        var root = uiDocument.rootVisualElement;
        VisualElement dashboardGrid = root.Q<VisualElement>("dashboard-levels-grid");
        VisualElement sidebarGrid = root.Q<VisualElement>("sidebar-levels-grid");

        if (dashboardGrid != null) dashboardGrid.Clear();
        if (sidebarGrid != null) sidebarGrid.Clear();

        List<S_Niveau> levels = levelService.GetLevels();

        foreach (var level in levels)
        {
            var questService = new QuestionnaireService();
            var questionnairesDuNiveau = questService.GetQuestionnairesByLevel(level.IdNiveau);
            int realQuestionCount = levelService.GetQuestionCountByLevel(level.IdNiveau);

            // 2. Création de la carte pour le Dashboard
            VisualElement cardForDashboard = LevelCardFactory.Create(
                level,
                questionnairesDuNiveau.Count,
                realQuestionCount,
                () => questionnaireController.LoadQuestionnaires(level)
            );

            // 3. Création d'une copie conforme de la carte pour la page Levels
            VisualElement cardForSidebar = LevelCardFactory.Create(
                level,
                questionnairesDuNiveau.Count,
                realQuestionCount,
                () => questionnaireController.LoadQuestionnaires(level)
            );

            // 4. Distribution dans les deux conteneurs d'onglets
            if (dashboardGrid != null) dashboardGrid.Add(cardForDashboard);
            if (sidebarGrid != null) sidebarGrid.Add(cardForSidebar);
        }
    }

}


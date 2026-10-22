using UnityEngine;
using UnityEngine.UIElements;
using System;

public class NavigationController : MonoBehaviour
{
    private VisualElement loginView;
    private VisualElement dashboardView;
    private VisualElement loginContainer;
    private VisualElement registerView;

    // Les conteneurs de pages étanches définis dans MainLayout.uxml
    private VisualElement dashboardPage;     // Écran 1 : Dashboard (Stats + Niveaux)
    private VisualElement levelsPage;        // Écran 2 : Niveaux Seuls (Via Sidebar)
    private VisualElement questionnairePage; // Écran 3 : Liste des Questionnaires
    private VisualElement questionsPage;     // Écran 4 : Liste des Questions
    private VisualElement triggersPage;      // Écran 5 : Liste des Triggers
    private VisualElement importSubmissionsPage; // Nouvelle page d'importation
    private VisualElement accountPage;       // Onglet Mon Compte
    private VisualElement exportExamPage;    // Nouvelle page d'exportation

    // Parcours imbriqué de l'évaluation à 3 écrans autonomes
    private VisualElement evalLevelsPage;
    private VisualElement evalStudentsPage;
    private VisualElement evalWorkspacePage;

    private VisualElement glossaryPage;      

    private Label pageTitle;
    private Label pageSubtitle;
    private Label breadcrumbLabel;
    private Button headerActionButton;

    // Configuration des labels de l'enseignant connecté
    private Label teacherNameLabel;
    private Label teacherRoleLabel;
    private Label teacherEmailLabel;

    // Références vers les boutons de la Sidebar pour gérer l'état actif
    private Button dashboardBtn;
    private Button levelsBtn;
    private Button importSubmissionsBtn;
    private Button exportExamBtn;
    private Button evaluationsBtn;
    private Button accountBtn;
    private Button glossaryBtn;

    public void Initialize(VisualElement root)
    {
        loginView = root.Q<VisualElement>("login-view");
        dashboardView = root.Q<VisualElement>("dashboard-view");
        loginContainer = root.Q<VisualElement>("login-container");

        dashboardPage = root.Q<VisualElement>("dashboard-page");
        levelsPage = root.Q<VisualElement>("levels-page");
        questionnairePage = root.Q<VisualElement>("questionnaire-page");
        questionsPage = root.Q<VisualElement>("questions-page");
        triggersPage = root.Q<VisualElement>("triggers-page");
        accountPage = root.Q<VisualElement>("account-page");
        importSubmissionsPage = root.Q<VisualElement>("import-submissions-page");
        exportExamPage = root.Q<VisualElement>("export-exam-page");

        evalLevelsPage = root.Q<VisualElement>("eval-levels-page");
        evalStudentsPage = root.Q<VisualElement>("eval-students-page");
        evalWorkspacePage = root.Q<VisualElement>("eval-workspace-page");
        glossaryPage = root.Q<VisualElement>("glossary-page");

        pageTitle = root.Q<Label>("page-title");
        pageSubtitle = root.Q<Label>("page-subtitle");
        breadcrumbLabel = root.Q<Label>("breadcrumb-label");
        headerActionButton = root.Q<Button>("header-action-button");

        registerView = root.Q<VisualElement>("register-view");

        // Liaison du lien "Sign In" de la page d'inscription pour revenir en arrière
        var goToLoginLink = root.Q<Label>("go-to-login-link");
        if (goToLoginLink != null) goToLoginLink.RegisterCallback<ClickEvent>(evt => ShowLoginScreenOnly());


        // Liaison avec les identifiants exacts de votre MainLayout.uxml
        teacherNameLabel = root.Q<Label>("teacher-name");
        teacherRoleLabel = root.Q<Label>("teacher-role");
        teacherEmailLabel = root.Q<Label>("teacher-email");
        

        var logoutBtn = root.Q<Button>("logout-button");
        if (logoutBtn != null) logoutBtn.clicked += ShowLoginView;

        // Liaison et écouteur d'action du bouton d'exportation
        exportExamBtn = root.Q<Button>("export-exam-button");
        if (exportExamBtn != null) exportExamBtn.clicked += ShowExportExamPage;

        // Liaison des boutons de la barre latérale (Sidebar)
        dashboardBtn = root.Q<Button>("dashboard-button");
        if (dashboardBtn != null) dashboardBtn.clicked += ShowDashboard;

        levelsBtn = root.Q<Button>("levels-button");
        if (levelsBtn != null) levelsBtn.clicked += ShowLevelsPage;

        // Liaison et écouteur d'action pour le nouveau bouton Glossary de Interv_You
        glossaryBtn = root.Q<Button>("glossary-button");
        if (glossaryBtn != null)
        {
            glossaryBtn.clicked += ShowGlossaryPage;
            Debug.Log("[DEBUG NAV] Le bouton Glossary de la Sidebar est connecté au clic !");
        }
        else
        {
            Debug.LogError("[DEBUG NAV] ❌ Impossible de trouver 'glossary-button' dans MainLayout.uxml !");
        }

        evaluationsBtn = root.Q<Button>("evaluations-button");
        if (evaluationsBtn != null) evaluationsBtn.clicked += ShowEvaluationsPage;

        importSubmissionsBtn = root.Q<Button>("import-submissions-button");
        if (importSubmissionsBtn != null) importSubmissionsBtn.clicked += ShowImportSubmissionsPage;

        accountBtn = root.Q<Button>("account-button");
        if (accountBtn != null) accountBtn.clicked += ShowAccountPage;

        // ---- SÉCURITÉS ET TRAÇAGE DU NAVIGATEUR ----
        if (importSubmissionsPage == null) Debug.LogError("[DEBUG NAV] ERREUR UXML : Conteneur 'import-submissions-page' introuvable.");
        if (exportExamPage == null) Debug.LogError("[DEBUG NAV] ERREUR UXML : Conteneur 'export-exam-page' introuvable.");
    }

    public void UpdateTeacherHeader(S_Enseignant prof)
    {
        if (prof == null) return;
        if (teacherNameLabel != null) teacherNameLabel.text = $"Welcome back, {prof.Prenom} {prof.Nom}";
        if (teacherEmailLabel != null) teacherEmailLabel.text = prof.Courriel;
        if (teacherRoleLabel != null) teacherRoleLabel.text = "English Teacher";
    }

    // 🚪 DÉCONNEXION : Réaffiche l'écran de login et réinitialise l'interface
    public void ShowLoginView()
    {
        // 1. On masque le panneau complet du Dashboard et de la Sidebar
        if (dashboardView != null) dashboardView.style.display = DisplayStyle.None;

        // 2. On réaffiche le conteneur du Login
        if (loginContainer != null) loginContainer.style.display = DisplayStyle.Flex;
        if (loginView != null) loginView.style.display = DisplayStyle.Flex;

        // 3. Optionnel : Réinitialisation de l'en-tête pour effacer les données de la prof déconnectée
        if (teacherNameLabel != null) teacherNameLabel.text = "Welcome back, Teacher";
        if (teacherEmailLabel != null) teacherEmailLabel.text = "teacher@cegep.ca";

        Debug.Log("[LOGOUT] L'enseignant s'est déconnecté. Retour à l'écran de connexion.");
    }

    // 📖 ONGLET SIDEBAR : Page de Gestion du Glossaire Autonome (Interv_You)
    public void ShowGlossaryPage()
    {
        SetAllPagesHidden(); // Cache hermétiquement le Dashboard, Account, etc.

        if (glossaryPage != null)
        {
            glossaryPage.style.display = DisplayStyle.Flex; // 🌟 ALLUME LA PAGE ICI !
            Debug.Log("[DEBUG NAV] Succès : La page Glossary est maintenant visible (Flex).");
        }
        else
        {
            Debug.LogError("[DEBUG NAV] ❌ Impossible d'afficher la page car 'glossaryPage' est NULL !");
        }

        UpdateActiveSidebarItem(glossaryBtn); // Met le bouton en surbrillance bleue

        // Mise à jour de la bannière supérieure commune
        breadcrumbLabel.text = "Dashboard > Glossary";
        pageTitle.text = "Vocabulary Glossary";
        pageSubtitle.text = "Manage your technical keywords, expressions, and default scoring values for Interv_You.";

        ConfigureHeaderButton(string.Empty, null); // Masque le bouton +Add global

        // 🌟 RECHARGE AUTOMATIQUE DU DICTIONNAIRE SQLITE DIRECTEMENT À L'ÉCRAN
        var glossaryCtrl = GetComponent<GlossaryController>();
        if (glossaryCtrl != null)
        {
            glossaryCtrl.RefreshGlossaryList();
        }
    }


    // Affiche l'écran Register et masque l'écran Login
    public void ShowRegisterScreenOnly()
    {
        if (loginView != null) loginView.style.display = DisplayStyle.None;
        if (registerView != null) registerView.style.display = DisplayStyle.Flex;
    }


    // Retourne à l'écran Login et masque l'écran Register
    public void ShowLoginScreenOnly()
    {
        if (registerView != null) registerView.style.display = DisplayStyle.None;
        if (loginView != null) loginView.style.display = DisplayStyle.Flex;
    }

    public void ShowExportExamPage()
    {
        SetAllPagesHidden();
        if (exportExamPage != null) exportExamPage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(exportExamBtn);

        breadcrumbLabel.text = "Dashboard > Export Exam";
        pageTitle.text = "Export Exam Subject";
        pageSubtitle.text = "Generate compressed exam packages for student evaluations.";

        // 🌟 RELANCE AUTOMATIQUE DU RECHARGEMENT DES NIVEAUX SQL D'EXPORT
        var exportCtrl = GetComponent<ExportExamController>();
        if (exportCtrl != null)
        {
            exportCtrl.LoadExportLevels();
        }

        ConfigureHeaderButton(string.Empty, null);
    }


    // 🏠 1. Onglet Dashboard (Statistiques + Raccourcis Niveaux)
    public void ShowDashboard()
    {
        SetAllPagesHidden();
        if (dashboardPage != null) dashboardPage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(dashboardBtn);

        breadcrumbLabel.text = "Dashboard";
        pageTitle.text = "Dashboard";
        pageSubtitle.text = "Manage interview content and student evaluations.";

        ConfigureHeaderButton(string.Empty, null);
    }

    // 📚 2. Onglet Levels (Affiche la liste des Niveaux SEULE)
    public void ShowLevelsPage()
    {
        SetAllPagesHidden();
        if (levelsPage != null) levelsPage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(levelsBtn);

        breadcrumbLabel.text = "Dashboard > Levels";
        pageTitle.text = "Levels";
        pageSubtitle.text = "Select a proficiency level to manage its content.";

        ConfigureHeaderButton(string.Empty, null);
    }

    // 📥 3. Onglet Import ZIPs (Page d'importation Teams)
    public void ShowImportSubmissionsPage()
    {
        SetAllPagesHidden();
        if (importSubmissionsPage != null) importSubmissionsPage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(importSubmissionsBtn);

        breadcrumbLabel.text = "Dashboard > Import Submissions";
        pageTitle.text = "Import Student Submissions";
        pageSubtitle.text = "Bulk import student interview files (.zip) collected from Microsoft Teams into Interv_You.";

        ConfigureHeaderButton(string.Empty, null);
    }

    // 📝 4. Onglet Évaluations (Écran 1 : Choix du niveau à corriger)
    public void ShowEvaluationsPage()
    {
        SetAllPagesHidden();
        if (evalLevelsPage != null) evalLevelsPage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(evaluationsBtn);

        breadcrumbLabel.text = "Dashboard > Evaluations";
        pageTitle.text = "Evaluations";
        pageSubtitle.text = "Select a level to view student submissions.";

        // Recharge automatique des cartes de niveaux depuis SQLite
        var evalCtrl = GetComponent<EvaluationController>();
        if (evalCtrl != null)
        {
            evalCtrl.LoadEvaluationLevels();
        }

        ConfigureHeaderButton(string.Empty, null);
    }

    // ÉCRAN 2 : L'enseignant clique sur un Niveau -> Voit uniquement la liste des étudiants
    public void ShowEvaluationStudentsList(string levelNom)
    {
        SetAllPagesHidden();
        if (evalStudentsPage != null) evalStudentsPage.style.display = DisplayStyle.Flex;

        breadcrumbLabel.text = $"Dashboard > Evaluations > {levelNom}";
        pageTitle.text = $"{levelNom} Submissions";
        pageSubtitle.text = "Select a student to start grading.";
    }

    // ÉCRAN 3 : L'enseignant clique sur un Étudiant -> Voit l'espace de correction isolé
    public void ShowEvaluationWorkspace(string studentNom)
    {
        SetAllPagesHidden();
        if (evalWorkspacePage != null) evalWorkspacePage.style.display = DisplayStyle.Flex;

        breadcrumbLabel.text = $"Dashboard > Evaluations > Students > {studentNom}";
        pageTitle.text = $"Evaluating: {studentNom}";
        pageSubtitle.text = "Review recorded interview and submit feedback.";
    }

    // 👤 5. Onglet Mon Compte
    public void ShowAccountPage()
    {
        SetAllPagesHidden();
        if (accountPage != null) accountPage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(accountBtn);

        breadcrumbLabel.text = "Dashboard > My Account";
        pageTitle.text = "My Account";
        pageSubtitle.text = "Manage your teacher profile and settings.";

        ConfigureHeaderButton(string.Empty, null);
    }

    // 🔗 Clic sur "Open Level" -> Bascule sur les Questionnaires
    public void ShowQuestionnaires(string levelNom)
    {
        SetAllPagesHidden();
        if (questionnairePage != null) questionnairePage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(levelsBtn);

        breadcrumbLabel.text = $"Dashboard > Levels > {levelNom}";
        pageTitle.text = levelNom;
        pageSubtitle.text = "Manage questionnaires for this level.";
    }

    // 🔗 Clic sur "Open Questionnaire" -> Bascule sur les Questions
    public void ShowQuestions(string levelNom, string questionnaireTitre)
    {
        SetAllPagesHidden();
        if (questionsPage != null) questionsPage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(levelsBtn);


        breadcrumbLabel.text = $"Dashboard > Levels > {levelNom} > {questionnaireTitre}";
        pageTitle.text = questionnaireTitre;
        pageSubtitle.text = "Manage questions for this questionnaire.";
    }
    // 🔗 Clic sur "Triggers" -> Bascule sur les Déclencheurs
    public void ShowTriggers(string questionTexte)
    {
        SetAllPagesHidden();
        if (triggersPage != null) triggersPage.style.display = DisplayStyle.Flex;
        UpdateActiveSidebarItem(levelsBtn);
        breadcrumbLabel.text = "Dashboard > Levels > Questionnaires > Questions > Triggers";
        pageTitle.text = questionTexte;
        pageSubtitle.text = "Manage triggers for this question.";
    }
    // Configuration dynamique du bouton supérieur universel + Add dans la bannière supérieure verte
    public void ConfigureHeaderButton(string text, Action onClickAction)
    {
        if (headerActionButton == null) return;
        if (onClickAction == null)
        {
            headerActionButton.style.display = DisplayStyle.None;
            return;
        }
        headerActionButton.style.display = DisplayStyle.Flex;
        headerActionButton.text = text;
        headerActionButton.clickable = new Clickable(onClickAction);
    }
    // Gestion dynamique de la classe active sur les boutons de la Sidebar
    private void UpdateActiveSidebarItem(Button activeTemplateButton)
    {
        dashboardBtn?.RemoveFromClassList("sidebar-item-active");
        levelsBtn?.RemoveFromClassList("sidebar-item-active");
        evaluationsBtn?.RemoveFromClassList("sidebar-item-active");
        importSubmissionsBtn?.RemoveFromClassList("sidebar-item-active");
        accountBtn?.RemoveFromClassList("sidebar-item-active");
        exportExamBtn?.RemoveFromClassList("sidebar-item-active");
        
        glossaryBtn?.RemoveFromClassList("sidebar-item-active");
        activeTemplateButton?.AddToClassList("sidebar-item-active");
    }
    // Réinitialise proprement la visibilité de toutes les fenêtres de contenu (Étanche)
    private void SetAllPagesHidden()
    {
        if (loginView != null) loginView.style.display = DisplayStyle.None;
        if (loginContainer != null) loginContainer.style.display = DisplayStyle.None;
        if (dashboardView != null) dashboardView.style.display = DisplayStyle.Flex;
        if (exportExamPage != null) exportExamPage.style.display = DisplayStyle.None;
        if (dashboardPage != null) dashboardPage.style.display = DisplayStyle.None;
        if (levelsPage != null) levelsPage.style.display = DisplayStyle.None;
        if (questionnairePage != null) questionnairePage.style.display = DisplayStyle.None;
        if (questionsPage != null) questionsPage.style.display = DisplayStyle.None;
        if (triggersPage != null) triggersPage.style.display = DisplayStyle.None;
        if (importSubmissionsPage != null) importSubmissionsPage.style.display = DisplayStyle.None;
        if (accountPage != null) accountPage.style.display = DisplayStyle.None;
        if (glossaryPage != null) glossaryPage.style.display = DisplayStyle.None;
        // Masquage strict des sous-écrans du module Evaluations
        if (evalLevelsPage != null) evalLevelsPage.style.display = DisplayStyle.None;
        if (evalStudentsPage != null) evalStudentsPage.style.display = DisplayStyle.None;
        if (evalWorkspacePage != null) evalWorkspacePage.style.display = DisplayStyle.None;
    }
}






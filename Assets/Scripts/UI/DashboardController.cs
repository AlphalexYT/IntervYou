using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class DashboardController : MonoBehaviour
{
    private Label totalLevelsLabel;
    private Label totalQuestionsLabel;
    private Label totalPendingLabel;
    private VisualElement dashboardLevelsGrid;
    private DashboardService dashboardService;
    private LevelService levelService;
    private NavigationController navigationController;
    private QuestionnaireController questionnaireController;
    private VisualElement rootVisualElement;

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        dashboardService = new DashboardService();
        levelService = new LevelService();
        navigationController = GetComponent<NavigationController>();
        questionnaireController = GetComponent<QuestionnaireController>();

        totalLevelsLabel = root.Q<Label>("total-levels");
        totalQuestionsLabel = root.Q<Label>("total-questions");
        totalPendingLabel = root.Q<Label>("total-evaluations");
        dashboardLevelsGrid = root.Q<VisualElement>("dashboard-levels-grid");

        RefreshDashboardStats();
    }

    public void RefreshDashboardStats()
    {
        if (dashboardService == null)
            return;

        var stats = dashboardService.GetDashboardStats();
        if (totalLevelsLabel != null)
            totalLevelsLabel.text = stats.levels.ToString();
        if (totalQuestionsLabel != null)
            totalQuestionsLabel.text = stats.questions.ToString();
        if (totalPendingLabel != null)
            totalPendingLabel.text = stats.evaluations.ToString();
    }

    public void LoadDashboardLevelsGrid()
    {
        if (dashboardLevelsGrid == null || levelService == null)
            return;

        List<LevelContentSummary> summaries = levelService.GetLevelContentSummaries();
        dashboardLevelsGrid.Clear();

        foreach (LevelContentSummary summary in summaries)
        {
            S_Niveau level = summary.Level;
            VisualElement card = LevelCardFactory.Create(
                level,
                summary.QuestionnaireCount,
                summary.QuestionCount,
                () => OpenLevel(level));
            dashboardLevelsGrid.Add(card);
        }
    }

    private void OpenLevel(S_Niveau level)
    {
        if (questionnaireController != null)
            questionnaireController.LoadQuestionnaires(level);
        else
            navigationController?.ShowQuestionnaires(level.Nom);
    }
}

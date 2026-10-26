using System;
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

        if (totalLevelsLabel == null || totalQuestionsLabel == null || totalPendingLabel == null)
            Debug.LogError("[DASHBOARD UI] One or more statistics labels are missing from DashboardView.uxml.");

        RefreshDashboardMetrics();
    }

    public void RefreshDashboardMetrics()
    {
        SetMetric(totalLevelsLabel, 0);
        SetMetric(totalQuestionsLabel, 0);
        SetMetric(totalPendingLabel, 0);

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return;

        if (dashboardService == null)
            dashboardService = new DashboardService();

        try
        {
            (int levels, int questions, int evaluations) stats = dashboardService.GetDashboardStats();
            SetMetric(totalLevelsLabel, stats.levels);
            SetMetric(totalQuestionsLabel, stats.questions);
            SetMetric(totalPendingLabel, stats.evaluations);
        }
        catch (Exception exception)
        {
            Debug.LogError("[DASHBOARD UI] Statistics refresh failed: " + exception);
            SetMetric(totalLevelsLabel, 0);
            SetMetric(totalQuestionsLabel, 0);
            SetMetric(totalPendingLabel, 0);
        }
    }

    // Compatibility for existing login flow callers.
    public void RefreshDashboardStats()
    {
        RefreshDashboardMetrics();
    }

    private static void SetMetric(Label label, int value)
    {
        if (label != null)
            label.text = Math.Max(0, value).ToString();
    }

    public void LoadDashboardLevelsGrid()
    {
        if (dashboardLevelsGrid == null || levelService == null)
            return;

        List<LevelContentSummary> summaries = levelService.GetLevelContentSummaries();
        dashboardLevelsGrid.Clear();

        foreach (LevelContentSummary summary in summaries)
        {
            if (summary == null || summary.Level == null)
                continue;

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
        if (level == null)
            return;

        if (questionnaireController != null)
            questionnaireController.LoadQuestionnaires(level);
        else
            navigationController?.ShowQuestionnaires(level.Nom);
    }
}
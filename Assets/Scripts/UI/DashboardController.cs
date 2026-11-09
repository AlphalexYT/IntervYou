using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Teacher dashboard: four key figures (to grade, grading progress, average score, students) and the latest
/// submissions waiting for grading. Figures come from DashboardService.GetSummary (read only, signed-in teacher).
/// </summary>
public class DashboardController : MonoBehaviour
{
    private const int RecentCount = 5;

    private Label toGradeValue, toGradeHint, gradedValue, gradedHint, averageValue, averageHint, studentsValue, studentsHint;
    private VisualElement gradedBar;
    private VisualElement recentSection;
    private VisualElement recentList;
    private VisualElement dashboardLevelsGrid;
    private DashboardService dashboardService;
    private LevelService levelService;
    private NavigationController navigationController;
    private QuestionnaireController questionnaireController;
    private EvaluationController evaluationController;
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
        evaluationController = GetComponent<EvaluationController>();

        toGradeValue = root.Q<Label>("kpi-to-grade-value");
        toGradeHint = root.Q<Label>("kpi-to-grade-hint");
        gradedValue = root.Q<Label>("kpi-graded-value");
        gradedHint = root.Q<Label>("kpi-graded-hint");
        gradedBar = root.Q<VisualElement>("kpi-graded-bar");
        averageValue = root.Q<Label>("kpi-average-value");
        averageHint = root.Q<Label>("kpi-average-hint");
        studentsValue = root.Q<Label>("kpi-students-value");
        studentsHint = root.Q<Label>("kpi-students-hint");
        recentSection = root.Q<VisualElement>("dashboard-recent");
        recentList = root.Q<VisualElement>("kpi-recent-list");
        dashboardLevelsGrid = root.Q<VisualElement>("dashboard-levels-grid");

        VisualElement toGradeCard = root.Q<VisualElement>("kpi-to-grade");
        toGradeCard?.RegisterCallback<ClickEvent>(_ => navigationController?.ShowEvaluationsPage());
        Button seeAll = root.Q<Button>("kpi-recent-all");
        if (seeAll != null)
            seeAll.clicked += () => navigationController?.ShowEvaluationsPage();

        RefreshDashboardStats();
    }

    public void RefreshDashboardStats()
    {
        if (dashboardService == null)
            return;

        DashboardSummary s = dashboardService.GetSummary(RecentCount);
        if (s.LoadFailed)
        {
            // Never show zeros that look real: say the figures are unavailable.
            foreach (Label value in new[] { toGradeValue, gradedValue, averageValue, studentsValue })
                SetText(value, "—");
            SetText(toGradeHint, "Could not be loaded");
            SetText(gradedHint, "Could not be loaded");
            SetText(averageHint, "Could not be loaded");
            SetText(studentsHint, "Restart Interv_You if this continues");
            if (gradedBar != null)
                gradedBar.style.width = Length.Percent(0);
            recentList?.Clear();
            if (recentSection != null)
                recentSection.style.display = DisplayStyle.None;
            return;
        }

        SetText(toGradeValue, s.ToGrade.ToString(CultureInfo.InvariantCulture));
        SetText(toGradeHint, s.ToGrade == 0
            ? (s.TotalSubmissions == 0 ? "No submission imported yet" : "All caught up")
            : s.ToGrade == 1 ? "submission waiting" : "submissions waiting");

        SetText(gradedValue, s.Graded + " / " + s.TotalSubmissions);
        float ratio = s.TotalSubmissions > 0 ? (float)s.Graded / s.TotalSubmissions : 0f;
        if (gradedBar != null)
            gradedBar.style.width = Length.Percent(ratio * 100f);
        SetText(gradedHint, s.TotalSubmissions == 0 ? "Nothing to grade yet" : Mathf.RoundToInt(ratio * 100f) + "% of submissions graded");

        SetText(averageValue, s.AverageScore.HasValue
            ? Mathf.RoundToInt((float)s.AverageScore.Value) + " / 100"
            : "—");
        SetText(averageHint, s.Graded == 0
            ? "No graded submission yet"
            : "on " + s.Graded + (s.Graded == 1 ? " graded submission" : " graded submissions"));

        SetText(studentsValue, s.Students.ToString(CultureInfo.InvariantCulture));
        SetText(studentsHint, s.Groups == 0 ? "No group yet" : "in " + s.Groups + (s.Groups == 1 ? " group" : " groups"));

        RenderRecent(s.RecentToGrade);
    }

    private void RenderRecent(List<DashboardPendingSubmission> items)
    {
        if (recentList == null)
            return;
        recentList.Clear();
        if (recentSection != null)
            recentSection.style.display = items.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;

        foreach (DashboardPendingSubmission item in items)
        {
            DashboardPendingSubmission current = item;
            Button row = new Button(() => OpenSubmission(current)) { name = "kpi-recent-" + item.EvaluationId };
            row.AddToClassList("kpi-recent-row");

            Label name = new Label(string.IsNullOrWhiteSpace(item.StudentName) ? "Unnamed student" : item.StudentName);
            name.AddToClassList("kpi-recent-name");
            row.Add(name);

            Label context = new Label(item.LevelName + (string.IsNullOrEmpty(item.QuestionnaireTitle) ? "" : " · " + item.QuestionnaireTitle));
            context.AddToClassList("kpi-recent-context");
            row.Add(context);

            Label date = new Label(ShortDate(item.SubmittedAt));
            date.AddToClassList("kpi-recent-date");
            row.Add(date);

            Label action = new Label("Grade →");
            action.AddToClassList("kpi-recent-action");
            row.Add(action);

            recentList.Add(row);
        }
    }

    private void OpenSubmission(DashboardPendingSubmission item)
    {
        if (evaluationController != null)
            evaluationController.OpenSubmissionFromDashboard(item.LevelId, item.EvaluationId, item.StudentName);
        else
            navigationController?.ShowEvaluationsPage();
    }

    private static string ShortDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;
        return value.Length >= 10 ? value.Substring(0, 10) : value;
    }

    private static void SetText(Label label, string text)
    {
        if (label != null)
            label.text = text ?? string.Empty;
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

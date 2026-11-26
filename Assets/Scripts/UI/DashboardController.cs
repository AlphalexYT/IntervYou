using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Teacher dashboard: four figures (to grade, graded, average, students) and the latest submissions to grade.
public class DashboardController : MonoBehaviour
{
    private Label toGradeValue, toGradeHint, gradedValue, gradedHint, averageValue, averageHint, studentsValue, studentsHint;
    private VisualElement gradedBar, recentSection, recentList;
    private readonly DashboardService service = new DashboardService();

    public void Initialize(VisualElement root)
    {
        toGradeValue = root.Q<Label>("kpi-to-grade-value");
        toGradeHint = root.Q<Label>("kpi-to-grade-hint");
        gradedValue = root.Q<Label>("kpi-graded-value");
        gradedHint = root.Q<Label>("kpi-graded-hint");
        gradedBar = root.Q("kpi-graded-bar");
        averageValue = root.Q<Label>("kpi-average-value");
        averageHint = root.Q<Label>("kpi-average-hint");
        studentsValue = root.Q<Label>("kpi-students-value");
        studentsHint = root.Q<Label>("kpi-students-hint");
        recentSection = root.Q("dashboard-recent");
        recentList = root.Q("kpi-recent-list");

        NavigationController navigation = GetComponent<NavigationController>();
        root.Q("kpi-to-grade").RegisterCallback<ClickEvent>(e => navigation.ShowEvaluationsPage());
        root.Q<Button>("kpi-recent-all").clicked += navigation.ShowEvaluationsPage;
    }

    public void RefreshDashboardStats()
    {
        DashboardSummary s = service.GetSummary(5);

        toGradeValue.text = s.ToGrade.ToString();
        toGradeHint.text = s.TotalSubmissions == 0 ? "No submission imported yet"
            : s.ToGrade == 0 ? "All caught up"
            : "waiting to be graded";

        int percent = s.TotalSubmissions == 0 ? 0 : 100 * s.Graded / s.TotalSubmissions;
        gradedValue.text = s.Graded + " / " + s.TotalSubmissions;
        gradedBar.style.width = Length.Percent(percent);
        gradedHint.text = s.TotalSubmissions == 0 ? "Nothing to grade yet" : percent + "% of submissions graded";

        averageValue.text = s.AverageScore.HasValue ? Mathf.RoundToInt((float)s.AverageScore.Value) + " / 100" : "—";
        averageHint.text = s.Graded == 0 ? "No graded submission yet" : "on " + UI.Count(s.Graded, "graded submission");

        studentsValue.text = s.Students.ToString();
        studentsHint.text = s.Groups == 0 ? "No group yet" : "in " + UI.Count(s.Groups, "group");

        ShowRecent(s.RecentToGrade);
    }

    private void ShowRecent(List<DashboardPendingSubmission> items)
    {
        recentList.Clear();
        UI.Show(recentSection, items.Count > 0);
        foreach (DashboardPendingSubmission item in items)
        {
            Button row = UI.Button("", () => GetComponent<EvaluationController>()
                .OpenSubmissionFromDashboard(item.LevelId, item.EvaluationId, item.StudentName), "kpi-recent-row");
            row.Add(UI.Label(item.StudentName, "kpi-recent-name"));
            row.Add(UI.Label(item.LevelName + (item.QuestionnaireTitle == "" ? "" : " · " + item.QuestionnaireTitle), "kpi-recent-context"));
            row.Add(UI.Label(item.SubmittedAt.Length >= 10 ? item.SubmittedAt.Substring(0, 10) : item.SubmittedAt, "kpi-recent-date"));
            row.Add(UI.Label("Grade →", "kpi-recent-action"));
            recentList.Add(row);
        }
    }
}

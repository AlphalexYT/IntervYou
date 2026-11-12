using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// "Student history" page of the Evaluations section: every interview the teacher received from one student,
/// with scores over time. Built in code inside the empty "student-history-page" container of MainLayout.uxml;
/// data from StudentHistoryService (read only); styles in Responsive.uss (section "Student history").
/// </summary>
public class StudentHistoryPage
{
    private readonly VisualElement page;
    private readonly StudentHistoryService service = new StudentHistoryService();
    private readonly Action backToStudents;
    private readonly Action<StudentHistorySubmission, string> openSubmission;

    public StudentHistoryPage(VisualElement root, Action backToStudents, Action<StudentHistorySubmission, string> openSubmission)
    {
        page = root?.Q<VisualElement>("student-history-page");
        this.backToStudents = backToStudents;
        this.openSubmission = openSubmission;
        if (page == null)
            Debug.LogError("[STUDENT HISTORY] MainLayout.uxml: 'student-history-page' was not found.");
    }

    /// <summary>Fills the page for this student. Returns the student's name, or null when the history cannot be shown.</summary>
    public string Show(int studentId)
    {
        if (page == null)
            return null;
        page.Clear();
        StudentHistory history = service.GetHistory(studentId);

        ScrollView scroll = Add(page, new ScrollView(ScrollViewMode.Vertical) { name = "sh-scroll" }, "sh-scroll");
        scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        Button back = Add(scroll, new Button(() => backToStudents?.Invoke()) { name = "sh-back", text = "← Back to students" }, "sh-back");

        if (history == null)
        {
            Add(scroll, new Label("This student's history could not be loaded."), "sh-empty");
            return null;
        }

        // Student card
        VisualElement card = Add(scroll, new VisualElement { name = "sh-student" }, "sh-card");
        Add(card, new Label(history.Name) { name = "sh-name" }, "sh-name");
        Add(card, new Label(history.Email), "sh-email");
        VisualElement groups = Add(card, new VisualElement(), "sh-groups");
        if (history.Groups.Count == 0)
            Add(groups, new Label("No group"), "sh-chip");
        foreach (string group in history.Groups)
            Add(groups, new Label(group), "sh-chip");

        // Figures
        VisualElement tiles = Add(scroll, new VisualElement { name = "sh-tiles" }, "sh-tiles");
        Tile(tiles, "sh-tile-total", "Interviews received", history.Submissions.Count.ToString(CultureInfo.InvariantCulture), null);
        Tile(tiles, "sh-tile-graded", "Graded", history.GradedCount + " / " + history.Submissions.Count, null);
        Tile(tiles, "sh-tile-average", "Average score", history.AverageScore.HasValue ? Mathf.RoundToInt((float)history.AverageScore.Value) + " / 100" : "—", null);
        double? change = history.LastChange;
        string changeText = change.HasValue ? (change.Value > 0 ? "+" : change.Value < 0 ? "−" : "") + Mathf.Abs(Mathf.RoundToInt((float)change.Value)) : "—";
        string changeClass = !change.HasValue || Math.Abs(change.Value) < 0.5 ? null : change.Value > 0 ? "sh-up" : "sh-down";
        Tile(tiles, "sh-tile-change", "Since the previous interview", changeText, changeClass);

        // Score trend
        List<StudentHistorySubmission> graded = history.Submissions.FindAll(s => s.IsGraded && s.Score.HasValue);
        VisualElement trend = Add(scroll, new VisualElement { name = "sh-trend" }, "sh-card");
        Add(trend, new Label("Scores over time"), "sh-section-title");
        if (graded.Count == 0)
        {
            Add(trend, new Label("No graded interview yet. Scores appear here once you grade this student's interviews."), "sh-empty");
        }
        else
        {
            VisualElement chart = Add(trend, new VisualElement { name = "sh-chart" }, "sh-chart");
            foreach (StudentHistorySubmission s in graded)
            {
                VisualElement column = Add(chart, new VisualElement(), "sh-bar-column");
                Add(column, new Label(Mathf.RoundToInt((float)s.Score.Value).ToString(CultureInfo.InvariantCulture)), "sh-bar-value");
                VisualElement track = Add(column, new VisualElement(), "sh-bar-track");
                VisualElement bar = Add(track, new VisualElement(), "sh-bar");
                bar.style.height = Length.Percent(Mathf.Clamp((float)s.Score.Value, 2f, 100f));
                Add(column, new Label(ShortDate(s.SubmittedAt)), "sh-bar-date");
            }
        }

        // Interviews
        VisualElement list = Add(scroll, new VisualElement { name = "sh-list" }, "sh-card");
        Add(list, new Label("Interviews received"), "sh-section-title");
        if (history.Submissions.Count == 0)
            Add(list, new Label("No interview imported for this student yet."), "sh-empty");
        for (int i = history.Submissions.Count - 1; i >= 0; i--)      // most recent first
        {
            StudentHistorySubmission s = history.Submissions[i];
            VisualElement row = Add(list, new VisualElement { name = "sh-row-" + s.EvaluationId }, "sh-row");
            Add(row, new Label(ShortDate(s.SubmittedAt)), "sh-row-date");
            VisualElement main = Add(row, new VisualElement(), "sh-row-main");
            Add(main, new Label(s.QuestionnaireTitle.Length > 0 ? s.QuestionnaireTitle : "Questionnaire"), "sh-row-title");
            Add(main, new Label(s.LevelName + " · " + (s.Keywords.Count == 0 ? "no keyword detected" : "keywords: " + string.Join(", ", s.Keywords))), "sh-row-text");
            Label status = Add(row, new Label(s.IsGraded && s.Score.HasValue ? Mathf.RoundToInt((float)s.Score.Value) + " / 100" : "To grade"), "sh-status");
            status.AddToClassList(s.IsGraded ? "sh-status--graded" : "sh-status--pending");
            StudentHistorySubmission current = s;
            Add(row, new Button(() => openSubmission?.Invoke(current, history.Name)) { name = "sh-open-" + s.EvaluationId, text = s.IsGraded ? "Open" : "Grade" }, "sh-open");
        }
        Add(scroll, new Label("This page lists the interviews the student sent you. Practice attempts made on the student's own computer are not included."), "sh-note");
        return history.Name;
    }

    private static void Tile(VisualElement parent, string name, string title, string value, string valueClass)
    {
        VisualElement tile = Add(parent, new VisualElement { name = name }, "sh-tile");
        Add(tile, new Label(title), "sh-tile-title");
        Label v = Add(tile, new Label(value) { name = name + "-value" }, "sh-tile-value");
        if (valueClass != null)
            v.AddToClassList(valueClass);
    }

    private static string ShortDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "—";
        return value.Length >= 10 ? value.Substring(0, 10) : value;
    }

    private static T Add<T>(VisualElement parent, T child, string className) where T : VisualElement
    {
        child.AddToClassList(className);
        parent.Add(child);
        return child;
    }
}

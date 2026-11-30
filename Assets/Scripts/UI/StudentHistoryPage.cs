using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// "Student history" page: every interview the teacher received from one student, with the scores over time.
// Built in code inside the empty "student-history-page" container of MainLayout.uxml (styles: Responsive.uss).
public class StudentHistoryPage
{
    private readonly VisualElement page;
    private readonly StudentHistoryService service = new StudentHistoryService();
    private readonly Action back;
    private readonly Action<StudentHistorySubmission, string> openSubmission;

    public StudentHistoryPage(VisualElement root, Action back, Action<StudentHistorySubmission, string> openSubmission)
    {
        page = root.Q("student-history-page");
        this.back = back;
        this.openSubmission = openSubmission;
    }

    public void Show(int studentId)
    {
        page.Clear();
        ScrollView scroll = new ScrollView();
        scroll.AddToClassList("sh-scroll");
        page.Add(scroll);
        scroll.Add(UI.Button("← Back to students", back, "sh-back"));

        StudentHistory history = service.GetHistory(studentId);
        if (history == null)
        {
            scroll.Add(UI.Label("This student's history could not be loaded.", "sh-empty"));
            return;
        }

        // Student
        VisualElement card = UI.Box("sh-card");
        card.Add(UI.Label(history.Name, "sh-name"));
        card.Add(UI.Label(history.Email, "sh-email"));
        VisualElement groups = UI.Box("sh-groups");
        if (history.Groups.Count == 0)
            groups.Add(UI.Label("No group", "sh-chip"));
        history.Groups.ForEach(g => groups.Add(UI.Label(g, "sh-chip")));
        card.Add(groups);
        scroll.Add(card);

        // Figures
        List<StudentHistorySubmission> graded = history.Submissions.FindAll(s => s.IsGraded);
        double average = 0;
        graded.ForEach(s => average += s.Score / graded.Count);
        VisualElement tiles = UI.Box("sh-tiles");
        tiles.Add(Tile("Interviews received", history.Submissions.Count.ToString()));
        tiles.Add(Tile("Graded", graded.Count + " / " + history.Submissions.Count));
        tiles.Add(Tile("Average score", graded.Count == 0 ? "—" : Math.Round(average) + " / 100"));
        tiles.Add(Tile("Since the previous interview", graded.Count < 2 ? "—"
            : (graded[graded.Count - 1].Score - graded[graded.Count - 2].Score).ToString("+0;−0;0")));
        scroll.Add(tiles);

        // Scores over time (one bar per graded interview)
        VisualElement trend = UI.Box("sh-card");
        trend.Add(UI.Label("Scores over time", "sh-section-title"));
        if (graded.Count == 0)
            trend.Add(UI.Label("No graded interview yet.", "sh-empty"));
        VisualElement chart = UI.Box("sh-chart");
        foreach (StudentHistorySubmission s in graded)
        {
            VisualElement column = UI.Box("sh-bar-column");
            column.Add(UI.Label(Math.Round(s.Score).ToString(), "sh-bar-value"));
            VisualElement track = UI.Box("sh-bar-track");
            VisualElement bar = UI.Box("sh-bar");
            bar.style.height = Length.Percent(Mathf.Clamp((float)s.Score, 2f, 100f));
            track.Add(bar);
            column.Add(track);
            column.Add(UI.Label(ShortDate(s.SubmittedAt), "sh-bar-date"));
            chart.Add(column);
        }
        trend.Add(chart);
        scroll.Add(trend);

        // Interviews, most recent first
        VisualElement list = UI.Box("sh-card");
        list.Add(UI.Label("Interviews received", "sh-section-title"));
        for (int i = history.Submissions.Count - 1; i >= 0; i--)
        {
            StudentHistorySubmission s = history.Submissions[i];
            VisualElement row = UI.Box("sh-row");
            row.Add(UI.Label(ShortDate(s.SubmittedAt), "sh-row-date"));
            VisualElement main = UI.Box("sh-row-main");
            main.Add(UI.Label(s.QuestionnaireTitle, "sh-row-title"));
            main.Add(UI.Label(s.LevelName + " · " + (s.Keywords.Count == 0 ? "no keyword detected" : "keywords: " + string.Join(", ", s.Keywords)), "sh-row-text"));
            row.Add(main);
            row.Add(UI.Label(s.IsGraded ? Math.Round(s.Score) + " / 100" : "To grade", "sh-status", s.IsGraded ? "sh-status--graded" : "sh-status--pending"));
            row.Add(UI.Button(s.IsGraded ? "Open" : "Grade", () => openSubmission(s, history.Name), "sh-open"));
            list.Add(row);
        }
        scroll.Add(list);
    }

    private static VisualElement Tile(string title, string value)
    {
        VisualElement tile = UI.Box("sh-tile");
        tile.Add(UI.Label(title, "sh-tile-title"));
        tile.Add(UI.Label(value, "sh-tile-value"));
        return tile;
    }

    private static string ShortDate(string date) => date.Length >= 10 ? date.Substring(0, 10) : date;
}

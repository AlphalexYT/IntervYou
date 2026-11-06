using System.Collections.Generic;

/// <summary>
/// Builds the PDF grading sheet of one submission: student, questionnaire, scores and comments per criterion,
/// section totals, total with the scoring guide, feedback and teacher observations.
/// Only reads the saved grading record; it never changes data.
/// </summary>
public static class EvaluationPdfReport
{
    private const float Margin = 48f;
    private const float Bottom = SimplePdfDocument.PageHeight - 56f;
    private const float Width = SimplePdfDocument.PageWidth - 2 * Margin;
    private const float ColCriterion = 200f;
    private const float ColScore = 58f;
    private const float Pad = 5f;
    private const float Body = 9.5f;
    private const float LineHeight = 12f;

    // Colors (0..1)
    private static readonly float[] Navy = { 0.11f, 0.22f, 0.42f };
    private static readonly float[] Ink = { 0.08f, 0.13f, 0.24f };
    private static readonly float[] Gray = { 0.25f, 0.29f, 0.36f };
    private static readonly float[] Grid = { 0.75f, 0.78f, 0.84f };
    private static readonly float[] HeaderFill = { 0.93f, 0.95f, 0.97f };
    private static readonly float[] TotalFill = { 0.91f, 0.93f, 0.98f };

    public static string SuggestedFileName(GradingSubmission submission)
    {
        string name = (submission.LastName + "_" + submission.FirstName).Trim('_');
        foreach (char invalid in System.IO.Path.GetInvalidFileNameChars())
            name = name.Replace(invalid, '_');
        return (string.IsNullOrWhiteSpace(name) ? "Student" : name.Replace(' ', '_')) + "_Evaluation";
    }

    public static byte[] Build(GradingSubmission submission, EvaluationRubric rubric, SubmissionGradingRecord record)
    {
        SimplePdfDocument pdf = new SimplePdfDocument();
        pdf.NewPage();
        float y = Margin;

        pdf.Text(Margin, y, "Job interview evaluation", 18f, true, Navy[0], Navy[1], Navy[2]);
        y += 26f;
        y = Meta(pdf, y, "Student", submission.FullName);
        y = Meta(pdf, y, "Questionnaire", submission.QuestionnaireTitle);
        y = Meta(pdf, y, "Level", submission.LevelName);
        if (!string.IsNullOrWhiteSpace(submission.GroupName))
            y = Meta(pdf, y, "Group", submission.GroupName);
        if (!string.IsNullOrWhiteSpace(submission.SubmittedAt))
            y = Meta(pdf, y, "Submitted", submission.SubmittedAt);
        y = Meta(pdf, y, "Graded", record.gradedAt + (string.IsNullOrWhiteSpace(submission.GraderName) ? string.Empty : " by " + submission.GraderName));
        y += 8f;

        // Total
        string guide = rubric.GuideText(record.total);
        List<string> guideLines = SimplePdfDocument.Wrap(guide, Width - 2 * 10f, 10f, false);
        float totalHeight = 30f + guideLines.Count * 13f;
        pdf.FillRect(Margin, y, Width, totalHeight, TotalFill[0], TotalFill[1], TotalFill[2]);
        pdf.Text(Margin + 10f, y + 8f, "Total: " + record.total + " / " + rubric.MaxTotal, 14f, true, Navy[0], Navy[1], Navy[2]);
        float gy = y + 26f;
        foreach (string line in guideLines)
        {
            pdf.Text(Margin + 10f, gy, line, 10f, false, Ink[0], Ink[1], Ink[2]);
            gy += 13f;
        }
        y += totalHeight + 16f;

        // Sections
        foreach (EvaluationRubric.Section section in rubric.sections)
        {
            int sectionTotal = 0;
            y = EnsureSpace(pdf, y, 22f + 3 * LineHeight + 2 * Pad);
            y = TableHeader(pdf, y, section.title);
            foreach (EvaluationRubric.Criterion criterion in section.criteria)
            {
                CriterionGradingRecord grade = record.Find(criterion.id);
                int score = grade != null ? grade.score : 0;
                sectionTotal += score;

                List<string> left = new List<string>();
                left.AddRange(SimplePdfDocument.Wrap(criterion.name, ColCriterion - 2 * Pad, Body, true));
                int boldCount = left.Count;
                if (grade != null)
                    left.AddRange(SimplePdfDocument.Wrap(rubric.LevelLabel(score) + " - " + rubric.LevelDescriptor(criterion, score),
                        ColCriterion - 2 * Pad, Body - 0.5f, false));
                List<string> comment = SimplePdfDocument.Wrap(grade != null ? grade.comment : string.Empty,
                    Width - ColCriterion - ColScore - 2 * Pad, Body, false);
                float rowHeight = System.Math.Max(left.Count, System.Math.Max(1, comment.Count)) * LineHeight + 2 * Pad;

                if (y + rowHeight > Bottom)
                {
                    pdf.NewPage();
                    y = TableHeader(pdf, Margin, section.title + " (continued)");
                }
                pdf.StrokeRect(Margin, y, Width, rowHeight, Grid[0], Grid[1], Grid[2]);
                pdf.Line(Margin + ColCriterion, y, Margin + ColCriterion, y + rowHeight, Grid[0], Grid[1], Grid[2]);
                pdf.Line(Margin + ColCriterion + ColScore, y, Margin + ColCriterion + ColScore, y + rowHeight, Grid[0], Grid[1], Grid[2]);
                for (int i = 0; i < left.Count; i++)
                {
                    bool bold = i < boldCount;
                    float[] color = bold ? Ink : Gray;
                    pdf.Text(Margin + Pad, y + Pad + i * LineHeight, left[i], bold ? Body : Body - 0.5f, bold, color[0], color[1], color[2]);
                }
                pdf.Text(Margin + ColCriterion + Pad, y + Pad, grade != null ? score + " / " + rubric.maxScore : "-", Body + 0.5f, true, Ink[0], Ink[1], Ink[2]);
                for (int i = 0; i < comment.Count; i++)
                    pdf.Text(Margin + ColCriterion + ColScore + Pad, y + Pad + i * LineHeight, comment[i], Body, false, Ink[0], Ink[1], Ink[2]);
                y += rowHeight;
            }

            float totalRow = LineHeight + 2 * Pad;
            y = EnsureSpace(pdf, y, totalRow);
            pdf.FillRect(Margin, y, Width, totalRow, HeaderFill[0], HeaderFill[1], HeaderFill[2]);
            pdf.StrokeRect(Margin, y, Width, totalRow, Grid[0], Grid[1], Grid[2]);
            pdf.Text(Margin + Pad, y + Pad, "Section total", Body, true, Ink[0], Ink[1], Ink[2]);
            pdf.Text(Margin + ColCriterion + Pad, y + Pad, sectionTotal + " / " + rubric.SectionMax(section), Body + 0.5f, true, Navy[0], Navy[1], Navy[2]);
            y += totalRow + 14f;
        }

        // Feedback
        y = Paragraph(pdf, y, "What went well", record.wentWell);
        y = Paragraph(pdf, y, "What to improve", record.toImprove);

        // Observations
        List<string> observed = new List<string>();
        foreach (EvaluationRubric.Observation observation in rubric.observations)
            if (record.observations.Contains(observation.id))
                observed.Add("•  " + observation.text);
        y = Paragraph(pdf, y, "Teacher observations", observed.Count > 0 ? string.Join("\n", observed) : "None");

        // Footer on every page
        int pages = pdf.PageCount;
        for (int i = 0; i < pages; i++)
        {
            pdf.SelectPage(i);
            pdf.Text(Margin, SimplePdfDocument.PageHeight - 34f, submission.FullName + " - " + rubric.title, 8f, false, Gray[0], Gray[1], Gray[2]);
            string pageText = "Page " + (i + 1) + " / " + pages;
            pdf.Text(SimplePdfDocument.PageWidth - Margin - SimplePdfDocument.MeasureWidth(pageText, 8f, false),
                SimplePdfDocument.PageHeight - 34f, pageText, 8f, false, Gray[0], Gray[1], Gray[2]);
        }
        return pdf.ToBytes();
    }

    private static float Meta(SimplePdfDocument pdf, float y, string label, string value)
    {
        pdf.Text(Margin, y, label + ":", 10f, true, Ink[0], Ink[1], Ink[2]);
        pdf.Text(Margin + 82f, y, string.IsNullOrWhiteSpace(value) ? "-" : value.Trim(), 10f, false, Ink[0], Ink[1], Ink[2]);
        return y + 14f;
    }

    private static float TableHeader(SimplePdfDocument pdf, float y, string title)
    {
        float height = LineHeight + 2 * Pad + 2f;
        pdf.FillRect(Margin, y, Width, height, HeaderFill[0], HeaderFill[1], HeaderFill[2]);
        pdf.StrokeRect(Margin, y, Width, height, Grid[0], Grid[1], Grid[2]);
        pdf.Text(Margin + Pad, y + Pad + 1f, title, 10.5f, true, Navy[0], Navy[1], Navy[2]);
        pdf.Text(Margin + ColCriterion + Pad, y + Pad + 1f, "Score", 9.5f, true, Ink[0], Ink[1], Ink[2]);
        pdf.Text(Margin + ColCriterion + ColScore + Pad, y + Pad + 1f, "Comment", 9.5f, true, Ink[0], Ink[1], Ink[2]);
        return y + height;
    }

    private static float Paragraph(SimplePdfDocument pdf, float y, string title, string text)
    {
        List<string> lines = SimplePdfDocument.Wrap(string.IsNullOrWhiteSpace(text) ? "-" : text.Trim(), Width, 10f, false);
        y = EnsureSpace(pdf, y, 18f + System.Math.Min(lines.Count, 3) * 13f);
        pdf.Text(Margin, y, title, 11.5f, true, Navy[0], Navy[1], Navy[2]);
        y += 17f;
        foreach (string line in lines)
        {
            y = EnsureSpace(pdf, y, 13f);
            pdf.Text(Margin, y, line, 10f, false, Ink[0], Ink[1], Ink[2]);
            y += 13f;
        }
        return y + 10f;
    }

    private static float EnsureSpace(SimplePdfDocument pdf, float y, float needed)
    {
        if (y + needed <= Bottom)
            return y;
        pdf.NewPage();
        return Margin;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;

/// <summary>Saved per-criterion grading of one submission (stored as JSON in EvaluationEtudiant.gradingDetails).</summary>
[Serializable]
public sealed class CriterionGradingRecord
{
    public string id;
    public int score;
    public string comment;
}

[Serializable]
public sealed class SubmissionGradingRecord
{
    public string rubricId;
    public int rubricVersion;
    public List<CriterionGradingRecord> criteria = new List<CriterionGradingRecord>();
    public string wentWell;
    public string toImprove;
    public List<string> observations = new List<string>();
    public int total;
    public string gradedAt;
    // Grading details saved before this grid (previous rubric format), kept unchanged so no history is lost.
    public string previousDetails;

    public CriterionGradingRecord Find(string criterionId)
    {
        foreach (CriterionGradingRecord grade in criteria)
            if (grade != null && grade.id == criterionId)
                return grade;
        return null;
    }
}

public sealed class GradingSubmission
{
    public int EvaluationId;
    public string FirstName;
    public string LastName;
    public string LevelName;
    public string QuestionnaireTitle;
    public string SubmittedAt;
    public string VideoPath;
    public double PersistedGrade;
    public bool IsGraded;
    public string TeacherComment;
    public SubmissionGradingRecord Record;          // per-criterion grading of the current grid, or null
    public bool HasPreviousGrading;                 // graded with an older format (kept, shown as information)
    public string GraderName;
    public string GroupName;                        // teacher-defined group of the student, or empty
    public readonly List<KeyValuePair<string, int>> Keywords = new List<KeyValuePair<string, int>>();
    public S_DetailsEntrevue Details;              // questions panel (null for submissions in the old format)

    public string FullName => (FirstName + " " + LastName).Trim();
}

public sealed class GradingSaveResult
{
    public bool Success;
    public string Error;
    public int Total;
}

/// <summary>
/// Loads and saves the per-criterion grading of a submission. The business rules (every criterion scored within
/// the grid's range, total computed here, ownership by the signed-in teacher, previous grading kept) are enforced
/// in this service, not only in the screen. No schema change: it uses the existing EvaluationEtudiant columns.
/// </summary>
public class EvaluationGradingService
{
    public const int MaxCriterionCommentLength = 2000;
    public const int MaxFeedbackLength = 4000;

    private readonly string connectionString;

    public EvaluationGradingService()
    {
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
    }

    public GradingSubmission Load(int evaluationId, EvaluationRubric rubric)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || evaluationId <= 0)
            return null;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            GradingSubmission submission = null;
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"
                    SELECT e.prenomEtudiant, e.nomEtudiant, n.nom, q.titre, e.dateSoumission, e.cheminVideo,
                           e.noteAjustee, e.estCorrige, e.commentaireEnseignant, e.gradingDetails,
                           t.prenom, t.nom
                    FROM EvaluationEtudiant e
                    LEFT JOIN Niveau n ON n.idNiveau = e.idNiveau
                    LEFT JOIN Questionnaire q ON q.idQuestionnaire = e.idQuestionnaire
                    LEFT JOIN Enseignant t ON t.idEnseignant = e.idEnseignant
                    WHERE e.idEvaluation = @id AND e.idEnseignant = @teacher;";
                command.Parameters.AddWithValue("@id", evaluationId);
                command.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    if (!reader.Read())
                        return null;
                    submission = new GradingSubmission
                    {
                        EvaluationId = evaluationId,
                        FirstName = Text(reader, 0),
                        LastName = Text(reader, 1),
                        LevelName = Text(reader, 2),
                        QuestionnaireTitle = Text(reader, 3),
                        SubmittedAt = Text(reader, 4),
                        VideoPath = Text(reader, 5),
                        PersistedGrade = reader.IsDBNull(6) ? 0 : Convert.ToDouble(reader.GetValue(6), CultureInfo.InvariantCulture),
                        IsGraded = !reader.IsDBNull(7) && Convert.ToInt32(reader.GetValue(7)) == 1,
                        TeacherComment = Text(reader, 8),
                        GraderName = (Text(reader, 10) + " " + Text(reader, 11)).Trim()
                    };
                    string details = Text(reader, 9);
                    submission.Record = ParseRecord(details, rubric);
                    submission.HasPreviousGrading = submission.Record == null && (submission.IsGraded || !string.IsNullOrWhiteSpace(details));
                }
            }

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "SELECT motCleDetecte, pointsGagnes FROM TriggersDeclenchesEtudiant WHERE idEvaluation = @id ORDER BY idTrack;";
                command.Parameters.AddWithValue("@id", evaluationId);
                using (SqliteDataReader reader = command.ExecuteReader())
                    while (reader.Read())
                        submission.Keywords.Add(new KeyValuePair<string, int>(Text(reader, 0), reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1))));
            }
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('EvaluationEtudiant') WHERE name = 'detailsEntrevue';";
                if (Convert.ToInt64(command.ExecuteScalar()) > 0)
                {
                    command.CommandText = "SELECT detailsEntrevue FROM EvaluationEtudiant WHERE idEvaluation = @id AND idEnseignant = @teacher;";
                    command.Parameters.AddWithValue("@id", evaluationId);
                    command.Parameters.AddWithValue("@teacher", teacherId);
                    object value = command.ExecuteScalar();
                    submission.Details = S_DetailsEntrevue.DepuisJson(value == null || value == DBNull.Value ? null : Convert.ToString(value));
                }
            }
            submission.GroupName = new StudentGroupService().GetGroupNameForSubmission(evaluationId);
            return submission;
        }
    }

    /// <summary>Returns the per-criterion record when the JSON belongs to this grid, otherwise null.</summary>
    public static SubmissionGradingRecord ParseRecord(string json, EvaluationRubric rubric)
    {
        if (string.IsNullOrWhiteSpace(json) || rubric == null)
            return null;
        try
        {
            SubmissionGradingRecord record = JsonUtility.FromJson<SubmissionGradingRecord>(json);
            if (record == null || record.rubricId != rubric.rubricId || record.criteria == null || record.criteria.Count == 0)
                return null;
            if (record.observations == null)
                record.observations = new List<string>();
            return record;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Validates the grading against the grid, computes the total and saves it (never partially).</summary>
    public GradingSaveResult Save(int evaluationId, EvaluationRubric rubric, IDictionary<string, int> scores,
        IDictionary<string, string> comments, string wentWell, string toImprove, ICollection<string> observations)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || evaluationId <= 0 || rubric == null)
            return Fail("This evaluation is not available.");

        SubmissionGradingRecord record = new SubmissionGradingRecord
        {
            rubricId = rubric.rubricId,
            rubricVersion = rubric.version,
            wentWell = Clean(wentWell),
            toImprove = Clean(toImprove),
            gradedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        };
        if (record.wentWell.Length > MaxFeedbackLength || record.toImprove.Length > MaxFeedbackLength)
            return Fail("The feedback is too long (" + MaxFeedbackLength + " characters maximum per box).");

        int missing = 0;
        int total = 0;
        foreach (EvaluationRubric.Section section in rubric.sections)
        {
            foreach (EvaluationRubric.Criterion criterion in section.criteria)
            {
                if (scores == null || !scores.TryGetValue(criterion.id, out int score))
                {
                    missing++;
                    continue;
                }
                if (score < rubric.minScore || score > rubric.maxScore)
                    return Fail("The score of '" + criterion.name + "' must be between " + rubric.minScore + " and " + rubric.maxScore + ".");
                string comment = comments != null && comments.TryGetValue(criterion.id, out string value) ? Clean(value) : string.Empty;
                if (comment.Length > MaxCriterionCommentLength)
                    return Fail("The comment on '" + criterion.name + "' is too long (" + MaxCriterionCommentLength + " characters maximum).");
                record.criteria.Add(new CriterionGradingRecord { id = criterion.id, score = score, comment = comment });
                total += score;
            }
        }
        if (missing > 0)
            return Fail("Score all " + rubric.CriterionCount + " criteria before saving (" + missing + " left).");

        if (observations != null)
            foreach (EvaluationRubric.Observation observation in rubric.observations)
                if (observations.Contains(observation.id))
                    record.observations.Add(observation.id);
        record.total = total;

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction transaction = connection.BeginTransaction())
                {
                    string existing;
                    using (SqliteCommand read = connection.CreateCommand())
                    {
                        read.Transaction = transaction;
                        read.CommandText = "SELECT gradingDetails FROM EvaluationEtudiant WHERE idEvaluation = @id AND idEnseignant = @teacher;";
                        read.Parameters.AddWithValue("@id", evaluationId);
                        read.Parameters.AddWithValue("@teacher", teacherId);
                        object value = read.ExecuteScalar();
                        if (value == null)
                        {
                            transaction.Rollback();
                            return Fail("This evaluation is not available.");
                        }
                        existing = value is DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
                    }

                    // Keep any previous grading format untouched inside the new record.
                    SubmissionGradingRecord previous = ParseRecord(existing, rubric);
                    record.previousDetails = previous != null ? previous.previousDetails : existing;

                    using (SqliteCommand update = connection.CreateCommand())
                    {
                        update.Transaction = transaction;
                        update.CommandText = @"UPDATE EvaluationEtudiant
                            SET noteAjustee = @total, commentaireEnseignant = @comment, gradingDetails = @details, estCorrige = 1
                            WHERE idEvaluation = @id AND idEnseignant = @teacher;";
                        update.Parameters.AddWithValue("@total", (double)total);
                        update.Parameters.AddWithValue("@comment", ComposeComment(record));
                        update.Parameters.AddWithValue("@details", JsonUtility.ToJson(record));
                        update.Parameters.AddWithValue("@id", evaluationId);
                        update.Parameters.AddWithValue("@teacher", teacherId);
                        if (update.ExecuteNonQuery() != 1)
                        {
                            transaction.Rollback();
                            return Fail("This evaluation is not available.");
                        }
                    }
                    transaction.Commit();
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[GRADING] Could not save evaluation #" + evaluationId + ": " + exception.Message);
            return Fail("The evaluation could not be saved. Your previous data was not modified.");
        }

        return new GradingSaveResult { Success = true, Total = total };
    }

    // Plain-text teacher comment kept in the existing column (readable without the JSON details).
    public static string ComposeComment(SubmissionGradingRecord record)
    {
        List<string> parts = new List<string>();
        if (!string.IsNullOrEmpty(record.wentWell))
            parts.Add("What went well: " + record.wentWell);
        if (!string.IsNullOrEmpty(record.toImprove))
            parts.Add("What to improve: " + record.toImprove);
        return string.Join("\n\n", parts);
    }

    private static string Clean(string value) => (value ?? string.Empty).Trim();

    private static string Text(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static GradingSaveResult Fail(string error) => new GradingSaveResult { Success = false, Error = error };
}

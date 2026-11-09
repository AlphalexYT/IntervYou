using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;

public sealed class StudentHistorySubmission
{
    public int EvaluationId;
    public int LevelId;
    public string LevelName;
    public string QuestionnaireTitle;
    public string SubmittedAt;
    public bool IsGraded;
    public double? Score;                               // out of 100, only when graded
    public List<string> Keywords = new List<string>();  // "team (+2)"
    public int KeywordPoints;
}

public sealed class StudentHistory
{
    public int StudentId;
    public string Name;
    public string Email;
    public List<string> Groups = new List<string>();     // "Beginner ESL · Group 101 – Monday"
    public List<StudentHistorySubmission> Submissions = new List<StudentHistorySubmission>();  // oldest first

    public int GradedCount => Submissions.FindAll(s => s.IsGraded).Count;

    public double? AverageScore
    {
        get
        {
            double total = 0; int count = 0;
            foreach (StudentHistorySubmission s in Submissions)
                if (s.IsGraded && s.Score.HasValue) { total += s.Score.Value; count++; }
            return count == 0 ? (double?)null : total / count;
        }
    }

    /// <summary>Difference between the last two graded scores (null with fewer than two graded interviews).</summary>
    public double? LastChange
    {
        get
        {
            List<double> scores = new List<double>();
            foreach (StudentHistorySubmission s in Submissions)
                if (s.IsGraded && s.Score.HasValue) scores.Add(s.Score.Value);
            return scores.Count < 2 ? (double?)null : scores[scores.Count - 1] - scores[scores.Count - 2];
        }
    }
}

/// <summary>
/// Everything the teacher received from one student: every imported interview, at every level, with its status,
/// score and detected keywords. Read only, limited to the signed-in teacher's own students and submissions.
/// A submission belongs to the student through its student link or, for older imports, through the same e-mail.
/// </summary>
public class StudentHistoryService
{
    private readonly string connectionString;

    public StudentHistoryService()
    {
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
    }

    /// <summary>Returns null when the student does not exist or belongs to another teacher.</summary>
    public StudentHistory GetHistory(int studentId)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || studentId <= 0)
            return null;

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                StudentHistory history = null;
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT prenom, nom, courriel FROM Etudiant WHERE idEtudiant=@student AND idEnseignant=@teacher;";
                    cmd.Parameters.AddWithValue("@student", studentId);
                    cmd.Parameters.AddWithValue("@teacher", teacherId);
                    using (SqliteDataReader r = cmd.ExecuteReader())
                        if (r.Read())
                            history = new StudentHistory
                            {
                                StudentId = studentId,
                                Name = (Text(r, 0) + " " + Text(r, 1)).Trim(),
                                Email = Text(r, 2)
                            };
                }
                if (history == null)
                    return null;

                if (TableExists(connection, "MembreGroupe") && TableExists(connection, "Groupe"))
                    using (SqliteCommand cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"SELECT n.nom, g.nom FROM MembreGroupe m
                                            JOIN Groupe g ON g.idGroupe = m.idGroupe AND g.idEnseignant = @teacher
                                            JOIN Niveau n ON n.idNiveau = g.idNiveau
                                            WHERE m.idEtudiant = @student ORDER BY n.ordre;";
                        cmd.Parameters.AddWithValue("@student", studentId);
                        cmd.Parameters.AddWithValue("@teacher", teacherId);
                        using (SqliteDataReader r = cmd.ExecuteReader())
                            while (r.Read())
                                history.Groups.Add(Text(r, 0) + " · " + Text(r, 1));
                    }

                Dictionary<int, StudentHistorySubmission> byId = new Dictionary<int, StudentHistorySubmission>();
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = @"SELECT e.idEvaluation, e.idNiveau, n.nom, COALESCE(q.titre, ''), COALESCE(e.dateSoumission, ''),
                                               COALESCE(e.estCorrige, 0), e.noteAjustee
                                        FROM EvaluationEtudiant e
                                        JOIN Niveau n ON n.idNiveau = e.idNiveau AND n.idEnseignant = @teacher
                                        LEFT JOIN Questionnaire q ON q.idQuestionnaire = e.idQuestionnaire
                                        WHERE e.idEnseignant = @teacher
                                          AND (e.idEtudiant = @student
                                               OR (e.idEtudiant IS NULL AND @email <> '' AND lower(e.courrielEtudiant) = lower(@email)))
                                        ORDER BY e.dateSoumission, e.idEvaluation;";
                    cmd.Parameters.AddWithValue("@teacher", teacherId);
                    cmd.Parameters.AddWithValue("@student", studentId);
                    cmd.Parameters.AddWithValue("@email", history.Email ?? string.Empty);
                    using (SqliteDataReader r = cmd.ExecuteReader())
                        while (r.Read())
                        {
                            bool graded = Convert.ToInt32(r.GetValue(5), CultureInfo.InvariantCulture) == 1;
                            StudentHistorySubmission s = new StudentHistorySubmission
                            {
                                EvaluationId = r.GetInt32(0),
                                LevelId = r.GetInt32(1),
                                LevelName = Text(r, 2),
                                QuestionnaireTitle = Text(r, 3),
                                SubmittedAt = Text(r, 4),
                                IsGraded = graded,
                                Score = graded && !r.IsDBNull(6) ? Convert.ToDouble(r.GetValue(6), CultureInfo.InvariantCulture) : (double?)null
                            };
                            history.Submissions.Add(s);
                            byId[s.EvaluationId] = s;
                        }
                }

                if (byId.Count > 0)
                    using (SqliteCommand cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"SELECT t.idEvaluation, t.motCleDetecte, t.pointsGagnes
                                            FROM TriggersDeclenchesEtudiant t
                                            JOIN EvaluationEtudiant e ON e.idEvaluation = t.idEvaluation AND e.idEnseignant = @teacher
                                            WHERE t.idEvaluation IN (" + string.Join(",", byId.Keys) + @")
                                            ORDER BY t.idTrack;";
                        cmd.Parameters.AddWithValue("@teacher", teacherId);
                        using (SqliteDataReader r = cmd.ExecuteReader())
                            while (r.Read())
                                if (byId.TryGetValue(r.GetInt32(0), out StudentHistorySubmission s))
                                {
                                    int points = r.IsDBNull(2) ? 0 : r.GetInt32(2);
                                    s.Keywords.Add(Text(r, 1) + " (+" + points + ")");
                                    s.KeywordPoints += points;
                                }
                    }
                return history;
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT HISTORY] Could not load the history of student " + studentId + ": " + exception.Message);
            return null;
        }
    }

    private static string Text(SqliteDataReader r, int i) => r.IsDBNull(i) ? string.Empty : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);

    private static bool TableExists(SqliteConnection connection, string table)
    {
        using (SqliteCommand cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@t;";
            cmd.Parameters.AddWithValue("@t", table);
            return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
        }
    }
}

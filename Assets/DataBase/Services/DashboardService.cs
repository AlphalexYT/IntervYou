using Microsoft.Data.Sqlite;
using System;
using System.IO;
using UnityEngine;

public class DashboardService
{
    private readonly string connectionString;
    public DashboardService() { connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db"); }

    public (int levels, int questions, int evaluations) GetDashboardStats()
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0) return (0, 0, 0);
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                int levels, questions, evaluations;
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM Niveau WHERE idEnseignant=@teacher;"; cmd.Parameters.AddWithValue("@teacher", teacherId); levels = Convert.ToInt32(cmd.ExecuteScalar());
                }
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM Question q JOIN Questionnaire qn ON qn.idQuestionnaire=q.idQuestionnaire JOIN Niveau n ON n.idNiveau=qn.idNiveau WHERE n.idEnseignant=@teacher;";
                    cmd.Parameters.AddWithValue("@teacher", teacherId); questions = Convert.ToInt32(cmd.ExecuteScalar());
                }
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM EvaluationEtudiant WHERE idEnseignant=@teacher AND estCorrige=0;";
                    cmd.Parameters.AddWithValue("@teacher", teacherId); evaluations = Convert.ToInt32(cmd.ExecuteScalar());
                }
                return (levels, questions, evaluations);
            }
        }
        catch (Exception ex) { Debug.LogError("[DashboardService] Could not load teacher statistics: " + ex.Message); return (0, 0, 0); }
    }

    /// <summary>
    /// Figures shown on the dashboard, all limited to the signed-in teacher's own data (read only).
    /// </summary>
    public DashboardSummary GetSummary(int recentLimit = 5)
    {
        DashboardSummary summary = new DashboardSummary();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0) return summary;
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = @"SELECT COUNT(*), COALESCE(SUM(CASE WHEN estCorrige=1 THEN 1 ELSE 0 END),0),
                                               AVG(CASE WHEN estCorrige=1 THEN noteAjustee END)
                                        FROM EvaluationEtudiant WHERE idEnseignant=@teacher;";
                    cmd.Parameters.AddWithValue("@teacher", teacherId);
                    using (SqliteDataReader r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            summary.TotalSubmissions = r.GetInt32(0);
                            summary.Graded = r.GetInt32(1);
                            summary.AverageScore = r.IsDBNull(2) ? (double?)null : r.GetDouble(2);
                        }
                    }
                }
                summary.ToGrade = summary.TotalSubmissions - summary.Graded;
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM Etudiant WHERE idEnseignant=@teacher;";
                    cmd.Parameters.AddWithValue("@teacher", teacherId);
                    summary.Students = Convert.ToInt32(cmd.ExecuteScalar());
                }
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Groupe';";
                    bool hasGroups = Convert.ToInt32(cmd.ExecuteScalar()) == 1;
                    if (hasGroups)
                    {
                        cmd.CommandText = "SELECT COUNT(*) FROM Groupe WHERE idEnseignant=@teacher;";
                        cmd.Parameters.AddWithValue("@teacher", teacherId);
                        summary.Groups = Convert.ToInt32(cmd.ExecuteScalar());
                    }
                }
                using (SqliteCommand cmd = connection.CreateCommand())
                {
                    cmd.CommandText = @"SELECT e.idEvaluation, trim(e.prenomEtudiant || ' ' || e.nomEtudiant), e.idNiveau, n.nom,
                                               COALESCE(q.titre, ''), COALESCE(e.dateSoumission, '')
                                        FROM EvaluationEtudiant e
                                        JOIN Niveau n ON n.idNiveau = e.idNiveau AND n.idEnseignant = @teacher
                                        LEFT JOIN Questionnaire q ON q.idQuestionnaire = e.idQuestionnaire
                                        WHERE e.idEnseignant = @teacher AND e.estCorrige = 0
                                        ORDER BY e.dateSoumission DESC, e.idEvaluation DESC
                                        LIMIT @limit;";
                    cmd.Parameters.AddWithValue("@teacher", teacherId);
                    cmd.Parameters.AddWithValue("@limit", Math.Max(0, recentLimit));
                    using (SqliteDataReader r = cmd.ExecuteReader())
                        while (r.Read())
                            summary.RecentToGrade.Add(new DashboardPendingSubmission
                            {
                                EvaluationId = r.GetInt32(0),
                                StudentName = r.GetString(1),
                                LevelId = r.GetInt32(2),
                                LevelName = r.GetString(3),
                                QuestionnaireTitle = r.GetString(4),
                                SubmittedAt = r.GetString(5)
                            });
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("[DashboardService] Could not load the dashboard summary: " + ex.Message);
            summary = new DashboardSummary { LoadFailed = true };
        }
        return summary;
    }
}

public sealed class DashboardSummary
{
    public bool LoadFailed;        // true when the figures could not be read: the screen must not show zeros
    public int TotalSubmissions;
    public int Graded;
    public int ToGrade;
    public double? AverageScore;   // null while nothing is graded
    public int Students;
    public int Groups;
    public System.Collections.Generic.List<DashboardPendingSubmission> RecentToGrade = new System.Collections.Generic.List<DashboardPendingSubmission>();
}

public sealed class DashboardPendingSubmission
{
    public int EvaluationId;
    public string StudentName;
    public int LevelId;
    public string LevelName;
    public string QuestionnaireTitle;
    public string SubmittedAt;
}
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
}
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using UnityEngine;

public class DashboardService
{
    private readonly string connectionString;

    public DashboardService()
    {
        connectionString = "Data Source=" +
            Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
    }

    public (int levels, int questions, int evaluations) GetDashboardStats()
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return (0, 0, 0);

        const string levelsSql = @"
            SELECT COUNT(*)
            FROM Niveau
            WHERE idEnseignant = @teacher;";

        // Questionnaire ownership is inherited from its teacher-owned Niveau row.
        const string questionsSql = @"
            SELECT COUNT(*)
            FROM Question question
            JOIN Questionnaire questionnaire
                ON questionnaire.idQuestionnaire = question.idQuestionnaire
            JOIN Niveau level
                ON level.idNiveau = questionnaire.idNiveau
            WHERE level.idEnseignant = @teacher;";

        const string pendingEvaluationsSql = @"
            SELECT COUNT(*)
            FROM EvaluationEtudiant
            WHERE idEnseignant = @teacher
              AND COALESCE(estCorrige, 0) = 0;";

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();

                int levels = ExecuteCount(connection, levelsSql, teacherId);
                int questions = ExecuteCount(connection, questionsSql, teacherId);
                int evaluations = ExecuteCount(connection, pendingEvaluationsSql, teacherId);

                return (levels, questions, evaluations);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[DashboardService] Could not load teacher statistics: " + exception);
            return (0, 0, 0);
        }
    }

    private static int ExecuteCount(SqliteConnection connection, string sql, int teacherId)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.Parameters.AddWithValue("@teacher", teacherId);

            object result = command.ExecuteScalar();
            if (result == null || result == DBNull.Value)
                return 0;

            return Math.Max(0, Convert.ToInt32(result));
        }
    }
}
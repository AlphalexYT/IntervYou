using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed class LevelContentSummary
{
    public S_Niveau Level;
    public int QuestionnaireCount;
    public int QuestionCount;
}

public class LevelService
{
    private readonly string connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    public List<S_Niveau> GetLevels()
    {
        List<S_Niveau> levels = new List<S_Niveau>();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return levels;

        const string sql = @"
            SELECT idNiveau, nom, description, ordre
            FROM Niveau
            WHERE idEnseignant = @teacher
            ORDER BY ordre, nom;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        levels.Add(new S_Niveau
                        {
                            IdNiveau = reader.GetInt32(0),
                            Nom = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            Description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                            Ordre = reader.GetInt32(3)
                        });
                    }
                }
            }
        }

        return levels;
    }

    public List<LevelContentSummary> GetLevelContentSummaries()
    {
        List<LevelContentSummary> summaries = new List<LevelContentSummary>();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return summaries;

        const string sql = @"
            SELECT n.idNiveau, n.nom, n.description, n.ordre,
                   COUNT(DISTINCT quiz.idQuestionnaire) AS questionnaireCount,
                   COUNT(DISTINCT question.idQuestion) AS questionCount
            FROM Niveau n
            LEFT JOIN Questionnaire quiz ON quiz.idNiveau = n.idNiveau
            LEFT JOIN Question question ON question.idQuestionnaire = quiz.idQuestionnaire
            WHERE n.idEnseignant = @teacher
            GROUP BY n.idNiveau, n.nom, n.description, n.ordre
            ORDER BY n.ordre, n.nom;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        summaries.Add(new LevelContentSummary
                        {
                            Level = new S_Niveau
                            {
                                IdNiveau = reader.GetInt32(0),
                                Nom = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                                Description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                                Ordre = reader.GetInt32(3)
                            },
                            QuestionnaireCount = Convert.ToInt32(reader.GetValue(4)),
                            QuestionCount = Convert.ToInt32(reader.GetValue(5))
                        });
                    }
                }
            }
        }

        return summaries;
    }

    public int GetQuestionCountByLevel(int idNiveau)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return 0;

        const string sql = @"
            SELECT COUNT(question.idQuestion)
            FROM Question question
            JOIN Questionnaire quiz ON quiz.idQuestionnaire = question.idQuestionnaire
            JOIN Niveau level ON level.idNiveau = quiz.idNiveau
            WHERE level.idNiveau = @level AND level.idEnseignant = @teacher;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@level", idNiveau);
                command.Parameters.AddWithValue("@teacher", teacherId);
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }
    }
}
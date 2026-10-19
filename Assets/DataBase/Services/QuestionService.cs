using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Microsoft.Data.Sqlite;

public class QuestionService
{
    private string connectionString;

    public QuestionService()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";
    }

    // 1. LECTURE : Récupérer les questions d'un questionnaire donné (Sécurisé)
    public List<S_Questions> GetQuestionsByQuestionnaire(int idQuestionnaire)
    {
        List<S_Questions> questions = new();
        string sql = "SELECT idQuestion, Texte, Ordre, idQuestionnaire FROM Question WHERE idQuestionnaire = @id ORDER BY Ordre ASC;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@id", idQuestionnaire);

                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            questions.Add(new S_Questions
                            {
                                IdQuestion = reader.GetInt32(0),
                                Texte = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                                Ordre = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                                IdQuestionnaire = reader.IsDBNull(3) ? 0 : reader.GetInt32(3)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionService] Erreur lors de la lecture des questions : {ex.Message}");
        }

        return questions;
    }

    // 2. INSERTION : Ajouter une nouvelle question (Pour le bouton + Add Question)
    public bool AddQuestion(string texte, int ordre, int idQuestionnaire)
    {
        if (string.IsNullOrWhiteSpace(texte))
        {
            Debug.LogWarning("[QuestionService] Impossible d'ajouter une question sans texte.");
            return false;
        }

        string sql = @"
            INSERT INTO Question (Texte, Ordre, idQuestionnaire)
            VALUES (@texte, @ordre, @idQuestionnaire);";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@texte", texte.Trim());
                    command.Parameters.AddWithValue("@ordre", ordre);
                    command.Parameters.AddWithValue("@idQuestionnaire", idQuestionnaire);

                    command.ExecuteNonQuery();
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionService] Erreur lors de l'insertion de la question : {ex.Message}");
            return false;
        }
    }

    // 3. MODIFICATION : Mettre à jour une question existante (Pour le bouton Edit)
    public bool UpdateQuestion(S_Questions question)
    {
        if (question == null || string.IsNullOrWhiteSpace(question.Texte))
        {
            Debug.LogWarning("[QuestionService] Données invalides pour la mise à jour de la question.");
            return false;
        }

        string sql = @"
            UPDATE Question
            SET Texte = @texte,
                Ordre = @ordre,
                idQuestionnaire = @idQuestionnaire
            WHERE idQuestion = @idQuestion;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@texte", question.Texte.Trim());
                    command.Parameters.AddWithValue("@ordre", question.Ordre);
                    command.Parameters.AddWithValue("@idQuestionnaire", question.IdQuestionnaire);
                    command.Parameters.AddWithValue("@idQuestion", question.IdQuestion);

                    int rowsAffected = command.ExecuteNonQuery();
                    return rowsAffected > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionService] Erreur lors de la mise à jour de la question : {ex.Message}");
            return false;
        }
    }

    // 4. SUPPRESSION : Retirer une question (Pour le bouton Delete)
    public bool DeleteQuestion(int idQuestion)
    {
        string sql = "DELETE FROM Question WHERE idQuestion = @idQuestion;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@idQuestion", idQuestion);

                    int rowsAffected = command.ExecuteNonQuery();
                    return rowsAffected > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionService] Erreur lors de la suppression de la question : {ex.Message}");
            return false;
        }
    }
}

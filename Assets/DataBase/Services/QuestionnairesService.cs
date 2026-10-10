using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class QuestionnaireService
{
    private string connectionString;

    public QuestionnaireService()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";
    }

    // 1. LECTURE : Récupérer les questionnaires d'un niveau donné (Sécurisé)
    public List<S_Questionnaire> GetQuestionnairesByLevel(int idNiveau)
    {
        List<S_Questionnaire> list = new();
        string sql = "SELECT idQuestionnaire, Titre, Description, idNiveau FROM Questionnaire WHERE idNiveau = @idNiveau;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@idNiveau", idNiveau);

                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            list.Add(new S_Questionnaire
                            {
                                IdQuestionnaire = reader.GetInt32(0),
                                Titre = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                                Description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                                IdNiveau = reader.IsDBNull(3) ? 0 : reader.GetInt32(3)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionnaireService] Erreur lors de la lecture par niveau : {ex.Message}");
        }

        return list;
    }

    // 2. LECTURE STATISTIQUE : Compter les questions d'un questionnaire donné (Sécurisé)
    public int GetQuestionCountByQuestionnaire(int idQuestionnaire)
    {
        int count = 0;
        string sql = "SELECT COUNT(*) FROM Question WHERE idQuestionnaire = @id;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@id", idQuestionnaire);
                    count = Convert.ToInt32(command.ExecuteScalar());
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionnaireService] Erreur lors du comptage des questions : {ex.Message}");
        }

        return count;
    }

    // 3. INSERTION : Ajouter un nouveau questionnaire (Pour le bouton + Add Questionnaire)
    public bool AddQuestionnaire(string titre, string description, int idNiveau)
    {
        if (string.IsNullOrWhiteSpace(titre))
        {
            Debug.LogWarning("[QuestionnaireService] Impossible d'ajouter un questionnaire sans titre.");
            return false;
        }

        string sql = @"
            INSERT INTO Questionnaire (Titre, Description, idNiveau)
            VALUES (@titre, @description, @idNiveau);";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@titre", titre.Trim());
                    command.Parameters.AddWithValue("@description", string.IsNullOrEmpty(description) ? string.Empty : description.Trim());
                    command.Parameters.AddWithValue("@idNiveau", idNiveau);

                    command.ExecuteNonQuery();
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionnaireService] Erreur lors de l'insertion du questionnaire : {ex.Message}");
            return false;
        }
    }

    // 4. MODIFICATION : Mettre à jour un questionnaire existant (Pour le bouton Edit)
    public bool UpdateQuestionnaire(S_Questionnaire questionnaire)
    {
        if (questionnaire == null || string.IsNullOrWhiteSpace(questionnaire.Titre))
        {
            Debug.LogWarning("[QuestionnaireService] Données invalides pour la mise à jour du questionnaire.");
            return false;
        }

        string sql = @"
            UPDATE Questionnaire
            SET Titre = @titre,
                Description = @description,
                idNiveau = @idNiveau
            WHERE idQuestionnaire = @idQuestionnaire;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@titre", questionnaire.Titre.Trim());
                    command.Parameters.AddWithValue("@description", string.IsNullOrEmpty(questionnaire.Description) ? string.Empty : questionnaire.Description.Trim());
                    command.Parameters.AddWithValue("@idNiveau", questionnaire.IdNiveau);
                    command.Parameters.AddWithValue("@idQuestionnaire", questionnaire.IdQuestionnaire);

                    int rowsAffected = command.ExecuteNonQuery();
                    return rowsAffected > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionnaireService] Erreur lors de la mise à jour du questionnaire : {ex.Message}");
            return false;
        }
    }

    // 5. SUPPRESSION : Retirer un questionnaire (Pour le bouton Delete)
    public bool DeleteQuestionnaire(int idQuestionnaire)
    {
        string sql = "DELETE FROM Questionnaire WHERE idQuestionnaire = @idQuestionnaire;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@idQuestionnaire", idQuestionnaire);

                    int rowsAffected = command.ExecuteNonQuery();
                    return rowsAffected > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuestionnaireService] Erreur lors de la suppression du questionnaire : {ex.Message}");
            return false;
        }
    }
}

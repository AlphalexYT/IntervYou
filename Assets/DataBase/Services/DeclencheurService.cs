using Microsoft.Data.Sqlite;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;

public class DeclencheurService
{
    private string connectionString;

    public DeclencheurService()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";
    }

    // 1. LECTURE (Sécurisée avec Try-Catch)
    public List<S_Declencheur> GetDeclencheursByQuestion(int idQuestion)
    {
        List<S_Declencheur> declencheurs = new();
        string sql = "SELECT * FROM Declencheur WHERE idQuestionSource = @idQuestion;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@idQuestion", idQuestion);

                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            declencheurs.Add(new S_Declencheur
                            {
                                IdDeclencheur = reader.GetInt32(0),
                                MotCle = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                                Points = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                                IdQuestionSource = reader.IsDBNull(3) ? 0 : reader.GetInt32(3),
                                IdQuestionDestination = reader.IsDBNull(4) ? (int?)null : reader.GetInt32(4)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DeclencheurService] Erreur lors de la lecture des déclencheurs : {ex.Message}");
        }

        return declencheurs;
    }

    // 2. INSERTION (Validation des données intégrée)
    public bool AddDeclencheur(string motCle, int points, int idQuestionSource, int? idQuestionDestination)
    {
        if (string.IsNullOrWhiteSpace(motCle))
        {
            Debug.LogWarning("[DeclencheurService] Impossible d'ajouter un déclencheur avec un mot-clé vide.");
            return false;
        }

        string sql = @"
            INSERT INTO Declencheur (motCle, points, idQuestionSource, idQuestionDestination)
            VALUES (@motCle, @points, @idQuestionSource, @idQuestionDestination);";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@motCle", motCle.Trim());
                    command.Parameters.AddWithValue("@points", points);
                    command.Parameters.AddWithValue("@idQuestionSource", idQuestionSource);
                    command.Parameters.AddWithValue("@idQuestionDestination", (object)idQuestionDestination ?? DBNull.Value);

                    command.ExecuteNonQuery();
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DeclencheurService] Erreur lors de l'insertion : {ex.Message}");
            return false;
        }
    }

    // 3. MODIFICATION
    public bool UpdateDeclencheur(S_Declencheur declencheur)
    {
        if (declencheur == null || string.IsNullOrWhiteSpace(declencheur.MotCle))
        {
            Debug.LogWarning("[DeclencheurService] Données invalides pour la mise à jour du déclencheur.");
            return false;
        }

        string sql = @"
            UPDATE Declencheur
            SET motCle = @motCle,
                points = @points,
                idQuestionSource = @idQuestionSource,
                idQuestionDestination = @idQuestionDestination
            WHERE idDeclencheur = @idDeclencheur;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@motCle", declencheur.MotCle.Trim());
                    command.Parameters.AddWithValue("@points", declencheur.Points);
                    command.Parameters.AddWithValue("@idQuestionSource", declencheur.IdQuestionSource);
                    command.Parameters.AddWithValue("@idQuestionDestination", (object)declencheur.IdQuestionDestination ?? DBNull.Value);
                    command.Parameters.AddWithValue("@idDeclencheur", declencheur.IdDeclencheur);

                    int rowsAffected = command.ExecuteNonQuery();
                    return rowsAffected > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DeclencheurService] Erreur lors de la modification : {ex.Message}");
            return false;
        }
    }

    // 4. SUPPRESSION
    public bool DeleteDeclencheur(int idDeclencheur)
    {
        string sql = "DELETE FROM Declencheur WHERE idDeclencheur = @idDeclencheur;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@idDeclencheur", idDeclencheur);

                    int rowsAffected = command.ExecuteNonQuery();
                    return rowsAffected > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DeclencheurService] Erreur lors de la suppression : {ex.Message}");
            return false;
        }
    }
}

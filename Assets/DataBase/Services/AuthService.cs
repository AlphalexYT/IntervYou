using Microsoft.Data.Sqlite;
using UnityEngine;
using System;
using System.IO;

// Structure de données simple pour transporter le profil


public class AuthService
{
    private string connectionString;

    public AuthService()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";
    }

    // 1. AUTHENTIFICATION (Votre code existant conservé)
    public bool Authenticate(string courriel, string motDePasse)
    {
        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            Debug.Log($"Courriel reÃ§u : {courriel}");
            Debug.Log($"Mot de passe reÃ§u : {motDePasse}");

            string sql = @"
                SELECT COUNT(*)
                FROM Enseignant
                WHERE courriel = @courriel
                AND motDePasseHash = @motDePasse;
            ";

            using (var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@courriel", courriel);
                command.Parameters.AddWithValue("@motDePasse", motDePasse);

                long count = (long)command.ExecuteScalar();
                return count > 0;
            }
        }
    }
    public S_Enseignant GetTeacherProfile(string courriel)
    {
        S_Enseignant prof = null;

        // Requête calée sur vos vraies colonnes SQLite : Prenom, Nom, Courriel
        string sql = "SELECT Prenom, Nom, Courriel FROM Enseignant WHERE Courriel = @courriel;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@courriel", courriel);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            prof = new S_Enseignant
                            {
                                Prenom = reader.IsDBNull(0) ? "Teacher" : reader.GetString(0),
                                Nom = reader.IsDBNull(1) ? "" : reader.GetString(1),
                                Courriel = reader.IsDBNull(2) ? courriel : reader.GetString(2)
                            };
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[AuthService] Erreur lors de la récupération du profil : {ex.Message}");
        }

        return prof;
    }

    // 3. AFFICHAGE DES ENSEIGNANTS (Votre code existant de test)
    public void AfficherEnseignants()
    {
        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            string sql = @"
                SELECT courriel, motDePasseHash
                FROM Enseignant;
            ";

            using (var command = connection.CreateCommand())
            {
                command.CommandText = sql;

                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        Debug.Log($"Courriel BD : {reader.GetString(0)} | Mot de passe BD : {reader.GetString(1)}");
                    }
                }
            }
        }
    }
}

using Microsoft.Data.Sqlite;
using UnityEngine;
using System;
using System.IO;

public class AuthService
{
    private readonly string connectionString;
    public AuthService() { connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db"); }

    public bool Authenticate(string courriel, string motDePasse)
    {
        if (string.IsNullOrWhiteSpace(courriel) || string.IsNullOrEmpty(motDePasse)) return false;
        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            int id; string stored;
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "SELECT idEnseignant, motDePasseHash FROM Enseignant WHERE lower(courriel)=lower(@email) AND idEnseignant > 0;";
                command.Parameters.AddWithValue("@email", courriel.Trim());
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    if (!reader.Read() || reader.IsDBNull(1)) return false;
                    id = reader.GetInt32(0); stored = reader.GetString(1);
                }
            }
            bool needsUpgrade;
            if (!PasswordSecurity.TryVerify(motDePasse, stored, out needsUpgrade)) return false;
            if (needsUpgrade)
            {
                using (SqliteCommand update = connection.CreateCommand())
                {
                    update.CommandText = "UPDATE Enseignant SET motDePasseHash=@hash WHERE idEnseignant=@id AND motDePasseHash=@old;";
                    update.Parameters.AddWithValue("@hash", PasswordSecurity.Hash(motDePasse)); update.Parameters.AddWithValue("@id", id); update.Parameters.AddWithValue("@old", stored); update.ExecuteNonQuery();
                }
            }
            return true;
        }
    }

    public S_Enseignant GetTeacherProfile(string courriel)
    {
        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "SELECT idEnseignant, prenom, nom, courriel, motDePasseHash, dateCreation FROM Enseignant WHERE lower(courriel)=lower(@email) AND idEnseignant > 0;";
                command.Parameters.AddWithValue("@email", courriel.Trim());
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    return new S_Enseignant
                    {
                        IdEnseignant = reader.GetInt32(0), Prenom = reader.IsDBNull(1) ? "Teacher" : reader.GetString(1),
                        Nom = reader.IsDBNull(2) ? string.Empty : reader.GetString(2), Courriel = reader.IsDBNull(3) ? courriel : reader.GetString(3),
                        MotDePasseHash = reader.IsDBNull(4) ? string.Empty : reader.GetString(4), DateCreation = reader.IsDBNull(5) ? string.Empty : reader.GetString(5)
                    };
                }
            }
        }
    }
}
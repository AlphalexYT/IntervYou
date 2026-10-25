using System;
using Microsoft.Data.Sqlite;
using UnityEngine;

public class EtudiantAuthService
{
    private readonly string connectionString;
    public EtudiantAuthService() { connectionString = "Data Source=" + System.IO.Path.Combine(Application.persistentDataPath, "InterviewSimulator.db"); }
    public string Inscrire(string prenom, string nom, string courriel, string motDePasse)
    {
        if (string.IsNullOrWhiteSpace(prenom) || string.IsNullOrWhiteSpace(nom) || string.IsNullOrWhiteSpace(courriel) || string.IsNullOrEmpty(motDePasse)) return "Please fill in all fields.";
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys(); using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = "INSERT INTO Etudiant(prenom, nom, courriel, motDePasseHash, idEnseignant, idNiveau_Actuel) VALUES(@first, @last, @email, @hash, NULL, NULL);";
                    command.Parameters.AddWithValue("@first", prenom.Trim()); command.Parameters.AddWithValue("@last", nom.Trim());
                    command.Parameters.AddWithValue("@email", courriel.Trim()); command.Parameters.AddWithValue("@hash", PasswordSecurity.Hash(motDePasse)); command.ExecuteNonQuery();
                    using (SqliteCommand id = connection.CreateCommand()) { id.CommandText = "SELECT last_insert_rowid();"; TeacherSession.Close(); SessionEtudiant.Ouvrir(Convert.ToInt32(id.ExecuteScalar()), prenom.Trim(), nom.Trim()); }
                }
            }
            return string.Empty;
        }
        catch (SqliteException) { return "This email address is already in use."; }
        catch (Exception ex) { Debug.LogError("[StudentAuth] Registration failed: " + ex.Message); return "Student account creation failed."; }
    }
    public bool Connecter(string courriel, string motDePasse)
    {
        if (string.IsNullOrWhiteSpace(courriel) || string.IsNullOrEmpty(motDePasse)) return false;
        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys(); int id; string first, last, stored;
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "SELECT idEtudiant, prenom, nom, motDePasseHash FROM Etudiant WHERE lower(courriel)=lower(@email);";
                command.Parameters.AddWithValue("@email", courriel.Trim()); using (SqliteDataReader reader = command.ExecuteReader())
                { if (!reader.Read() || reader.IsDBNull(3)) return false; id = reader.GetInt32(0); first = reader.GetString(1); last = reader.GetString(2); stored = reader.GetString(3); }
            }
            bool upgrade; if (!PasswordSecurity.TryVerify(motDePasse, stored, out upgrade)) return false;
            if (upgrade) using (SqliteCommand update = connection.CreateCommand())
            { update.CommandText = "UPDATE Etudiant SET motDePasseHash=@hash WHERE idEtudiant=@id AND motDePasseHash=@old;"; update.Parameters.AddWithValue("@hash", PasswordSecurity.Hash(motDePasse)); update.Parameters.AddWithValue("@id", id); update.Parameters.AddWithValue("@old", stored); update.ExecuteNonQuery(); }
            TeacherSession.Close(); SessionEtudiant.Ouvrir(id, first, last); return true;
        }
    }
}
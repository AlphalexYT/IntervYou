using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using UnityEngine;

// Gère la création de compte et la connexion des étudiants.
// On ne touche PAS au DatabaseManager du coéquipier : on prépare juste
// ce qu'il manque (colonne mot de passe + une classe par défaut).
public class EtudiantAuthService
{
    private string connectionString;

    public EtudiantAuthService()
    {
        string chemin = System.IO.Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = "Data Source=" + chemin;
        PreparerSchema();
    }

    private void PreparerSchema()
    {
        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            // Au cas où la colonne mot de passe n'existe pas encore.
            // Si elle existe déjà, ça échoue et on ignore.
            try
            {
                var alter = connection.CreateCommand();
                alter.CommandText = "ALTER TABLE Etudiant ADD COLUMN motDePasseHash TEXT;";
                alter.ExecuteNonQuery();
            }
            catch
            {
                // colonne déjà présente -> rien à faire
            }

            // Une classe par défaut pour pouvoir rattacher les étudiants (idClasse NOT NULL).
            var classe = connection.CreateCommand();
            classe.CommandText = @"
                INSERT OR IGNORE INTO Classe (idClasse, nomClasse, session, idEnseignant)
                VALUES (1, 'Classe par défaut', 'A26', 1);";
            classe.ExecuteNonQuery();
        }
    }

    // Crée un compte. Retourne "" si ok, sinon un message d'erreur.
    // En cas de succès, connecte directement l'étudiant (remplit la session).
    public string Inscrire(string prenom, string nom, string courriel, string motDePasse)
    {
        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO Etudiant (prenom, nom, courriel, idClasse, motDePasseHash)
                VALUES (@prenom, @nom, @courriel, 1, @hash);";
            command.Parameters.AddWithValue("@prenom", prenom);
            command.Parameters.AddWithValue("@nom", nom);
            command.Parameters.AddWithValue("@courriel", courriel);
            command.Parameters.AddWithValue("@hash", Hacher(motDePasse));

            try
            {
                command.ExecuteNonQuery();
            }
            catch (SqliteException)
            {
                return "Ce courriel est déjà utilisé.";
            }

            // Récupère l'id du nouveau compte et ouvre la session
            var idCmd = connection.CreateCommand();
            idCmd.CommandText = "SELECT last_insert_rowid();";
            int nouvelId = (int)(long)idCmd.ExecuteScalar();

            SessionEtudiant.Ouvrir(nouvelId, prenom, nom);
            return "";
        }
    }

    // Connexion : vérifie le couple courriel / mot de passe et remplit la session.
    // Retourne true si c'est bon.
    public bool Connecter(string courriel, string motDePasse)
    {
        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT idEtudiant, prenom, nom FROM Etudiant
                WHERE courriel = @courriel AND motDePasseHash = @hash;";
            command.Parameters.AddWithValue("@courriel", courriel);
            command.Parameters.AddWithValue("@hash", Hacher(motDePasse));

            using (var reader = command.ExecuteReader())
            {
                if (reader.Read())
                {
                    int id = reader.GetInt32(0);
                    string prenom = reader.GetString(1);
                    string nom = reader.GetString(2);
                    SessionEtudiant.Ouvrir(id, prenom, nom);
                    return true;
                }
            }
            return false;
        }
    }

    // SHA-256 du mot de passe en hexadécimal.
    private string Hacher(string texte)
    {
        using (var sha = SHA256.Create())
        {
            byte[] octets = sha.ComputeHash(Encoding.UTF8.GetBytes(texte));
            StringBuilder sb = new StringBuilder();
            foreach (byte b in octets)
            {
                sb.Append(b.ToString("x2"));
            }
            return sb.ToString();
        }
    }
}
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
                VALUES (1, 'Default class', 'A26', 1);";
            classe.ExecuteNonQuery();
        }
    }

    // Courriels acceptés : seulement ces domaines (on peut en ajouter ici)
    private static readonly string[] domainesAutorises = { "gmail.com", "cegeplapocatiere.qc.ca" };

    // Vérifie la forme (nom@domaine) ET que le domaine est autorisé
    public static bool CourrielValide(string courriel)
    {
        if (string.IsNullOrWhiteSpace(courriel)) return false;

        courriel = courriel.Trim().ToLower();

        int arobase = courriel.IndexOf('@');
        if (arobase <= 0 || arobase != courriel.LastIndexOf('@')) return false;

        string avant = courriel.Substring(0, arobase);
        string domaine = courriel.Substring(arobase + 1);

        // Avant le @ : lettres, chiffres, point, tiret, souligné, plus
        foreach (char c in avant)
        {
            bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')
                || c == '.' || c == '_' || c == '-' || c == '+';
            if (!ok) return false;
        }
        if (avant.StartsWith(".") || avant.EndsWith(".") || avant.Contains("..")) return false;

        return Array.IndexOf(domainesAutorises, domaine) >= 0;
    }

    // Crée un compte. Retourne "" si ok, sinon un message d'erreur.
    // En cas de succès, connecte directement l'étudiant (remplit la session).
    public string Inscrire(string prenom, string nom, string courriel, string motDePasse)
    {
        courriel = courriel.Trim().ToLower();

        if (!CourrielValide(courriel))
            return "Please use an email ending with @gmail.com or @cegeplapocatiere.qc.ca.";

        if (motDePasse.Length < 4)
            return "The password must have at least 4 characters.";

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
                return "This email address is already registered.";
            }

            // Récupère l'id du nouveau compte et ouvre la session
            var idCmd = connection.CreateCommand();
            idCmd.CommandText = "SELECT last_insert_rowid();";
            int nouvelId = (int)(long)idCmd.ExecuteScalar();

            SessionEtudiant.Ouvrir(nouvelId, prenom, nom);
            SessionEtudiant.Courriel = courriel;
            SessionEtudiant.MotDePasse = motDePasse;
            return "";
        }
    }

    // Connexion : vérifie le couple courriel / mot de passe et remplit la session.
    // Retourne true si c'est bon.
    public bool Connecter(string courriel, string motDePasse)
    {
        courriel = courriel.Trim().ToLower();

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT idEtudiant, prenom, nom FROM Etudiant
                WHERE courriel = @courriel COLLATE NOCASE AND motDePasseHash = @hash;";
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
                    SessionEtudiant.Courriel = courriel;
                    SessionEtudiant.MotDePasse = motDePasse;
                    return true;
                }
            }
            return false;
        }
    }

    // Change le mot de passe. Retourne "" si ok, sinon un message d'erreur.
    public string ChangerMotDePasse(int idEtudiant, string ancien, string nouveau)
    {
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                // 1. L'ancien mot de passe est-il le bon ?
                var verif = connection.CreateCommand();
                verif.CommandText = @"
                    SELECT COUNT(*) FROM Etudiant
                    WHERE idEtudiant = @id AND motDePasseHash = @ancien;";
                verif.Parameters.AddWithValue("@id", idEtudiant);
                verif.Parameters.AddWithValue("@ancien", Hacher(ancien));

                if ((long)verif.ExecuteScalar() == 0)
                    return "Current password is incorrect.";

                // 2. On enregistre le nouveau (haché)
                var maj = connection.CreateCommand();
                maj.CommandText = "UPDATE Etudiant SET motDePasseHash = @nouveau WHERE idEtudiant = @id;";
                maj.Parameters.AddWithValue("@nouveau", Hacher(nouveau));
                maj.Parameters.AddWithValue("@id", idEtudiant);
                maj.ExecuteNonQuery();

                return "";
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[PASSWORD] " + e.Message);
            return "Could not change the password. Please tell the team (see the Console).";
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
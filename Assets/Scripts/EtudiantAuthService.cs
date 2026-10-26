using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using UnityEngine;

// Gère la création de compte et la connexion des étudiants.
// L'étudiant est lié à un NIVEAU (Etudiant.idNiveau_Actuel), plus à une classe.
// Son niveau vient du devoir importé (NomNiveau / IdNiveau du JSON de l'enseignant).
public class EtudiantAuthService
{
    private static string ConnectionString =>
        "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    private readonly string connectionString;

    public EtudiantAuthService()
    {
        connectionString = ConnectionString;
        PreparerSchema();
    }

    // S'assure que les tables existent (schéma du coéquipier : TenantSchema).
    // Utile si la navigation démarre avant l'objet DataBaseManager.
    private void PreparerSchema()
    {
        using (var connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            TenantSchema.Initialize(connection);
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
    // Pas de niveau au départ : il sera défini au premier devoir importé.
    public string Inscrire(string prenom, string nom, string courriel, string motDePasse)
    {
        courriel = courriel.Trim().ToLower();

        if (!CourrielValide(courriel))
            return "Please use an email ending with @gmail.com or @cegeplapocatiere.qc.ca.";

        if (motDePasse.Length < 4)
            return "The password must have at least 4 characters.";

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();

            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO Etudiant (prenom, nom, courriel, motDePasseHash)
                VALUES (@prenom, @nom, @courriel, @hash);";
            command.Parameters.AddWithValue("@prenom", prenom);
            command.Parameters.AddWithValue("@nom", nom);
            command.Parameters.AddWithValue("@courriel", courriel);
            command.Parameters.AddWithValue("@hash", Hacher(motDePasse));

            try
            {
                command.ExecuteNonQuery();
            }
            catch (SqliteException e)
            {
                Debug.LogWarning("[SIGN UP] " + e.Message);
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

    // ---------------- Niveau de l'étudiant ----------------

    // Lie l'étudiant au niveau du devoir importé.
    // On cherche un niveau du même nom dans la base locale ; s'il n'existe pas, on le crée.
    // Retourne true si c'est bon.
    public static bool DefinirNiveauDepuisDevoir(int idEtudiant, string nomNiveau, int idNiveauFichier)
    {
        if (idEtudiant <= 0) return false;

        string nom = string.IsNullOrWhiteSpace(nomNiveau) ? "Level " + idNiveauFichier : nomNiveau.Trim();

        try
        {
            using (var connection = new SqliteConnection(ConnectionString))
            {
                connection.OpenWithForeignKeys();

                int idNiveau = TrouverOuCreerNiveau(connection, nom, Math.Max(1, idNiveauFichier));

                var maj = connection.CreateCommand();
                maj.CommandText = "UPDATE Etudiant SET idNiveau_Actuel = @niveau WHERE idEtudiant = @id;";
                maj.Parameters.AddWithValue("@niveau", idNiveau);
                maj.Parameters.AddWithValue("@id", idEtudiant);
                maj.ExecuteNonQuery();

                Debug.Log("[LEVEL] Student " + idEtudiant + " -> level '" + nom + "' (idNiveau " + idNiveau + ")");
                return true;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[LEVEL] Could not set the student level : " + e.Message);
            return false;
        }
    }

    // Nom du niveau actuel de l'étudiant, ou null s'il n'en a pas encore
    public static string NomNiveauActuel(int idEtudiant)
    {
        if (idEtudiant <= 0) return null;

        try
        {
            using (var connection = new SqliteConnection(ConnectionString))
            {
                connection.Open();

                var command = connection.CreateCommand();
                command.CommandText = @"
                    SELECT n.nom FROM Etudiant e
                    JOIN Niveau n ON n.idNiveau = e.idNiveau_Actuel
                    WHERE e.idEtudiant = @id;";
                command.Parameters.AddWithValue("@id", idEtudiant);

                object resultat = command.ExecuteScalar();
                return (resultat == null || resultat == DBNull.Value) ? null : Convert.ToString(resultat);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[LEVEL] " + e.Message);
            return null;
        }
    }

    // Cherche un niveau par son nom (priorité aux niveaux "système" de l'application),
    // sinon le crée pour le propriétaire système (idEnseignant = 0).
    private static int TrouverOuCreerNiveau(SqliteConnection connection, string nom, int ordre)
    {
        var chercher = connection.CreateCommand();
        chercher.CommandText = @"
            SELECT idNiveau FROM Niveau
            WHERE nom = @nom COLLATE NOCASE
            ORDER BY CASE WHEN idEnseignant = 0 THEN 0 ELSE 1 END, idNiveau
            LIMIT 1;";
        chercher.Parameters.AddWithValue("@nom", nom);

        object trouve = chercher.ExecuteScalar();
        if (trouve != null && trouve != DBNull.Value)
            return Convert.ToInt32(trouve);

        var creer = connection.CreateCommand();
        creer.CommandText = @"
            INSERT INTO Niveau (nom, description, ordre, idEnseignant)
            VALUES (@nom, 'Imported from a teacher file', @ordre, 0);";
        creer.Parameters.AddWithValue("@nom", nom);
        creer.Parameters.AddWithValue("@ordre", ordre);
        creer.ExecuteNonQuery();

        var idCmd = connection.CreateCommand();
        idCmd.CommandText = "SELECT last_insert_rowid();";
        return (int)(long)idCmd.ExecuteScalar();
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
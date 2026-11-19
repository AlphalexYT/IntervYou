using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using UnityEngine;

/// <summary>
/// Handles student account registration, sign-in, and password changes.
/// Each operation owns its SQLite connection; no connection is shared across calls.
/// </summary>
public sealed class EtudiantAuthService
{
    // Minimum length of a password (sign-up and password change). Existing shorter passwords still sign in.
    public const int MinimumPasswordLength = 8;

    /// <summary>Returns an English error if the password is too weak, otherwise an empty string.</summary>
    public static string VerifierMotDePasse(string motDePasse)
    {
        if (string.IsNullOrEmpty(motDePasse) || motDePasse.Length < MinimumPasswordLength)
            return "The password must have at least " + MinimumPasswordLength + " characters.";
        if (motDePasse.Trim().Length != motDePasse.Length)
            return "The password cannot start or end with a space.";
        return string.Empty;
    }
    private readonly string connectionString;

    private static readonly string[] AllowedEmailDomains =
    {
        "gmail.com",
        "cegeplapocatiere.qc.ca",
        "cegep-la-pocatiere.qc.ca"
    };

    public EtudiantAuthService()
    {
        string databasePath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = "Data Source=" + databasePath;
        EnsureDatabaseSchema();
    }

    private void EnsureDatabaseSchema()
    {
        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            TenantSchema.Initialize(connection);
        }
    }

    public static bool CourrielValide(string courriel)
    {
        if (string.IsNullOrWhiteSpace(courriel))
            return false;

        string normalizedEmail = courriel.Trim().ToLowerInvariant();
        int atIndex = normalizedEmail.IndexOf('@');
        if (atIndex <= 0 || atIndex != normalizedEmail.LastIndexOf('@'))
            return false;

        string localPart = normalizedEmail.Substring(0, atIndex);
        string domain = normalizedEmail.Substring(atIndex + 1);

        foreach (char character in localPart)
        {
            bool allowedCharacter =
                (character >= 'a' && character <= 'z') ||
                (character >= '0' && character <= '9') ||
                character == '.' || character == '_' || character == '-' || character == '+';

            if (!allowedCharacter)
                return false;
        }

        if (localPart.StartsWith(".", StringComparison.Ordinal) ||
            localPart.EndsWith(".", StringComparison.Ordinal) ||
            localPart.Contains(".."))
        {
            return false;
        }

        return Array.IndexOf(AllowedEmailDomains, domain) >= 0;
    }

    /// <summary>Creates the student account and signs the student in on success.</summary>
    /// <returns>An empty string on success, otherwise an English user-facing error.</returns>
    public string Inscrire(string prenom, string nom, string courriel, string motDePasse)
    {
        if (string.IsNullOrWhiteSpace(prenom) || string.IsNullOrWhiteSpace(nom) ||
            string.IsNullOrWhiteSpace(courriel) || string.IsNullOrEmpty(motDePasse))
        {
            return "Please complete all fields.";
        }

        string normalizedEmail = courriel.Trim().ToLowerInvariant();
        if (!CourrielValide(normalizedEmail))
        {
            return "Use a valid email address from gmail.com, cegeplapocatiere.qc.ca, or cegep-la-pocatiere.qc.ca.";
        }

        string faible = VerifierMotDePasse(motDePasse);
        if (faible != string.Empty)
            return faible;

        int newStudentId;
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();

                using (SqliteTransaction transaction = connection.BeginTransaction())
                {
                    using (SqliteCommand insert = connection.CreateCommand())
                    {
                        insert.Transaction = transaction;
                        insert.CommandText = @"
                            INSERT INTO Etudiant
                                (prenom, nom, courriel, motDePasseHash, idEnseignant, idNiveau_Actuel)
                            VALUES
                                (@firstName, @lastName, @email, @passwordHash, NULL, NULL);";
                        insert.Parameters.AddWithValue("@firstName", prenom.Trim());
                        insert.Parameters.AddWithValue("@lastName", nom.Trim());
                        insert.Parameters.AddWithValue("@email", normalizedEmail);
                        insert.Parameters.AddWithValue("@passwordHash", Hacher(motDePasse));

                        if (insert.ExecuteNonQuery() != 1)
                        {
                            transaction.Rollback();
                            return "Could not create the account. Please try again.";
                        }
                    }

                    using (SqliteCommand identity = connection.CreateCommand())
                    {
                        identity.Transaction = transaction;
                        identity.CommandText = "SELECT last_insert_rowid();";
                        newStudentId = Convert.ToInt32(identity.ExecuteScalar());
                    }

                    transaction.Commit();
                }
            }
        }
        catch (SqliteException exception)
        {
            if (exception.SqliteErrorCode == 19 &&
                exception.Message.IndexOf("Etudiant.courriel", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "This email address is already registered.";
            }

            Debug.LogError("[STUDENT AUTH] Account creation failed: " + exception);
            return "Could not create the account. Please try again.";
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Account creation failed: " + exception);
            return "Could not create the account. Please try again.";
        }

        SessionEtudiant.Ouvrir(newStudentId, prenom.Trim(), nom.Trim());
        SessionEtudiant.Courriel = normalizedEmail;
        SessionEtudiant.MotDePasse = motDePasse;
        return string.Empty;
    }

    /// <summary>Authenticates a student and updates the active student session.</summary>
    public bool Connecter(string courriel, string motDePasse)
    {
        if (string.IsNullOrWhiteSpace(courriel) || string.IsNullOrEmpty(motDePasse))
            return false;

        string normalizedEmail = courriel.Trim().ToLowerInvariant();
        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"
                    SELECT idEtudiant, prenom, nom
                    FROM Etudiant
                    WHERE lower(courriel) = lower(@email) AND motDePasseHash = @passwordHash;";
                command.Parameters.AddWithValue("@email", normalizedEmail);
                command.Parameters.AddWithValue("@passwordHash", Hacher(motDePasse));

                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    if (!reader.Read())
                        return false;

                    int studentId = reader.GetInt32(0);
                    string firstName = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                    string lastName = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);

                    SessionEtudiant.Ouvrir(studentId, firstName, lastName);
                    SessionEtudiant.Courriel = normalizedEmail;
                    SessionEtudiant.MotDePasse = motDePasse;
                    return true;
                }
            }
        }
    }

    /// <summary>Changes the password after verifying the current credential.</summary>
    public string ChangerMotDePasse(int idEtudiant, string ancien, string nouveau)
    {
        if (idEtudiant <= 0 || string.IsNullOrEmpty(ancien) || string.IsNullOrEmpty(nouveau))
            return "Complete all password fields.";

        string faible = VerifierMotDePasse(nouveau);
        if (faible != string.Empty)
            return faible;

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction transaction = connection.BeginTransaction())
                {
                    using (SqliteCommand verify = connection.CreateCommand())
                    {
                        verify.Transaction = transaction;
                        verify.CommandText = @"
                            SELECT COUNT(*)
                            FROM Etudiant
                            WHERE idEtudiant = @studentId AND motDePasseHash = @currentHash;";
                        verify.Parameters.AddWithValue("@studentId", idEtudiant);
                        verify.Parameters.AddWithValue("@currentHash", Hacher(ancien));

                        if (Convert.ToInt64(verify.ExecuteScalar()) == 0)
                            return "Current password is incorrect.";
                    }

                    using (SqliteCommand update = connection.CreateCommand())
                    {
                        update.Transaction = transaction;
                        update.CommandText = @"
                            UPDATE Etudiant
                            SET motDePasseHash = @newHash
                            WHERE idEtudiant = @studentId;";
                        update.Parameters.AddWithValue("@newHash", Hacher(nouveau));
                        update.Parameters.AddWithValue("@studentId", idEtudiant);

                        if (update.ExecuteNonQuery() != 1)
                        {
                            transaction.Rollback();
                            return "Could not change the password. Please try again.";
                        }
                    }

                    transaction.Commit();
                }
            }

            return string.Empty;
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Password update failed: " + exception);
            return "Could not change the password. Please try again.";
        }
    }

    /// <summary>Returns the current proficiency level for a student, or a readable fallback.</summary>
    public static string NomNiveauActuel(int idEtudiant)
    {
        const string fallback = "Unassigned Level";
        if (idEtudiant <= 0)
            return fallback;

        try
        {
            string databasePath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
            using (SqliteConnection connection = new SqliteConnection("Data Source=" + databasePath))
            {
                connection.OpenWithForeignKeys();
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = @"
                        SELECT n.nom
                        FROM Etudiant e
                        LEFT JOIN Niveau n ON n.idNiveau = e.idNiveau_Actuel
                        WHERE e.idEtudiant = @studentId
                        LIMIT 1;";
                    command.Parameters.AddWithValue("@studentId", idEtudiant);

                    object value = command.ExecuteScalar();
                    if (value == null || value == DBNull.Value)
                        return fallback;

                    string levelName = Convert.ToString(value);
                    return string.IsNullOrWhiteSpace(levelName) ? fallback : levelName;
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Could not load the current level: " + exception);
            return fallback;
        }
    }

    /// <summary>Assigns an existing level to a student in a parameterized transaction.</summary>
    public static bool DefinirNiveauDepuisDevoir(int idEtudiant, int idNiveau)
    {
        if (idEtudiant <= 0 || idNiveau <= 0)
            return false;

        try
        {
            string databasePath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
            using (SqliteConnection connection = new SqliteConnection("Data Source=" + databasePath))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction transaction = connection.BeginTransaction())
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"
                        UPDATE Etudiant
                        SET idNiveau_Actuel = @levelId
                        WHERE idEtudiant = @studentId
                          AND EXISTS (SELECT 1 FROM Niveau WHERE idNiveau = @levelId);";
                    command.Parameters.AddWithValue("@levelId", idNiveau);
                    command.Parameters.AddWithValue("@studentId", idEtudiant);

                    if (command.ExecuteNonQuery() != 1)
                    {
                        transaction.Rollback();
                        return false;
                    }

                    transaction.Commit();
                    return true;
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Could not assign the level: " + exception);
            return false;
        }
    }

    /// <summary>Compatibility overload for assignment metadata that includes the level name.</summary>
    public static bool DefinirNiveauDepuisDevoir(int idEtudiant, string nomNiveau, int idNiveau)
    {
        return DefinirNiveauDepuisDevoir(idEtudiant, idNiveau);
    }
    // SHA-256 password digest retained for compatibility with existing student credentials.
    private string Hacher(string texte)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] octets = sha.ComputeHash(Encoding.UTF8.GetBytes(texte));
            StringBuilder sb = new StringBuilder();
            foreach (byte octet in octets)
                sb.Append(octet.ToString("x2"));
            return sb.ToString();
        }
    }
}
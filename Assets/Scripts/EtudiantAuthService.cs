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
            AjouterColonnesSecurite(connection);
        }
    }

    // ---------------- Security question (forgotten password) ----------------

    /// <summary>Questions offered at sign-up and in My Account.</summary>
    public static readonly string[] QuestionsSecurite =
    {
        "What was the name of your first pet?",
        "In which city were you born?",
        "What is the name of your favorite teacher?",
        "What was the name of your first school?",
        "What is your favorite food?"
    };

    private const int MinimumAnswerLength = 2;
    private const int MaxAttempts = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(5);
    // email -> (wrong answers, locked until). Kept in memory: limits guessing the answer.
    private static readonly System.Collections.Generic.Dictionary<string, int> wrongAnswers =
        new System.Collections.Generic.Dictionary<string, int>();
    private static readonly System.Collections.Generic.Dictionary<string, DateTime> lockedUntil =
        new System.Collections.Generic.Dictionary<string, DateTime>();

    // Adds the 2 columns to the Etudiant table if they do not exist yet (older databases).
    private static void AjouterColonnesSecurite(SqliteConnection connection)
    {
        foreach (string column in new[] { "questionSecurite", "reponseSecuriteHash", "nomNiveauActuel" })
        {
            using (SqliteCommand check = connection.CreateCommand())
            {
                check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Etudiant') WHERE name = @name;";
                check.Parameters.AddWithValue("@name", column);
                if (Convert.ToInt64(check.ExecuteScalar()) > 0)
                    continue;
            }
            using (SqliteCommand add = connection.CreateCommand())
            {
                add.CommandText = "ALTER TABLE Etudiant ADD COLUMN " + column + " TEXT;";
                add.ExecuteNonQuery();
            }
        }
    }

    // The answer is compared without capitals, accents, punctuation or extra spaces ("Paris" = "paris ").
    private static string NormaliserReponse(string reponse)
    {
        if (string.IsNullOrWhiteSpace(reponse))
            return string.Empty;
        string decomposed = reponse.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        StringBuilder sb = new StringBuilder();
        bool space = false;
        foreach (char c in decomposed)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(c)) { sb.Append(c); space = false; }
            else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
        }
        return sb.ToString().Trim();
    }

    // The email is mixed in, so two students with the same answer never have the same code.
    private string HacherReponse(string courriel, string reponse)
    {
        return Hacher(courriel.Trim().ToLowerInvariant() + "|" + NormaliserReponse(reponse));
    }

    /// <summary>Returns an English error if the question/answer pair is not valid, otherwise an empty string.</summary>
    public static string VerifierQuestionSecurite(string question, string reponse)
    {
        if (string.IsNullOrWhiteSpace(question) || Array.IndexOf(QuestionsSecurite, question) < 0)
            return "Choose a security question.";
        if (NormaliserReponse(reponse).Length < MinimumAnswerLength)
            return "Write an answer to your security question (at least " + MinimumAnswerLength + " characters).";
        return string.Empty;
    }

    /// <summary>The security question of this account, or null if there is none (or no account).</summary>
    public string QuestionDe(string courriel)
    {
        if (string.IsNullOrWhiteSpace(courriel))
            return null;
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT questionSecurite FROM Etudiant WHERE lower(courriel) = lower(@email) LIMIT 1;";
                    command.Parameters.AddWithValue("@email", courriel.Trim());
                    object value = command.ExecuteScalar();
                    return value == null || value == DBNull.Value ? null : Convert.ToString(value);
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Could not read the security question: " + exception);
            return null;
        }
    }

    /// <summary>The security question of a signed-in student, or null.</summary>
    public string QuestionDe(int idEtudiant)
    {
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT questionSecurite FROM Etudiant WHERE idEtudiant = @id;";
                    command.Parameters.AddWithValue("@id", idEtudiant);
                    object value = command.ExecuteScalar();
                    return value == null || value == DBNull.Value ? null : Convert.ToString(value);
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Could not read the security question: " + exception);
            return null;
        }
    }

    /// <summary>Forgotten password: checks the answer, then sets the new password.</summary>
    /// <returns>An empty string on success, otherwise an English user-facing error.</returns>
    public string ReinitialiserMotDePasse(string courriel, string reponse, string nouveau)
    {
        if (string.IsNullOrWhiteSpace(courriel) || string.IsNullOrWhiteSpace(reponse) || string.IsNullOrEmpty(nouveau))
            return "Please complete all fields.";

        string email = courriel.Trim().ToLowerInvariant();
        if (lockedUntil.TryGetValue(email, out DateTime until) && DateTime.Now < until)
            return "Too many wrong answers. Try again in a few minutes.";

        string faible = VerifierMotDePasse(nouveau);
        if (faible != string.Empty)
            return faible;

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();

                int studentId;
                string storedAnswer;
                using (SqliteCommand read = connection.CreateCommand())
                {
                    read.CommandText = "SELECT idEtudiant, reponseSecuriteHash FROM Etudiant WHERE lower(courriel) = @email LIMIT 1;";
                    read.Parameters.AddWithValue("@email", email);
                    using (SqliteDataReader reader = read.ExecuteReader())
                    {
                        if (!reader.Read())
                            return "No account was found with this email address.";
                        studentId = reader.GetInt32(0);
                        storedAnswer = reader.IsDBNull(1) ? null : reader.GetString(1);
                    }
                }

                if (string.IsNullOrEmpty(storedAnswer))
                    return "This account has no security question. Ask your teacher for help.";

                if (storedAnswer != HacherReponse(email, reponse))
                {
                    int count = wrongAnswers.TryGetValue(email, out int previous) ? previous + 1 : 1;
                    wrongAnswers[email] = count;
                    if (count >= MaxAttempts)
                    {
                        wrongAnswers[email] = 0;
                        lockedUntil[email] = DateTime.Now + LockDuration;
                        return "Too many wrong answers. Try again in a few minutes.";
                    }
                    return "The answer is not correct. " + (MaxAttempts - count) + " attempt(s) left.";
                }

                using (SqliteCommand update = connection.CreateCommand())
                {
                    update.CommandText = "UPDATE Etudiant SET motDePasseHash = @hash WHERE idEtudiant = @id;";
                    update.Parameters.AddWithValue("@hash", Hacher(nouveau));
                    update.Parameters.AddWithValue("@id", studentId);
                    if (update.ExecuteNonQuery() != 1)
                        return "Could not change the password. Please try again.";
                }
            }

            wrongAnswers.Remove(email);
            lockedUntil.Remove(email);
            return string.Empty;
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Password reset failed: " + exception);
            return "Could not change the password. Please try again.";
        }
    }

    /// <summary>Sets or changes the security question (My Account). Needs the current password.</summary>
    public string DefinirQuestionSecurite(int idEtudiant, string motDePasseActuel, string question, string reponse)
    {
        if (idEtudiant <= 0 || string.IsNullOrEmpty(motDePasseActuel))
            return "Enter your current password.";

        string invalide = VerifierQuestionSecurite(question, reponse);
        if (invalide != string.Empty)
            return invalide;

        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();

                string email;
                using (SqliteCommand verify = connection.CreateCommand())
                {
                    verify.CommandText = "SELECT courriel FROM Etudiant WHERE idEtudiant = @id AND motDePasseHash = @hash;";
                    verify.Parameters.AddWithValue("@id", idEtudiant);
                    verify.Parameters.AddWithValue("@hash", Hacher(motDePasseActuel));
                    object value = verify.ExecuteScalar();
                    if (value == null || value == DBNull.Value)
                        return "Current password is incorrect.";
                    email = Convert.ToString(value);
                }

                using (SqliteCommand update = connection.CreateCommand())
                {
                    update.CommandText = "UPDATE Etudiant SET questionSecurite = @question, reponseSecuriteHash = @answer WHERE idEtudiant = @id;";
                    update.Parameters.AddWithValue("@question", question);
                    update.Parameters.AddWithValue("@answer", HacherReponse(email, reponse));
                    update.Parameters.AddWithValue("@id", idEtudiant);
                    update.ExecuteNonQuery();
                }
            }
            return string.Empty;
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Could not save the security question: " + exception);
            return "Could not save the security question. Please try again.";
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

        // Any provider is accepted: only the shape of the domain is checked (a.b, no spaces, no empty parts).
        if (domain.Length < 3 || domain.StartsWith(".", StringComparison.Ordinal) ||
            domain.EndsWith(".", StringComparison.Ordinal) || domain.Contains("..") || !domain.Contains("."))
        {
            return false;
        }

        foreach (char character in domain)
        {
            bool allowedCharacter =
                (character >= 'a' && character <= 'z') ||
                (character >= '0' && character <= '9') ||
                character == '.' || character == '-';

            if (!allowedCharacter)
                return false;
        }

        return true;
    }

    /// <summary>Creates the student account and signs the student in on success.</summary>
    /// <returns>An empty string on success, otherwise an English user-facing error.</returns>
    public string Inscrire(string prenom, string nom, string courriel, string motDePasse)
    {
        return Inscrire(prenom, nom, courriel, motDePasse, null, null);
    }

    /// <summary>Same, with the security question chosen at sign-up (used to recover a forgotten password).</summary>
    public string Inscrire(string prenom, string nom, string courriel, string motDePasse, string question, string reponse)
    {
        if (string.IsNullOrWhiteSpace(prenom) || string.IsNullOrWhiteSpace(nom) ||
            string.IsNullOrWhiteSpace(courriel) || string.IsNullOrEmpty(motDePasse))
        {
            return "Please complete all fields.";
        }

        string normalizedEmail = courriel.Trim().ToLowerInvariant();
        if (!CourrielValide(normalizedEmail))
        {
            return "Use a valid email address.";
        }

        string faible = VerifierMotDePasse(motDePasse);
        if (faible != string.Empty)
            return faible;

        if (question != null)
        {
            string invalide = VerifierQuestionSecurite(question, reponse);
            if (invalide != string.Empty)
                return invalide;
        }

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
                                (prenom, nom, courriel, motDePasseHash, idEnseignant, idNiveau_Actuel, questionSecurite, reponseSecuriteHash)
                            VALUES
                                (@firstName, @lastName, @email, @passwordHash, NULL, NULL, @question, @answer);";
                        insert.Parameters.AddWithValue("@firstName", prenom.Trim());
                        insert.Parameters.AddWithValue("@lastName", nom.Trim());
                        insert.Parameters.AddWithValue("@email", normalizedEmail);
                        insert.Parameters.AddWithValue("@passwordHash", Hacher(motDePasse));
                        insert.Parameters.AddWithValue("@question", question == null ? (object)DBNull.Value : question);
                        insert.Parameters.AddWithValue("@answer", question == null ? (object)DBNull.Value : HacherReponse(normalizedEmail, reponse));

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
                AjouterColonnesSecurite(connection);
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = @"
                        SELECT COALESCE(NULLIF(trim(e.nomNiveauActuel), ''), n.nom)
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
        if (idEtudiant <= 0)
            return false;

        nomNiveau = string.IsNullOrWhiteSpace(nomNiveau) ? string.Empty : nomNiveau.Trim();
        if (nomNiveau.Length == 0 && idNiveau <= 0)
            return false;

        try
        {
            string databasePath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
            using (SqliteConnection connection = new SqliteConnection("Data Source=" + databasePath))
            {
                connection.OpenWithForeignKeys();
                AjouterColonnesSecurite(connection);
                using (SqliteCommand command = connection.CreateCommand())
                {
                    // The teacher's file already names the level: keep that name on the student.
                    // The link to a Niveau row is only set when that row exists on this computer.
                    command.CommandText = @"
                        UPDATE Etudiant
                        SET idNiveau_Actuel = COALESCE((SELECT idNiveau FROM Niveau WHERE idNiveau = @levelId), idNiveau_Actuel),
                            nomNiveauActuel = NULLIF(@levelName, '')
                        WHERE idEtudiant = @studentId;";
                    command.Parameters.AddWithValue("@levelId", idNiveau);
                    command.Parameters.AddWithValue("@levelName", nomNiveau);
                    command.Parameters.AddWithValue("@studentId", idEtudiant);
                    return command.ExecuteNonQuery() == 1;
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[STUDENT AUTH] Could not assign the level: " + exception);
            return false;
        }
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
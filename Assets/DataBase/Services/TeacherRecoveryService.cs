using System;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using UnityEngine;

public sealed class RecoveryResult
{
    public bool Success;
    public string Error;
}

/// <summary>
/// Teacher password recovery without e-mail (the app works offline), like the student path:
///  A. Security question: chosen at sign-up (or in My account); only a PBKDF2 hash of the normalized answer is stored.
///     With e-mail + answer the teacher sets a new password.
///  B. Fallback: e-mail + the school's teacher access code (TeacherAccessCode), when the answer is forgotten
///     or the account has no question yet.
/// Questions live in their own table (QuestionSecuriteEnseignant), created on demand; no existing table is modified.
/// The old CleRecuperation table (recovery keys) is no longer used but is left untouched.
/// Repeated failures lock resets for a short time. Messages never reveal whether an e-mail exists:
/// an unknown e-mail gets a stable decoy question and the same error as a wrong answer.
/// </summary>
public class TeacherRecoveryService
{
    public const int MinimumPasswordLength = 8;
    public const int MinimumAnswerLength = 2;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromSeconds(60);

    /// <summary>Same questions as the student path.</summary>
    public static string[] Questions => EtudiantAuthService.QuestionsSecurite;

    internal static Func<DateTime> UtcNow = () => DateTime.UtcNow;
    private static int failedAttempts;
    private static DateTime lockedUntilUtc = DateTime.MinValue;

    private readonly string connectionString;

    public TeacherRecoveryService()
    {
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
    }

    public static int LockSecondsLeft
    {
        get
        {
            double seconds = (lockedUntilUtc - UtcNow()).TotalSeconds;
            return seconds > 0 ? (int)Math.Ceiling(seconds) : 0;
        }
    }

    public static void EnsureSchema(SqliteConnection connection, SqliteTransaction transaction = null)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = @"CREATE TABLE IF NOT EXISTS QuestionSecuriteEnseignant(
                idEnseignant INTEGER PRIMARY KEY REFERENCES Enseignant(idEnseignant),
                question TEXT NOT NULL,
                reponseHash TEXT NOT NULL,
                dateModification TEXT NOT NULL);";
            command.ExecuteNonQuery();
        }
    }

    // ---------------- Questions ----------------

    /// <summary>English error when the question/answer pair is not valid, otherwise an empty string.</summary>
    public static string ValidateQuestion(string question, string answer)
    {
        if (string.IsNullOrWhiteSpace(question) || Array.IndexOf(Questions, question) < 0)
            return "Choose a security question.";
        if (NormalizeAnswer(answer).Length < MinimumAnswerLength)
            return "Write an answer to your security question (at least " + MinimumAnswerLength + " characters).";
        return string.Empty;
    }

    /// <summary>
    /// Saves (or replaces) the question of a teacher inside the caller's transaction, so sign-up creates
    /// the account and its question together. The pair must have passed ValidateQuestion.
    /// </summary>
    public static void SaveQuestion(SqliteConnection connection, SqliteTransaction tx, int teacherId, string question, string answer)
    {
        if (teacherId <= 0)
            throw new ArgumentOutOfRangeException(nameof(teacherId));
        string invalid = ValidateQuestion(question, answer);
        if (invalid.Length > 0)
            throw new ArgumentException(invalid);
        EnsureSchema(connection, tx);
        using (SqliteCommand upsert = connection.CreateCommand())
        {
            upsert.Transaction = tx;
            upsert.CommandText = @"INSERT INTO QuestionSecuriteEnseignant(idEnseignant, question, reponseHash, dateModification)
                VALUES(@id, @question, @hash, @date)
                ON CONFLICT(idEnseignant) DO UPDATE SET question=excluded.question, reponseHash=excluded.reponseHash,
                    dateModification=excluded.dateModification;";
            upsert.Parameters.AddWithValue("@id", teacherId);
            upsert.Parameters.AddWithValue("@question", question);
            upsert.Parameters.AddWithValue("@hash", PasswordSecurity.Hash(NormalizeAnswer(answer)));
            upsert.Parameters.AddWithValue("@date", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            upsert.ExecuteNonQuery();
        }
    }

    /// <summary>My account: setting or changing the question requires the current password.</summary>
    public RecoveryResult SetQuestionWithPassword(int teacherId, string currentPassword, string question, string answer)
    {
        if (teacherId <= 0)
            return Fail("Sign in again to set your security question.");
        string invalid = ValidateQuestion(question, answer);
        if (invalid.Length > 0)
            return Fail(invalid);
        if (string.IsNullOrEmpty(currentPassword))
            return Fail("Enter your current password.");
        try
        {
            using (SqliteConnection connection = Open())
            using (SqliteTransaction tx = connection.BeginTransaction())
            {
                object stored = Scalar(connection, tx, "SELECT motDePasseHash FROM Enseignant WHERE idEnseignant=@id;", teacherId);
                if (stored == null || stored is DBNull || !PasswordSecurity.Verify(currentPassword, Convert.ToString(stored, CultureInfo.InvariantCulture)))
                    return Fail("Your current password is not correct.");
                SaveQuestion(connection, tx, teacherId, question, answer);
                tx.Commit();
                return new RecoveryResult { Success = true };
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[RECOVERY] Security question could not be saved: " + exception.Message);
            return Fail("The security question could not be saved. Try again.");
        }
    }

    /// <summary>Question of a signed-in teacher and the date it was set, or null when there is none.</summary>
    public string QuestionOf(int teacherId, out string setOn)
    {
        setOn = null;
        using (SqliteConnection connection = Open())
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = "SELECT question, dateModification FROM QuestionSecuriteEnseignant WHERE idEnseignant=@id;";
            command.Parameters.AddWithValue("@id", teacherId);
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                if (!reader.Read())
                    return null;
                setOn = reader.IsDBNull(1) ? null : reader.GetString(1);
                return reader.IsDBNull(0) ? null : reader.GetString(0);
            }
        }
    }

    /// <summary>
    /// Sign-in screen: the question to show for this e-mail. An unknown e-mail, or an account without a question,
    /// gets a stable decoy question, so the screen never tells whether an account exists.
    /// Returns null only when the e-mail is empty.
    /// </summary>
    public string QuestionForEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return null;
        string normalized = email.Trim().ToLowerInvariant();
        try
        {
            using (SqliteConnection connection = Open())
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT q.question FROM QuestionSecuriteEnseignant q
                    JOIN Enseignant e ON e.idEnseignant = q.idEnseignant
                    WHERE lower(e.courriel) = @email AND e.idEnseignant > 0;";
                command.Parameters.AddWithValue("@email", normalized);
                object value = command.ExecuteScalar();
                if (value != null && !(value is DBNull))
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[RECOVERY] Security question could not be read: " + exception.Message);
        }
        return DecoyQuestion(normalized);
    }

    // ---------------- Resets ----------------

    /// <summary>A. E-mail + answer to the security question + new password.</summary>
    public RecoveryResult ResetWithSecurityAnswer(string email, string answer, string newPassword, string confirmPassword)
    {
        return Reset(email, newPassword, confirmPassword, "The e-mail or the answer is not correct.",
            (connection, tx, teacherId) =>
            {
                string normalized = NormalizeAnswer(answer);
                if (teacherId <= 0 || normalized.Length == 0)
                    return false;
                EnsureSchema(connection, tx);
                object stored = Scalar(connection, tx, "SELECT reponseHash FROM QuestionSecuriteEnseignant WHERE idEnseignant=@id;", teacherId);
                return stored != null && !(stored is DBNull) &&
                       PasswordSecurity.Verify(normalized, Convert.ToString(stored, CultureInfo.InvariantCulture));
            });
    }

    /// <summary>B. Fallback: e-mail + the school's teacher access code + new password.</summary>
    public RecoveryResult ResetWithAccessCode(string email, string accessCode, string newPassword, string confirmPassword)
    {
        if (!TeacherAccessCode.IsConfigured)
            return Fail("Password reset with the school code is not set up on this computer. Ask your school's Interv_You administrator.");
        return Reset(email, newPassword, confirmPassword, "The e-mail or school access code is not correct.",
            (connection, tx, teacherId) => TeacherAccessCode.Verify(accessCode) == TeacherAccessCode.Result.Valid);
    }

    private RecoveryResult Reset(string email, string newPassword, string confirmPassword, string wrongMessage,
        Func<SqliteConnection, SqliteTransaction, int, bool> proof)
    {
        if (LockSecondsLeft > 0)
            return Fail("Too many failed attempts. Try again in " + LockSecondsLeft + " seconds.");
        if (string.IsNullOrWhiteSpace(email))
            return Fail("Enter your e-mail address.");
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < MinimumPasswordLength)
            return Fail("The new password must have at least " + MinimumPasswordLength + " characters.");
        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            return Fail("The two passwords are different.");

        try
        {
            using (SqliteConnection connection = Open())
            using (SqliteTransaction tx = connection.BeginTransaction())
            {
                object id;
                using (SqliteCommand find = connection.CreateCommand())
                {
                    find.Transaction = tx;
                    find.CommandText = "SELECT idEnseignant FROM Enseignant WHERE lower(courriel)=lower(@email) AND idEnseignant > 0;";
                    find.Parameters.AddWithValue("@email", email.Trim());
                    id = find.ExecuteScalar();
                }
                int teacherId = id == null || id is DBNull ? 0 : Convert.ToInt32(id);
                // The proof is always checked, so an unknown e-mail looks exactly like a wrong answer or code.
                bool proven = proof(connection, tx, teacherId) && teacherId > 0;
                if (!proven)
                {
                    tx.Rollback();
                    return Failed(wrongMessage);
                }

                using (SqliteCommand update = connection.CreateCommand())
                {
                    update.Transaction = tx;
                    update.CommandText = "UPDATE Enseignant SET motDePasseHash=@hash WHERE idEnseignant=@id;";
                    update.Parameters.AddWithValue("@hash", PasswordSecurity.Hash(newPassword));
                    update.Parameters.AddWithValue("@id", teacherId);
                    update.ExecuteNonQuery();
                }
                tx.Commit();
                failedAttempts = 0;
                return new RecoveryResult { Success = true };
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[RECOVERY] Password reset failed: " + exception.Message);
            return Fail("The password could not be changed. Nothing was modified. Try again.");
        }
    }

    // ---------------- Helpers ----------------

    // The answer is compared without capitals, accents, punctuation or extra spaces ("Paris" = "paris ").
    private static string NormalizeAnswer(string answer)
    {
        if (string.IsNullOrWhiteSpace(answer))
            return string.Empty;
        string decomposed = answer.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        StringBuilder sb = new StringBuilder();
        bool space = false;
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(c)) { sb.Append(c); space = false; }
            else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
        }
        return sb.ToString().Trim();
    }

    // Same e-mail -> same decoy question on every computer and every run (string.GetHashCode is not stable).
    private static string DecoyQuestion(string normalizedEmail)
    {
        uint hash = 2166136261;
        foreach (char c in normalizedEmail)
            hash = (hash ^ c) * 16777619;
        return Questions[(int)(hash % (uint)Questions.Length)];
    }

    private static RecoveryResult Failed(string message)
    {
        failedAttempts++;
        if (failedAttempts >= MaxFailedAttempts)
        {
            failedAttempts = 0;
            lockedUntilUtc = UtcNow() + LockDuration;
            return Fail("Too many failed attempts. Try again in " + LockSecondsLeft + " seconds.");
        }
        return Fail(message);
    }

    private static RecoveryResult Fail(string message) => new RecoveryResult { Success = false, Error = message };

    private SqliteConnection Open()
    {
        SqliteConnection connection = new SqliteConnection(connectionString);
        connection.OpenWithForeignKeys();
        EnsureSchema(connection);
        return connection;
    }

    private static object Scalar(SqliteConnection connection, SqliteTransaction tx, string sql, int id)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = sql;
            command.Parameters.AddWithValue("@id", id);
            return command.ExecuteScalar();
        }
    }

    // For tests only.
    internal static void ResetAttempts()
    {
        failedAttempts = 0;
        lockedUntilUtc = DateTime.MinValue;
    }
}

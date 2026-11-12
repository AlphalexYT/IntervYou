using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using UnityEngine;

public sealed class RecoveryResult
{
    public bool Success;
    public string Error;
    public string NewRecoveryKey;   // shown once to the teacher; only its hash is stored
}

/// <summary>
/// Teacher password recovery without e-mail (the app works offline):
///  A. Recovery key: a random key shown once at sign-up (or created in My account) and stored as a PBKDF2 hash.
///     With e-mail + key the teacher sets a new password; a new key is then issued and the old one stops working.
///  B. Fallback: e-mail + the school's teacher access code (TeacherAccessCode), when the key is lost.
/// Keys live in their own table (CleRecuperation), created on demand; no existing table is modified.
/// Repeated failures lock resets for a short time. Messages never reveal whether an e-mail exists.
/// </summary>
public class TeacherRecoveryService
{
    public const int MinimumPasswordLength = 8;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromSeconds(60);
    private const string KeyAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // no 0/O, 1/I/L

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
            command.CommandText = @"CREATE TABLE IF NOT EXISTS CleRecuperation(
                idEnseignant INTEGER PRIMARY KEY REFERENCES Enseignant(idEnseignant),
                cleHash TEXT NOT NULL,
                dateCreation TEXT NOT NULL);";
            command.ExecuteNonQuery();
        }
    }

    /// <summary>New random key, formatted XXXX-XXXX-XXXX-XXXX (about 79 bits).</summary>
    public static string NewKey()
    {
        byte[] random = new byte[16];
        using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            rng.GetBytes(random);
        StringBuilder key = new StringBuilder(19);
        for (int i = 0; i < 16; i++)
        {
            if (i > 0 && i % 4 == 0)
                key.Append('-');
            key.Append(KeyAlphabet[random[i] % KeyAlphabet.Length]);
        }
        return key.ToString();
    }

    // Spaces, dashes and letter case are ignored when the teacher types the key.
    private static string NormalizeKey(string key)
    {
        StringBuilder normalized = new StringBuilder();
        foreach (char c in (key ?? string.Empty).ToUpperInvariant())
            if (char.IsLetterOrDigit(c))
                normalized.Append(c);
        return normalized.ToString();
    }

    // ---------------- Keys ----------------

    /// <summary>Creates (or replaces) the key of a teacher who has just signed up or proved their password. Returns the key once.</summary>
    public string CreateKey(int teacherId)
    {
        if (teacherId <= 0)
            throw new ArgumentOutOfRangeException(nameof(teacherId));
        using (SqliteConnection connection = Open())
        using (SqliteTransaction tx = connection.BeginTransaction())
        {
            if (Scalar(connection, tx, "SELECT 1 FROM Enseignant WHERE idEnseignant=@id;", teacherId) == null)
                throw new InvalidOperationException("Unknown teacher.");
            string key = StoreNewKey(connection, tx, teacherId);
            tx.Commit();
            return key;
        }
    }

    /// <summary>My account: a new key requires the current password (an unlocked computer is not enough).</summary>
    public RecoveryResult CreateKeyWithPassword(int teacherId, string currentPassword)
    {
        if (teacherId <= 0)
            return Fail("Sign in again to create a recovery key.");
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
                string key = StoreNewKey(connection, tx, teacherId);
                tx.Commit();
                return new RecoveryResult { Success = true, NewRecoveryKey = key };
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[RECOVERY] Key creation failed: " + exception.Message);
            return Fail("The recovery key could not be created. Try again.");
        }
    }

    /// <summary>Date the teacher's key was created, or null when there is none.</summary>
    public string KeyCreatedAt(int teacherId)
    {
        using (SqliteConnection connection = Open())
        {
            object value = Scalar(connection, null, "SELECT dateCreation FROM CleRecuperation WHERE idEnseignant=@id;", teacherId);
            return value == null || value is DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
    }

    // ---------------- Resets ----------------

    /// <summary>A. E-mail + recovery key + new password. Issues a new key (the old one stops working).</summary>
    public RecoveryResult ResetWithRecoveryKey(string email, string recoveryKey, string newPassword, string confirmPassword)
    {
        return Reset(email, newPassword, confirmPassword, "The e-mail or recovery key is not correct.",
            (connection, tx, teacherId) =>
            {
                object stored = Scalar(connection, tx, "SELECT cleHash FROM CleRecuperation WHERE idEnseignant=@id;", teacherId);
                string normalized = NormalizeKey(recoveryKey);
                return stored != null && !(stored is DBNull) && normalized.Length > 0 &&
                       PasswordSecurity.Verify(normalized, Convert.ToString(stored, CultureInfo.InvariantCulture));
            });
    }

    /// <summary>B. Fallback: e-mail + the school's teacher access code + new password. Also issues a new key.</summary>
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
                // The proof is always checked, so an unknown e-mail looks exactly like a wrong key or code.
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
                string key = StoreNewKey(connection, tx, teacherId);
                tx.Commit();
                failedAttempts = 0;
                return new RecoveryResult { Success = true, NewRecoveryKey = key };
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[RECOVERY] Password reset failed: " + exception.Message);
            return Fail("The password could not be changed. Nothing was modified. Try again.");
        }
    }

    // ---------------- Helpers ----------------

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

    private static string StoreNewKey(SqliteConnection connection, SqliteTransaction tx, int teacherId)
    {
        string key = NewKey();
        using (SqliteCommand upsert = connection.CreateCommand())
        {
            upsert.Transaction = tx;
            upsert.CommandText = @"INSERT INTO CleRecuperation(idEnseignant, cleHash, dateCreation) VALUES(@id, @hash, @date)
                ON CONFLICT(idEnseignant) DO UPDATE SET cleHash=excluded.cleHash, dateCreation=excluded.dateCreation;";
            upsert.Parameters.AddWithValue("@id", teacherId);
            upsert.Parameters.AddWithValue("@hash", PasswordSecurity.Hash(NormalizeKey(key)));
            upsert.Parameters.AddWithValue("@date", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            upsert.ExecuteNonQuery();
        }
        return key;
    }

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

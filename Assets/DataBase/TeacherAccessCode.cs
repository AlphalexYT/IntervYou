using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Teacher access code required to create a teacher account, so that students cannot sign up in the teacher space.
/// The code is set by the school (menu "Interv_You > Teacher access code" in the Unity editor) before building the app.
/// Only a PBKDF2 hash is stored, in StreamingAssets/teacher_access.json; the code itself is never written anywhere.
/// Without that file, teacher sign-up is refused (existing teachers can still sign in).
/// Repeated wrong codes lock sign-up for a short time.
/// </summary>
public static class TeacherAccessCode
{
    public const string FileName = "teacher_access.json";
    public const int MinimumLength = 8;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromSeconds(60);

    public enum Result { Valid, Invalid, NotConfigured, Locked }

    [Serializable]
    private sealed class ConfigFile
    {
        public string codeHash;
    }

    // Replaceable clock for tests.
    internal static Func<DateTime> UtcNow = () => DateTime.UtcNow;

    private static int failedAttempts;
    private static DateTime lockedUntilUtc = DateTime.MinValue;

    public static string FilePath => Path.Combine(Application.streamingAssetsPath, FileName);

    public static bool IsConfigured => !string.IsNullOrEmpty(ReadHash());

    /// <summary>Seconds left before sign-up is possible again (0 when not locked).</summary>
    public static int LockSecondsLeft
    {
        get
        {
            double seconds = (lockedUntilUtc - UtcNow()).TotalSeconds;
            return seconds > 0 ? (int)Math.Ceiling(seconds) : 0;
        }
    }

    public static Result Verify(string code)
    {
        if (LockSecondsLeft > 0)
            return Result.Locked;

        string hash = ReadHash();
        if (string.IsNullOrEmpty(hash))
            return Result.NotConfigured;

        if (!string.IsNullOrWhiteSpace(code) && PasswordSecurity.Verify(Normalize(code), hash))
        {
            failedAttempts = 0;
            return Result.Valid;
        }

        failedAttempts++;
        if (failedAttempts >= MaxFailedAttempts)
        {
            failedAttempts = 0;
            lockedUntilUtc = UtcNow() + LockDuration;
            return Result.Locked;
        }
        return Result.Invalid;
    }

    /// <summary>Content of teacher_access.json for a new code (used by the editor menu). Returns null when the code is too short.</summary>
    public static string CreateConfigJson(string code, out string error)
    {
        string normalized = Normalize(code);
        if (normalized.Length < MinimumLength)
        {
            error = "The access code must have at least " + MinimumLength + " characters.";
            return null;
        }
        error = null;
        return JsonUtility.ToJson(new ConfigFile { codeHash = PasswordSecurity.Hash(normalized) }, true);
    }

    // Spaces around the code and letter case are ignored, so the code is easy to type.
    private static string Normalize(string code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    private static string ReadHash()
    {
        try
        {
            string path = FilePath;
            if (!File.Exists(path))
                return null;
            ConfigFile config = JsonUtility.FromJson<ConfigFile>(File.ReadAllText(path));
            return config != null && !string.IsNullOrWhiteSpace(config.codeHash) ? config.codeHash.Trim() : null;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[TEACHER ACCESS] The access code file could not be read: " + exception.Message);
            return null;
        }
    }

    // For tests only: forget failed attempts and lock.
    internal static void ResetAttempts()
    {
        failedAttempts = 0;
        lockedUntilUtc = DateTime.MinValue;
    }
}

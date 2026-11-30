using System;
using System.IO;
using UnityEngine;

// Code given by the school to its teachers, needed to create a teacher account (so students can't).
// It is set in the Unity editor (menu "Interv_You > Teacher access code"); only its hash is saved,
// in StreamingAssets/teacher_access.json. After 5 wrong codes, the code is refused for 60 seconds.
public static class TeacherAccessCode
{
    public enum Result { Valid, Invalid, NotConfigured, Locked }

    [Serializable] private class ConfigFile { public string codeHash; }

    public const string FileName = "teacher_access.json";
    public const int MinimumLength = 8;
    public static string FilePath => Path.Combine(Application.streamingAssetsPath, FileName);

    private static int failures;
    private static DateTime lockedUntil = DateTime.MinValue;

    public static bool IsConfigured => ReadHash() != null;

    public static Result Verify(string code)
    {
        if (DateTime.Now < lockedUntil)
            return Result.Locked;
        string hash = ReadHash();
        if (hash == null)
            return Result.NotConfigured;
        if (PasswordSecurity.Verify(Normalize(code), hash))
        {
            failures = 0;
            return Result.Valid;
        }

        failures++;
        if (failures < 5)
            return Result.Invalid;
        failures = 0;
        lockedUntil = DateTime.Now.AddSeconds(60);
        return Result.Locked;
    }

    // Content of teacher_access.json for a new code (editor menu). Null when the code is too short.
    public static string CreateConfigJson(string code, out string error)
    {
        error = Normalize(code).Length < MinimumLength ? "The access code must have at least " + MinimumLength + " characters." : null;
        return error != null ? null : JsonUtility.ToJson(new ConfigFile { codeHash = PasswordSecurity.Hash(Normalize(code)) }, true);
    }

    // Spaces around the code and letter case don't matter.
    private static string Normalize(string code) => (code ?? "").Trim().ToUpperInvariant();

    private static string ReadHash()
    {
        if (!File.Exists(FilePath))
            return null;
        string hash = JsonUtility.FromJson<ConfigFile>(File.ReadAllText(FilePath)).codeHash;
        return string.IsNullOrWhiteSpace(hash) ? null : hash;
    }
}

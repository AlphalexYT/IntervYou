using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only window (menu "Interv_You > Teacher access code") to set the code teachers must enter to create an account.
/// Only a PBKDF2 hash is written to StreamingAssets/teacher_access.json, which ships with the build.
/// Share the code itself with teachers privately (never with students).
/// </summary>
public class TeacherAccessCodeWindow : EditorWindow
{
    private string code = string.Empty;
    private string confirm = string.Empty;
    private string message;
    private MessageType messageType = MessageType.Info;

    [MenuItem("Interv_You/Teacher access code")]
    private static void Open()
    {
        TeacherAccessCodeWindow window = GetWindow<TeacherAccessCodeWindow>(true, "Teacher access code");
        window.minSize = new Vector2(420, 230);
    }

    private void OnGUI()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Teachers need this code to create an account in the teacher space.", EditorStyles.wordWrappedLabel);
        EditorGUILayout.LabelField(TeacherAccessCode.IsConfigured
            ? "Status: a code is set (" + TeacherAccessCode.FileName + ")."
            : "Status: no code set. Teacher sign-up is blocked until you set one.", EditorStyles.boldLabel);
        EditorGUILayout.Space();
        code = EditorGUILayout.PasswordField("New code", code);
        confirm = EditorGUILayout.PasswordField("Confirm code", confirm);
        EditorGUILayout.LabelField("At least " + TeacherAccessCode.MinimumLength + " characters. Letter case and surrounding spaces are ignored.", EditorStyles.miniLabel);
        EditorGUILayout.Space();

        if (GUILayout.Button("Save code"))
            Save();
        if (!string.IsNullOrEmpty(message))
            EditorGUILayout.HelpBox(message, messageType);
    }

    private void Save()
    {
        if ((code ?? string.Empty).Trim().ToUpperInvariant() != (confirm ?? string.Empty).Trim().ToUpperInvariant())
        {
            message = "The two codes are different.";
            messageType = MessageType.Error;
            return;
        }

        string json = TeacherAccessCode.CreateConfigJson(code, out string error);
        if (json == null)
        {
            message = error;
            messageType = MessageType.Error;
            return;
        }

        Directory.CreateDirectory(Application.streamingAssetsPath);
        File.WriteAllText(TeacherAccessCode.FilePath, json);
        AssetDatabase.Refresh();
        code = string.Empty;
        confirm = string.Empty;
        message = "Code saved. Rebuild the app so the new code is included, and give it to teachers privately.";
        messageType = MessageType.Info;
    }
}

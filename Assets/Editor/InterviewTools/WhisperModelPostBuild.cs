using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// After a Windows build: joins the Whisper decoder pieces (.part1, .part2...) into one file inside the build.
// In Git the decoder is split because GitHub refuses files over 100 MB. Without this step, the app joins the
// pieces at first use into each Windows profile (~150 MB per student on a shared lab PC).
// SherpaSpeechRecognizer already uses the whole file when it exists, so the app code doesn't change.
public class WhisperModelPostBuild : IPostprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        BuildTarget target = report.summary.platform;
        if (target != BuildTarget.StandaloneWindows64 && target != BuildTarget.StandaloneWindows)
            return;

        string exe = report.summary.outputPath;
        string modelDir = Path.Combine(Path.GetDirectoryName(exe), Path.GetFileNameWithoutExtension(exe) + "_Data",
            "StreamingAssets", "SherpaOnnx", "stt-models");
        if (!Directory.Exists(modelDir))
            return;

        foreach (string firstPart in Directory.GetFiles(modelDir, "*.part1", SearchOption.AllDirectories))
            Join(firstPart.Substring(0, firstPart.Length - ".part1".Length));
    }

    private static void Join(string whole)
    {
        var parts = new List<string>();
        for (int i = 1; File.Exists(whole + ".part" + i); i++)
            parts.Add(whole + ".part" + i);

        string tmp = whole + ".tmp";
        using (FileStream output = File.Create(tmp))
            foreach (string part in parts)
                using (FileStream input = File.OpenRead(part))
                    input.CopyTo(output);

        if (File.Exists(whole))
            File.Delete(whole);
        File.Move(tmp, whole);
        foreach (string part in parts)
            File.Delete(part);

        Debug.Log("[Build] Whisper model joined (" + parts.Count + " pieces): " + whole);
    }
}

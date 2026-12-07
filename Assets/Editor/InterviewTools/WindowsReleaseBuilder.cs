using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Menu Interv_You > Build Windows + installer:
//  1. builds the game in Build/Windows/Interv_You.exe (scenes of the Build Profiles, version of Player Settings);
//  2. compiles Installer/IntervYou.iss with Inno Setup 6 -> Installer/Output/IntervYou_Setup_<version>.exe.
// That setup.exe is the file to attach to the GitHub release.
public static class WindowsReleaseBuilder
{
    private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

    [MenuItem("Interv_You/Build Windows + installer")]
    public static void BuildAll()
    {
        if (BuildGame())
            CompileInstaller();
    }

    [MenuItem("Interv_You/Build Windows (game only)")]
    public static void BuildGameOnly() => BuildGame();

    private static bool BuildGame()
    {
        string folder = Path.Combine(ProjectRoot, "Build", "Windows");
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);   // generated folder (ignored by Git): no old file left in the release

        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = Path.Combine(folder, "Interv_You.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            EditorUtility.DisplayDialog("Build failed", "The Windows build failed (" + report.summary.result + "). See the Console.", "OK");
            return false;
        }
        Debug.Log("[Build] Windows build ready: " + folder);
        return true;
    }

    private static void CompileInstaller()
    {
        string iscc = FindIscc();
        if (iscc == null)
        {
            EditorUtility.DisplayDialog("Inno Setup not found",
                "The game is built in Build/Windows, but Inno Setup 6 is not installed, so the setup.exe was not made.\n" +
                "Install it (winget install JRSoftware.InnoSetup) and choose this menu again.", "OK");
            return;
        }

        // Inno Setup can't read paths over 260 characters, and the project folder is deep: some model files of
        // the build go over. It reads the build through a short link (junction) in the temp folder instead.
        string buildFolder = Path.Combine(ProjectRoot, "Build", "Windows");
        string shortLink = Path.Combine(Path.GetTempPath(), "IntervYouBuild");
        RemoveLink(shortLink);
        if (!RunHidden("cmd.exe", "/c mklink /J \"" + shortLink + "\" \"" + buildFolder + "\"", out string linkOutput))
        {
            Debug.LogError("[Build] Could not create the short link for Inno Setup:\n" + linkOutput);
            EditorUtility.DisplayDialog("Installer failed", "Could not prepare the build folder for Inno Setup. See the Console.", "OK");
            return;
        }

        string script = Path.Combine(ProjectRoot, "Installer", "IntervYou.iss");
        var start = new ProcessStartInfo(iscc, "/Q /DAppVersion=" + PlayerSettings.bundleVersion +
                                               " \"/DBuildDir=" + shortLink + "\" \"" + script + "\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        EditorUtility.DisplayProgressBar("Interv_You", "Compiling the installer (a few minutes)...", 0.5f);
        try
        {
            using (Process process = Process.Start(start))
            {
                string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    Debug.LogError("[Build] Inno Setup failed:\n" + output);
                    EditorUtility.DisplayDialog("Installer failed", "Inno Setup could not compile the installer. See the Console.", "OK");
                    return;
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            RemoveLink(shortLink);
        }

        string setup = Path.Combine(ProjectRoot, "Installer", "Output", "IntervYou_Setup_" + PlayerSettings.bundleVersion + ".exe");
        Debug.Log("[Build] Installer ready: " + setup);
        EditorUtility.RevealInFinder(setup);
    }

    // Removes only the link itself, never the build folder it points to.
    private static void RemoveLink(string link)
    {
        if (Directory.Exists(link))
            RunHidden("cmd.exe", "/c rmdir \"" + link + "\"", out _);
    }

    private static bool RunHidden(string file, string arguments, out string output)
    {
        var start = new ProcessStartInfo(file, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using (Process process = Process.Start(start))
        {
            output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0;
        }
    }

    private static string FindIscc()
    {
        string[] candidates =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Inno Setup 6", "ISCC.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Inno Setup 6", "ISCC.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Inno Setup 6", "ISCC.exe")
        };
        return candidates.FirstOrDefault(File.Exists);
    }
}

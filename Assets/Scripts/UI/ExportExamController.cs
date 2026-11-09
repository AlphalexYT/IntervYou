using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using SFB;

public class ExportExamController : MonoBehaviour
{
    private VisualElement exportLevelsGrid;
    private VisualElement rootVisualElement;
    private LevelService levelService;
    private ExportExamService exportExamService;

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        levelService = new LevelService();
        exportExamService = new ExportExamService();
        exportLevelsGrid = root.Q<VisualElement>("export-levels-grid");

        if (exportLevelsGrid == null)
            Debug.LogError("[EXPORT UI] UXML element 'export-levels-grid' was not found.");
    }

    public void LoadExportLevels()
    {
        if (exportLevelsGrid == null || levelService == null)
            return;

        exportLevelsGrid.Clear();
        List<S_Niveau> levels = levelService.GetLevels();

        if (levels.Count == 0)
        {
            exportLevelsGrid.Add(UIEmptyStateFactory.Create(
                "No levels to export",
                "Create or import a level before preparing an exam package."));
            return;
        }

        foreach (S_Niveau level in levels)
        {
            VisualElement card = new VisualElement();
            card.AddToClassList("export-card");

            VisualElement textSection = new VisualElement();
            textSection.AddToClassList("export-card-text-section");

            Label title = new Label(level.Nom);
            title.AddToClassList("export-card-title");
            textSection.Add(title);

            Label subtitle = new Label(
                "Subject configuration package ready for Microsoft Teams.");
            subtitle.AddToClassList("export-card-desc");
            textSection.Add(subtitle);
            card.Add(textSection);

            // Result of the last export of this level (hidden until the teacher exports).
            VisualElement status = new VisualElement { name = "export-status-" + level.IdNiveau };
            status.AddToClassList("export-status");
            status.style.display = DisplayStyle.None;
            textSection.Add(status);

            Button exportButton = new Button { text = "📦 Export (.zip)" };
            exportButton.AddToClassList("export-card-btn");
            exportButton.clicked += () => LaunchFileBrowserExport(level, exportButton, status);
            card.Add(exportButton);

            exportLevelsGrid.Add(card);
        }
    }

    private void LaunchFileBrowserExport(S_Niveau level, Button exportButton, VisualElement status)
    {
        if (level == null || exportExamService == null || exportButton == null)
            return;

        exportButton.SetEnabled(false);
        exportButton.EnableInClassList("is-loading", true);
        string originalText = exportButton.text;
        exportButton.text = "Preparing...";

        try
        {
            string safeName = level.Nom.Replace(" ", "_");
            string downloadsPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads");

            string destinationFile = StandaloneFileBrowser.SaveFilePanel(
                "Save exam package",
                downloadsPath,
                $"Exam_Subject_{safeName}",
                "zip");

            if (string.IsNullOrWhiteSpace(destinationFile))
            {
                Debug.Log("[EXPORT] Export cancelled by the teacher.");
                return;
            }

            if (!destinationFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                destinationFile += ".zip";
            exportButton.text = "Exporting...";
            bool success = exportExamService.ExportLevelToZip(level, destinationFile);
            if (success && File.Exists(destinationFile))
            {
                Debug.Log($"[EXPORT] Exam package saved to {destinationFile}");
                ShowStatus(status, true, "Exam package saved: " + Path.GetFileName(destinationFile) +
                    "\nShare this file with the students of " + level.Nom + " (Teams assignment).", destinationFile);
            }
            else
            {
                Debug.LogError("[EXPORT] Failed to create the exam package.");
                ShowStatus(status, false, "The exam package could not be created. Choose a folder you can write to (for example Downloads) and try again.", null);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError($"[EXPORT] Export failed: {exception.Message}");
            ShowStatus(status, false, "The exam package could not be created: " + exception.Message, null);
        }
        finally
        {
            if (exportButton != null)
            {
                exportButton.text = originalText;
                exportButton.SetEnabled(true);
                exportButton.EnableInClassList("is-loading", false);
            }
        }
    }
    private static void ShowStatus(VisualElement status, bool success, string message, string filePath)
    {
        if (status == null)
            return;
        status.Clear();
        status.EnableInClassList("export-status--ok", success);
        status.EnableInClassList("export-status--error", !success);
        Label text = new Label(message);
        text.AddToClassList("export-status-text");
        status.Add(text);
        if (success && !string.IsNullOrEmpty(filePath))
        {
            Button show = new Button(() => ShowInFolder(filePath)) { text = "Show in folder" };
            show.AddToClassList("export-status-open");
            status.Add(show);
        }
        status.style.display = DisplayStyle.Flex;
    }

    private static void ShowInFolder(string filePath)
    {
        try
        {
            if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + filePath.Replace('/', '\\') + "\"");
            else
                Application.OpenURL("file://" + Path.GetDirectoryName(filePath));
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[EXPORT] Could not open the folder: " + exception.Message);
        }
    }
}

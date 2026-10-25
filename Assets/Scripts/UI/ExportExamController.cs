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

            Button exportButton = new Button { text = "📦 Export (.zip)" };
            exportButton.AddToClassList("export-card-btn");
            exportButton.clicked += () => LaunchFileBrowserExport(level, exportButton);
            card.Add(exportButton);

            exportLevelsGrid.Add(card);
        }
    }

    private void LaunchFileBrowserExport(S_Niveau level, Button exportButton)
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

            exportButton.text = "Exporting...";
            bool success = exportExamService.ExportLevelToZip(level, destinationFile);
            if (success)
                Debug.Log($"[EXPORT] Exam package saved to {destinationFile}");
            else
                Debug.LogError("[EXPORT] Failed to create the exam package.");
        }
        catch (Exception exception)
        {
            Debug.LogError($"[EXPORT] Export failed: {exception.Message}");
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
}

using System;
using System.IO;
using SFB;
using UnityEngine;
using UnityEngine.UIElements;

// "Export an exam" page: one card per level, the button saves the level as a .zip for the students.
public class ExportExamController : MonoBehaviour
{
    private VisualElement grid;
    private readonly LevelService levelService = new LevelService();
    private readonly ExportExamService exportService = new ExportExamService();

    public void Initialize(VisualElement root)
    {
        grid = root.Q("export-levels-grid");
    }

    public void LoadExportLevels()
    {
        grid.Clear();
        foreach (S_Niveau level in levelService.GetLevels())
        {
            VisualElement card = UI.Box("export-card");
            VisualElement text = UI.Box("export-card-text-section");
            text.Add(UI.Label(level.Nom, "export-card-title"));
            text.Add(UI.Label("Exam package to give to your students on Microsoft Teams.", "export-card-desc"));
            Label status = UI.Label("", "export-status-text");
            UI.Show(status, false);
            text.Add(status);
            card.Add(text);
            card.Add(UI.Button("📦 Export (.zip)", () => Export(level, status), "export-card-btn"));
            grid.Add(card);
        }
    }

    private void Export(S_Niveau level, Label status)
    {
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string path = StandaloneFileBrowser.SaveFilePanel("Save exam package", downloads, "Exam_Subject_" + level.Nom.Replace(" ", "_"), "zip");
        if (string.IsNullOrWhiteSpace(path))
            return; // cancelled

        try
        {
            exportService.ExportLevelToZip(level, path);
            status.text = "Saved: " + path + "\nShare this file with the students of " + level.Nom + ".";
            status.EnableInClassList("status-error", false);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            status.text = "The exam package could not be created. Choose a folder you can write to (for example Downloads).";
            status.EnableInClassList("status-error", true);
        }
        UI.Show(status, true);
    }
}

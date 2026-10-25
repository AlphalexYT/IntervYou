using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using SFB;

public class ImportSubmissionsController : MonoBehaviour
{
    private Button browseFolderBtn;
    private Button bulkImportBtn;
    private Label selectedFolderLabel;
    private Label detectedCountLabel;
    private Label importStatusLabel;
    private VisualElement rootVisualElement;

    private EvaluationService evaluationService;
    private Task<int> pendingImportTask;
    private string selectedFolder;
    private readonly List<string> selectedZipFiles = new List<string>();
    private string defaultImportButtonText;
    private bool isImporting;

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;

        rootVisualElement = root;
        evaluationService = new EvaluationService();

        browseFolderBtn = root.Q<Button>("browse-folder-button");
        bulkImportBtn = root.Q<Button>("bulk-import-button");
        selectedFolderLabel = root.Q<Label>("selected-folder-label");
        detectedCountLabel = root.Q<Label>("detected-count-label");
        importStatusLabel = root.Q<Label>("import-status-label");
        defaultImportButtonText = bulkImportBtn != null ? bulkImportBtn.text : "Import submissions";

        if (browseFolderBtn != null)
        {
            browseFolderBtn.clicked -= HandleBrowseFolder;
            browseFolderBtn.clicked += HandleBrowseFolder;
        }
        if (bulkImportBtn != null)
        {
            bulkImportBtn.clicked -= HandleBulkImport;
            bulkImportBtn.clicked += HandleBulkImport;
        }

        ResetInterface();
    }

    private void HandleBrowseFolder()
    {
        if (isImporting)
            return;

        try
        {
            string defaultPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads");
            if (!Directory.Exists(defaultPath))
                defaultPath = string.Empty;

            string[] paths = StandaloneFileBrowser.OpenFolderPanel(
                "Select the Teams assignment folder",
                defaultPath,
                false);

            if (paths == null || paths.Length == 0 || string.IsNullOrWhiteSpace(paths[0]))
            {
                if (importStatusLabel != null)
                    SetImportStatus("Folder selection cancelled.");
                return;
            }

            selectedFolder = paths[0];
            if (selectedFolderLabel != null)
                selectedFolderLabel.text = $"Selected folder: {selectedFolder}";

            selectedZipFiles.Clear();
            selectedZipFiles.AddRange(
                Directory.GetFiles(selectedFolder, "*.zip", SearchOption.TopDirectoryOnly));

            if (detectedCountLabel != null)
                detectedCountLabel.text = $"{selectedZipFiles.Count} ZIP files detected.";
            SetImportStatus(selectedZipFiles.Count > 0
                ? "Scan complete. Submissions are ready to import."
                : "No ZIP files were found in this folder.",
                selectedZipFiles.Count > 0 ? "status-success" : null);

            if (bulkImportBtn != null)
            {
                bulkImportBtn.style.display = selectedZipFiles.Count > 0
                    ? DisplayStyle.Flex
                    : DisplayStyle.None;
                bulkImportBtn.SetEnabled(selectedZipFiles.Count > 0);
                bulkImportBtn.text = defaultImportButtonText;
            }
        }
        catch (Exception exception)
        {
            Debug.LogError($"[IMPORT] Could not scan the selected folder: {exception.Message}");
            SetImportStatus("Could not read the selected folder.", "status-error");
            selectedZipFiles.Clear();
            if (bulkImportBtn != null)
                bulkImportBtn.style.display = DisplayStyle.None;
        }
    }

    private void HandleBulkImport()
    {
        if (isImporting || evaluationService == null ||
            selectedZipFiles.Count == 0 || string.IsNullOrWhiteSpace(selectedFolder))
            return;

        isImporting = true;
        SetImportBusy(true);
        SetImportStatus(
            $"Import in progress. Processing {selectedZipFiles.Count} ZIP file(s). Please wait...",
            "status-loading");

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0) { isImporting = false; SetImportBusy(false); SetImportStatus("Sign in again before importing submissions.", "status-error"); return; }
        string[] filesToImport = selectedZipFiles.ToArray();
        try
        {
            pendingImportTask = Task.Run(() => evaluationService.ImportStudentZips(filesToImport, teacherId));
        }
        catch (Exception exception)
        {
            Debug.LogError($"[IMPORT] Could not start the import: {exception.Message}");
            isImporting = false;
            SetImportBusy(false);
            SetImportStatus("The import could not be started.", "status-error");
        }
    }

    private void Update()
    {
        if (pendingImportTask == null || !pendingImportTask.IsCompleted)
            return;

        Task<int> completedTask = pendingImportTask;
        pendingImportTask = null;
        CompleteImport(completedTask);
    }

    private void CompleteImport(Task<int> importTask)
    {
        if (this == null || rootVisualElement == null || rootVisualElement.panel == null)
            return;

        isImporting = false;
        SetImportBusy(false);

        if (importTask.IsFaulted)
        {
            Exception exception = importTask.Exception != null
                ? importTask.Exception.GetBaseException()
                : new Exception("Unknown import error.");
            Debug.LogError($"[IMPORT] Import failed: {exception.Message}");
            SetImportStatus("Import failed. Check the application log and try again.", "status-error");
            return;
        }

        if (importTask.IsCanceled)
        {
            SetImportStatus("Import cancelled.");
            return;
        }

        CompleteImportResult(importTask.Result);
    }

    private void CompleteImportResult(int importedCount)
    {
        isImporting = false;
        SetImportBusy(false);
        SetImportStatus(
            $"Import complete. {importedCount} submission(s) added.",
            "status-success");
        if (bulkImportBtn != null)
            bulkImportBtn.style.display = DisplayStyle.None;
    }

    private void SetImportBusy(bool busy)
    {
        if (browseFolderBtn != null)
            browseFolderBtn.SetEnabled(!busy);
        if (bulkImportBtn != null)
        {
            bulkImportBtn.SetEnabled(!busy);
            bulkImportBtn.text = busy ? "Importing..." : defaultImportButtonText;
            bulkImportBtn.EnableInClassList("is-loading", busy);
        }
    }

    private void SetImportStatus(string message, string stateClass = null)
    {
        if (importStatusLabel == null)
            return;

        importStatusLabel.text = message ?? string.Empty;
        importStatusLabel.EnableInClassList("status-loading", stateClass == "status-loading");
        importStatusLabel.EnableInClassList("status-success", stateClass == "status-success");
        importStatusLabel.EnableInClassList("status-error", stateClass == "status-error");
    }

    private void ResetInterface()
    {
        selectedFolder = string.Empty;
        selectedZipFiles.Clear();
        if (selectedFolderLabel != null)
            selectedFolderLabel.text = "No folder selected";
        if (detectedCountLabel != null)
            detectedCountLabel.text = "0 ZIP files detected.";
        SetImportStatus("Choose a folder to scan for ZIP files.");
        if (bulkImportBtn != null)
        {
            bulkImportBtn.style.display = DisplayStyle.None;
            bulkImportBtn.SetEnabled(false);
        }
    }
}

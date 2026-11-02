using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using SFB;

public class ImportSubmissionsController : MonoBehaviour
{
    private sealed class DuplicateConfirmationRequest
    {
        public DuplicateSubmissionInfo Info;
        public readonly TaskCompletionSource<bool> Completion = new TaskCompletionSource<bool>();
    }

    private Button browseFolderBtn;
    private VisualElement uploadDropzone;
    private Button bulkImportBtn;
    private Label selectedFolderLabel;
    private Label detectedCountLabel;
    private Label importStatusLabel;
    private VisualElement rootVisualElement;
    private VisualElement overlayContainer;
    private VisualElement loginContainer;
    private VisualElement dashboardView;

    private EvaluationService evaluationService;
    private Task<ImportBatchResult> pendingImportTask;
    private readonly ConcurrentQueue<DuplicateConfirmationRequest> duplicateConfirmationQueue =
        new ConcurrentQueue<DuplicateConfirmationRequest>();
    private DuplicateConfirmationRequest activeDuplicateConfirmation;
    private string selectedFolder;
    private readonly List<string> selectedZipFiles = new List<string>();
    private string defaultImportButtonText;
    private bool isImporting;
    private bool isSelectingFolder;
    private volatile bool canPresentDuplicateConfirmation;
    private DisplayStyle previousLoginDisplay;
    private DisplayStyle previousDashboardDisplay;

    private void OnEnable()
    {
        canPresentDuplicateConfirmation = overlayContainer != null;
        RegisterCallbacks();
    }

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root)
            return;

        UnregisterCallbacks();
        rootVisualElement = root;
        evaluationService = new EvaluationService();
        overlayContainer = root.Q<VisualElement>("overlay-container");
        loginContainer = root.Q<VisualElement>("login-container");
        dashboardView = root.Q<VisualElement>("dashboard-view");
        canPresentDuplicateConfirmation = overlayContainer != null;

        uploadDropzone = root.Q<VisualElement>("upload-box");
        browseFolderBtn = root.Q<Button>("browse-folder-button");
        bulkImportBtn = root.Q<Button>("bulk-import-button");
        selectedFolderLabel = root.Q<Label>("selected-folder-label");
        detectedCountLabel = root.Q<Label>("detected-count-label");
        importStatusLabel = root.Q<Label>("import-status-label");
        defaultImportButtonText = bulkImportBtn != null ? bulkImportBtn.text : "Import submissions";

        RegisterCallbacks();


        ResetInterface();
    }

    private void OnDisable()
    {
        canPresentDuplicateConfirmation = false;
        UnregisterCallbacks();
        CancelDuplicateConfirmations();
    }

    private void RegisterCallbacks()
    {
        // Make registration safe if Unity invokes OnEnable and Initialize in close succession.
        UnregisterCallbacks();

        if (bulkImportBtn != null)
            bulkImportBtn.clicked += HandleBulkImport;

        if (uploadDropzone == null)
            return;

        // The drop zone is the single click route for folder selection. Register in trickle-down
        // so the event is handled once even when a child button stops bubbling.
        uploadDropzone.RegisterCallback<ClickEvent>(HandleDropzoneClick, TrickleDown.TrickleDown);
        uploadDropzone.RegisterCallback<DragEnterEvent>(HandleDropzoneDragEnter);
        uploadDropzone.RegisterCallback<DragLeaveEvent>(HandleDropzoneDragLeave);
        uploadDropzone.RegisterCallback<DragPerformEvent>(HandleDropzoneDragPerform);
    }
    private void UnregisterCallbacks()
    {
        if (bulkImportBtn != null)
            bulkImportBtn.clicked -= HandleBulkImport;

        if (uploadDropzone == null)
            return;

        uploadDropzone.UnregisterCallback<ClickEvent>(HandleDropzoneClick, TrickleDown.TrickleDown);
        uploadDropzone.UnregisterCallback<DragEnterEvent>(HandleDropzoneDragEnter);
        uploadDropzone.UnregisterCallback<DragLeaveEvent>(HandleDropzoneDragLeave);
        uploadDropzone.UnregisterCallback<DragPerformEvent>(HandleDropzoneDragPerform);
    }
    private void HandleDropzoneClick(ClickEvent evt)
    {
        VisualElement target = evt.target as VisualElement;
        if (target == null || IsWithin(target, bulkImportBtn))
            return;

        HandleBrowseFolder();
    }
    private static bool IsWithin(VisualElement target, VisualElement ancestor)
    {
        if (ancestor == null)
            return false;

        for (VisualElement current = target; current != null; current = current.parent)
        {
            if (current == ancestor)
                return true;
        }

        return false;
    }

    private void HandleDropzoneDragEnter(DragEnterEvent evt)
    {
        if (uploadDropzone != null)
            uploadDropzone.AddToClassList("drag-over");
    }

    private void HandleDropzoneDragLeave(DragLeaveEvent evt)
    {
        if (uploadDropzone != null)
            uploadDropzone.RemoveFromClassList("drag-over");
    }

    private void HandleDropzoneDragPerform(DragPerformEvent evt)
    {
        if (uploadDropzone != null)
            uploadDropzone.RemoveFromClassList("drag-over");
    }

    private void HandleBrowseFolder()
    {
        if (isImporting || isSelectingFolder)
            return;

        isSelectingFolder = true;
        if (browseFolderBtn != null)
            browseFolderBtn.SetEnabled(false);

        try
        {
            string defaultPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads");
            if (!Directory.Exists(defaultPath))
                defaultPath = string.Empty;

            Debug.Log("[IMPORT UI] Opening the folder picker.");
            string[] paths = StandaloneFileBrowser.OpenFolderPanel(
                "Select the Teams assignment folder",
                defaultPath,
                false);

            if (paths == null || paths.Length == 0 || string.IsNullOrWhiteSpace(paths[0]))
            {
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
            Debug.LogError("Detailed Import Exception: " + exception.ToString());
            SetImportStatus("Could not read the selected folder: " + exception.Message, "status-error");
            selectedZipFiles.Clear();
            if (bulkImportBtn != null)
                bulkImportBtn.style.display = DisplayStyle.None;
        }
        finally
        {
            isSelectingFolder = false;
            if (browseFolderBtn != null)
                browseFolderBtn.SetEnabled(!isImporting);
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
            $"Import in progress. Reading submissions and registering new students ({selectedZipFiles.Count} ZIP file(s))...",
            "status-loading");

        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0) { isImporting = false; SetImportBusy(false); SetImportStatus("Sign in again before importing submissions.", "status-error"); return; }
        string[] filesToImport = selectedZipFiles.ToArray();
        try
        {
            pendingImportTask = Task.Run(() =>
                evaluationService.ImportStudentZips(filesToImport, teacherId, RequestDuplicateConfirmation));
        }
        catch (Exception exception)
        {
            Debug.LogError("Detailed Import Exception: " + exception.ToString());
            isImporting = false;
            SetImportBusy(false);
            SetImportStatus("The import could not be started: " + exception.Message, "status-error");
        }
    }

    private void Update()
    {
        PresentNextDuplicateConfirmation();

        if (pendingImportTask == null || !pendingImportTask.IsCompleted)
            return;

        Task<ImportBatchResult> completedTask = pendingImportTask;
        pendingImportTask = null;
        CompleteImport(completedTask);
    }

    private bool RequestDuplicateConfirmation(DuplicateSubmissionInfo info)
    {
        if (!canPresentDuplicateConfirmation)
            throw new InvalidOperationException("The global overlay container is unavailable for duplicate confirmation.");

        DuplicateConfirmationRequest request = new DuplicateConfirmationRequest { Info = info };
        duplicateConfirmationQueue.Enqueue(request);
        if (!canPresentDuplicateConfirmation)
            request.Completion.TrySetResult(false);

        return request.Completion.Task.GetAwaiter().GetResult();
    }

    private void PresentNextDuplicateConfirmation()
    {
        if (activeDuplicateConfirmation != null)
            return;

        DuplicateConfirmationRequest request;
        while (duplicateConfirmationQueue.TryDequeue(out request))
        {
            if (request == null || request.Completion.Task.IsCompleted)
                continue;

            if (overlayContainer == null)
            {
                request.Completion.TrySetException(
                    new InvalidOperationException("The global overlay container is missing from MainLayout."));
                continue;
            }

            activeDuplicateConfirmation = request;
            ShowDuplicateConfirmation(request);
            return;
        }
    }

    private void ShowDuplicateConfirmation(DuplicateConfirmationRequest request)
    {
        ModalWindowFactory.CloseActive();
        previousLoginDisplay = loginContainer != null ? loginContainer.resolvedStyle.display : DisplayStyle.None;
        previousDashboardDisplay = dashboardView != null ? dashboardView.resolvedStyle.display : DisplayStyle.None;
        if (loginContainer != null)
            loginContainer.style.display = DisplayStyle.None;
        if (dashboardView != null)
            dashboardView.style.display = DisplayStyle.None;

        overlayContainer.Clear();
        overlayContainer.style.display = DisplayStyle.Flex;

        VisualElement backdrop = new VisualElement();
        backdrop.AddToClassList("modal-backdrop");
        backdrop.focusable = true;

        VisualElement modal = new VisualElement();
        modal.AddToClassList("modal-box");
        modal.AddToClassList("duplicate-confirmation-modal");
        backdrop.Add(modal);

        VisualElement header = new VisualElement();
        header.AddToClassList("modal-header");
        Label title = new Label("Duplicate Submission Detected");
        title.AddToClassList("modal-title");
        title.AddToClassList("duplicate-modal-title");
        header.Add(title);
        modal.Add(header);

        string studentName = string.IsNullOrWhiteSpace(request.Info.StudentName)
            ? "This student"
            : request.Info.StudentName;
        string levelName = string.IsNullOrWhiteSpace(request.Info.LevelName)
            ? "the selected proficiency level"
            : request.Info.LevelName;
        Label message = new Label(
            "A pending submission for " + studentName + " already exists in this proficiency level (" +
            levelName + "). Do you want to replace the existing file and overwrite its data?");
        message.AddToClassList("duplicate-modal-message");
        modal.Add(message);

        VisualElement footer = new VisualElement();
        footer.AddToClassList("modal-footer");
        footer.AddToClassList("duplicate-modal-footer");

        Button cancelButton = new Button { text = "Cancel" };
        cancelButton.AddToClassList("modal-btn");
        cancelButton.AddToClassList("btn-modal-cancel");
        cancelButton.AddToClassList("duplicate-modal-cancel");
        cancelButton.clicked += () => ResolveDuplicateConfirmation(false);

        Button replaceButton = new Button { text = "Replace File" };
        replaceButton.AddToClassList("modal-btn");
        replaceButton.AddToClassList("btn-modal-submit");
        replaceButton.AddToClassList("duplicate-modal-replace");
        replaceButton.clicked += () => ResolveDuplicateConfirmation(true);

        footer.Add(cancelButton);
        footer.Add(replaceButton);
        modal.Add(footer);
        overlayContainer.Add(backdrop);
        backdrop.Focus();
        cancelButton.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape)
                return;
            ResolveDuplicateConfirmation(false);
            evt.StopPropagation();
        });
        cancelButton.Focus();
    }

    private void ResolveDuplicateConfirmation(bool replace)
    {
        DuplicateConfirmationRequest request = activeDuplicateConfirmation;
        activeDuplicateConfirmation = null;

        if (overlayContainer != null)
        {
            overlayContainer.Clear();
            overlayContainer.style.display = DisplayStyle.None;
        }
        if (loginContainer != null)
            loginContainer.style.display = previousLoginDisplay;
        if (dashboardView != null)
            dashboardView.style.display = previousDashboardDisplay;

        if (request != null)
            request.Completion.TrySetResult(replace);
    }

    private void CancelDuplicateConfirmations()
    {
        if (activeDuplicateConfirmation != null)
            ResolveDuplicateConfirmation(false);

        DuplicateConfirmationRequest request;
        while (duplicateConfirmationQueue.TryDequeue(out request))
        {
            if (request != null)
                request.Completion.TrySetResult(false);
        }
    }

    private void CompleteImport(Task<ImportBatchResult> importTask)
    {
        isImporting = false;
        SetImportBusy(false);

        if (importTask.IsFaulted)
        {
            Exception exception = importTask.Exception ?? new Exception("Unknown import error.");
            Exception userFacingException = exception.GetBaseException();
            Debug.LogError("Detailed Import Exception: " + exception.ToString());
            SetImportStatus("Import failed: " + userFacingException.Message, "status-error");
            return;
        }

        if (importTask.IsCanceled)
        {
            SetImportStatus("Import cancelled.");
            return;
        }

        ImportBatchResult result = importTask.Result;
        if (result == null)
        {
            Exception exception = new InvalidOperationException("The import service returned no result.");
            Debug.LogError("Detailed Import Exception: " + exception.ToString());
            SetImportStatus("Import failed: no result was returned by the import service.", "status-error");
            return;
        }

        foreach (ImportFileIssue issue in result.Failures)
        {
            if (issue == null || issue.Exception == null)
                continue;
            Debug.LogError("Detailed Import Exception: " + issue.Exception.ToString() +
                Environment.NewLine + "ZIP: " + issue.FilePath);
        }

        foreach (ImportFileIssue warning in result.Warnings)
        {
            if (warning == null || warning.Exception == null)
                continue;
            Debug.LogWarning("[IMPORT CLEANUP WARNING] " + warning.Exception.ToString() +
                Environment.NewLine + "ZIP: " + warning.FilePath);
        }

        CompleteImportResult(result);
    }

    private void CompleteImportResult(ImportBatchResult result)
    {
        int failedCount = result.Failures.Count;
        if (failedCount == 0)
        {
            SetImportStatus("Import complete. " + result.ImportedCount + " of " + result.AttemptedCount +
                " submission(s) added. " + result.CreatedStudentsCount + " new student(s) registered; " +
                result.ReplacedSubmissionCount + " pending submission(s) replaced; " +
                result.SkippedDuplicateCount + " duplicate(s) skipped.", "status-success");
            if (bulkImportBtn != null)
                bulkImportBtn.style.display = DisplayStyle.None;
            return;
        }

        ImportFileIssue firstFailure = result.Failures[0];
        string fileName = string.IsNullOrWhiteSpace(firstFailure.FilePath)
            ? "A ZIP file"
            : Path.GetFileName(firstFailure.FilePath);
        string error = firstFailure.Exception != null ? firstFailure.Exception.Message : "Unknown error.";
        string message = result.ImportedCount > 0
            ? "Imported " + result.ImportedCount + " of " + result.AttemptedCount + " ZIP files. " + failedCount +
              " failed; " + result.CreatedStudentsCount + " new student(s) registered; " +
              result.ReplacedSubmissionCount + " replaced; " + result.SkippedDuplicateCount +
              " duplicate(s) skipped. " + fileName + ": " + error
            : "Import failed for all " + result.AttemptedCount + " ZIP file(s). " +
              result.SkippedDuplicateCount + " duplicate(s) skipped. " + fileName + ": " + error;
        SetImportStatus(message, "status-error");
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

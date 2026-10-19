using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
// Utilisation de la bibliothèque StandaloneFileBrowser que tu viens d'installer !
using SFB;

public class ImportSubmissionsController : MonoBehaviour
{
    private Button browseFolderBtn;
    private Button bulkImportBtn;
    private Label selectedFolderLabel;
    private Label detectedCountLabel;
    private Label importStatusLabel;

    private EvaluationService evaluationService;

    // Structure de stockage de ton flux séquentiel
    private string selectedFolder;
    private List<string> selectedZipFiles = new List<string>();

    public void Initialize(VisualElement root)
    {
        evaluationService = new EvaluationService();

        // Liaison rigoureuse avec ton UXML
        browseFolderBtn = root.Q<Button>("browse-folder-button");
        bulkImportBtn = root.Q<Button>("bulk-import-button");
        selectedFolderLabel = root.Q<Label>("selected-folder-label");
        detectedCountLabel = root.Q<Label>("detected-count-label");
        importStatusLabel = root.Q<Label>("import-status-label");

        if (browseFolderBtn != null)
        {
            browseFolderBtn.clicked += HandleBrowseFolder;
            Debug.Log("[IMPORT SFB] Bouton 'Browse Folder' raccordé au clic.");
        }

        if (bulkImportBtn != null)
        {
            bulkImportBtn.clicked += HandleBulkImport;
        }

        ResetInterface();
    }

    // 📁 ÉTAPE 1 : Choisir un dossier & ÉTAPE 2 : Détecter automatiquement les *.zip
    private void HandleBrowseFolder()
    {
        Debug.Log("[IMPORT SFB] Clic détecté sur Browse Folder. Ouverture de l'explorateur multiplateforme...");
        if (importStatusLabel != null) importStatusLabel.text = "⏳ Opening File Explorer...";

        // Définir le dossier de départ (Téléchargements par défaut)
        string defaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (!Directory.Exists(defaultPath)) defaultPath = "";

        // Ouvre la boîte de dialogue native du système (Windows/Mac) pour choisir un DOSSIER
        // Paramètres : Titre, Répertoire de départ, Multi-sélection de dossiers (false)
        string[] paths = StandaloneFileBrowser.OpenFolderPanel("Select Teams Assignment Folder", defaultPath, false);

        // Si la prof a fermé la fenêtre ou cliqué sur Annuler
        if (paths == null || paths.Length == 0 || string.IsNullOrEmpty(paths[0]))
        {
            Debug.Log("[IMPORT SFB] Sélection annulée ou aucun dossier choisi.");
            if (importStatusLabel != null) importStatusLabel.text = "❌ Folder selection cancelled.";
            return;
        }

        // Stockage du dossier choisi
        selectedFolder = paths[0];
        Debug.Log($"[IMPORT SFB] Dossier sélectionné physiquement : {selectedFolder}");

        if (selectedFolderLabel != null)
        {
            selectedFolderLabel.text = $"Selected folder:\n{selectedFolder}";
        }

        // ÉTAPE 2 : Détecter automatiquement les ZIP à l'intérieur
        selectedZipFiles.Clear();
        try
        {
            if (Directory.Exists(selectedFolder))
            {
                string[] foundZips = Directory.GetFiles(selectedFolder, "*.zip", SearchOption.TopDirectoryOnly);
                selectedZipFiles.AddRange(foundZips);
                Debug.Log($"[IMPORT SFB] Scan réussi. Nombre de fichiers ZIP détectés : {selectedZipFiles.Count}");
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[IMPORT SFB] Erreur lors du scan automatique : {ex.Message}");
            if (importStatusLabel != null) importStatusLabel.text = "❌ Error reading folder contents.";
            return;
        }

        // ÉTAPE 3 : Afficher l'aperçu résumé à l'écran
        if (detectedCountLabel != null)
        {
            detectedCountLabel.text = $"{selectedZipFiles.Count} ZIP file(s) detected.";
        }

        if (importStatusLabel != null)
        {
            importStatusLabel.text = "Folder successfully scanned. Ready to import student data.";
        }

        // Fait apparaître magiquement le bouton d'importation verte uniquement s'il y a des ZIP !
        if (bulkImportBtn != null)
        {
            bulkImportBtn.style.display = (selectedZipFiles.Count > 0) ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    // 📥 ÉTAPE 4 : Importer les données dans SQLite au clic sur le bouton vert
    private void HandleBulkImport()
    {
        if (selectedZipFiles.Count == 0 || string.IsNullOrEmpty(selectedFolder)) return;

        if (importStatusLabel != null)
            importStatusLabel.text = $"⏳ Extracting and feeding database with {selectedZipFiles.Count} files...";

        // Envoi du tableau au service pour l'écriture SQLite réelle
        int importedCount = evaluationService.ImportStudentZips(selectedZipFiles.ToArray());

        if (importStatusLabel != null)
            importStatusLabel.text = $"🟢 Success! {importedCount} student submission(s) added to the database.";

        // On masque le bouton d'importation pour valider l'action, mais on laisse le message vert visible !
        if (bulkImportBtn != null) bulkImportBtn.style.display = DisplayStyle.None;
    }

    private void ResetInterface()
    {
        selectedFolder = string.Empty;
        selectedZipFiles.Clear();
        if (bulkImportBtn != null) bulkImportBtn.style.display = DisplayStyle.None;
    }
}

using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using SFB; // StandaloneFileBrowser installé à la brique précédente !

public class ExportExamController : MonoBehaviour
{
    private VisualElement exportLevelsGrid;
    private LevelService levelService;
    private ExportExamService exportExamService;

    public void Initialize(VisualElement root)
    {
        levelService = new LevelService();
        exportExamService = new ExportExamService();

        exportLevelsGrid = root.Q<VisualElement>("export-levels-grid");

        if (exportLevelsGrid == null)
        {
            Debug.LogError("[EXPORT UI] Grille 'export-levels-grid' introuvable dans MainLayout.uxml.");
        }
    }

    // Génère dynamiquement les cartes de niveaux éligibles à l'exportation Teams
    public void LoadExportLevels()
    {
        if (exportLevelsGrid == null) return;
        exportLevelsGrid.Clear();

        // Récupération de la liste réelle des niveaux depuis SQLite
        List<S_Niveau> listLevels = levelService.GetLevels();

        foreach (var level in listLevels)
        {
            // 1. Création de la boîte de la carte
            VisualElement card = new VisualElement();
            card.AddToClassList("export-card");

            // 2. Section de regroupement des textes (Titre + Description)
            VisualElement textSection = new VisualElement();
            textSection.AddToClassList("export-card-text-section");

            Label title = new Label(level.Nom);
            title.AddToClassList("export-card-title");
            textSection.Add(title);

            Label subtitle = new Label("Subject catalog configuration folder ready for Microsoft Teams deployment.");
            subtitle.AddToClassList("export-card-desc");
            textSection.Add(subtitle);

            card.Add(textSection);

            // 3. Création du bouton stylisé ancré au bas
            Button btnExport = new Button(() => LaunchFileBrowserExport(level)) { text = "📦 Export (.zip)" };
            btnExport.AddToClassList("export-card-btn");
            card.Add(btnExport);

            // Ajout de la carte complète dans la grille
            exportLevelsGrid.Add(card);
        }
    }

    private void LaunchFileBrowserExport(S_Niveau level)
    {
        Debug.Log($"[EXPORT] Ouverture de la boîte de dialogue de sauvegarde pour : {level.Nom}");

        string safeName = level.Nom.Replace(" ", "_");
        string downloadsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        // 1. Ouvre la véritable fenêtre Windows/Mac native pour choisir l'emplacement exact et le nom du fichier
        string destinationFile = StandaloneFileBrowser.SaveFilePanel(
            "Save Exam Subject Package",
            downloadsPath,
            $"Exam_Subject_{safeName}",
            "zip"
        );

        // 2. Si l'enseignant a cliqué sur "Enregistrer" et a choisi un chemin valide
        if (!string.IsNullOrEmpty(destinationFile))
        {
            Debug.Log($"[EXPORT] Emplacement choisi par le prof : {destinationFile}");

            // Lancement de la génération du fichier ZIP physique directement à cet endroit !
            bool success = exportExamService.ExportLevelToZip(level, destinationFile);

            if (success)
            {
                Debug.Log($"[EXPORT] 🟢 SUCCÈS TOTAL ! Le fichier d'examen a été physiquement écrit sur le disque : {destinationFile}");
            }
            else
            {
                Debug.LogError("[EXPORT] ❌ Échec de l'écriture physique du fichier ZIP sur le disque dur.");
            }
        }
        else
        {
            Debug.Log("[EXPORT] Opération d'exportation annulée par l'enseignant.");
        }
    }

}

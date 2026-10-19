using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using UnityEngine;

public class TestDataGenerator : MonoBehaviour
{
    // 🌟 Ce bandeau permet de déclencher le code par un clic droit sur le composant dans Unity !
    [ContextMenu("FORCER LA GÉNÉRATION DU ZIP MAINTENANT")]
    void Start()
    {
        Debug.Log("[MOUCHARD GENERATOR] 1. La méthode Start() vient d'être activée par Unity !");
        GenerateMockStudentZip();
    }

    public void GenerateMockStudentZip()
    {
        Debug.Log("[MOUCHARD GENERATOR] 2. Entrée dans la méthode GenerateMockStudentZip().");

        try
        {
            // 1. Définir le chemin sur le Bureau de l'ordinateur
            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string zipDestination = Path.Combine(desktopPath, "devoir_jean_tremblay.zip");

            Debug.Log($"[MOUCHARD GENERATOR] 3. Chemin cible du Bureau configuré : {zipDestination}");

            // CORRECTION SÉCURITÉ : On écrase l'ancien fichier s'il existe pour être sûr de voir le nouveau surgir
            if (File.Exists(zipDestination))
            {
                Debug.Log("[MOUCHARD GENERATOR] ⚠️ Un ancien fichier du même nom existait déjà. Suppression de sécurité en cours...");
                File.Delete(zipDestination);
            }

            // 2. Création d'un dossier temporaire de travail
            string tempDir = Path.Combine(Application.temporaryCachePath, "MockStudentData");
            Debug.Log($"[MOUCHARD GENERATOR] 4. Configuration du dossier temporaire de cache : {tempDir}");

            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
            Directory.CreateDirectory(tempDir);

            // 3. Fabriquer les métadonnées de l'étudiant
            Debug.Log("[MOUCHARD GENERATOR] 5. Instanciation de l'objet S_StudentMetadata...");
            S_StudentMetadata mockMeta = new S_StudentMetadata
            {
                Nom = "Tremblay",
                Prenom = "Jean",
                Courriel = "jean.tremblay@etudiant.cegep.ca",
                IdNiveau = 1,
                IdQuestionnaire = 1,
                NameQuestionnaire = "Job Interview Standard",
                DateSession = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                TriggersDetectes = new List<S_TriggerLog>
                {
                    new S_TriggerLog { IdQuestion = 1, MotCle = "Teamwork", Points = 10 },
                    new S_TriggerLog { IdQuestion = 1, MotCle = "Problem Solving", Points = 15 },
                    new S_TriggerLog { IdQuestion = 2, MotCle = "Autonomy", Points = 5 }
                }
            };

            // Sauvegarde du fichier JSON d'identité
            string jsonText = JsonUtility.ToJson(mockMeta);
            string jsonFilePath = Path.Combine(tempDir, "student_info.json");
            File.WriteAllText(jsonFilePath, jsonText);
            Debug.Log($"[MOUCHARD GENERATOR] 6. Fichier student_info.json écrit physiquement dans le cache : {jsonFilePath}");

            // 4. Créer un faux fichier vidéo léger
            string videoFilePath = Path.Combine(tempDir, "student_recording.mp4");
            File.WriteAllText(videoFilePath, "FAKE VIDEO DATA STREAM");
            Debug.Log($"[MOUCHARD GENERATOR] 7. Fichier student_recording.mp4 écrit physiquement dans le cache : {videoFilePath}");

            // 5. Compression en fichier ZIP final déposé sur le Bureau
            Debug.Log("[MOUCHARD GENERATOR] 8. Lancement de la compression ZipFile.CreateFromDirectory...");
            ZipFile.CreateFromDirectory(tempDir, zipDestination);

            // Nettoyage
            Directory.Delete(tempDir, true);
            Debug.Log($"[TEST GENERATOR] 🟢 Succès total ! Le fichier compressé est sur votre Bureau : {zipDestination}");
        }
        catch (Exception ex)
        {
            // Capture et affiche instantanément le moindre problème système en rouge dans Unity !
            Debug.LogError($"[MOUCHARD GENERATOR] ❌ CRASH DU CODE ! Raison de l'échec : {ex.Message}\n{ex.StackTrace}");
        }
    }
}

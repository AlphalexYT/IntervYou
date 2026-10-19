using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

public class LevelService
{
    private string connectionString;

    public LevelService()
    {
        string dbPath = Path.Combine(
            Application.persistentDataPath,
            "InterviewSimulator.db"
        );

        connectionString = $"Data Source={dbPath}";
    }

    public List<S_Niveau> GetLevels()
    {
        List<S_Niveau> levels = new();

        using (var connection =
            new SqliteConnection(connectionString))
        {
            connection.Open();

            string sql =
                "SELECT * FROM Niveau ORDER BY ordre";

            using (var command =
                connection.CreateCommand())
            {
                command.CommandText = sql;

                using (var reader =
                    command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        levels.Add(new S_Niveau
                        {
                            IdNiveau = reader.GetInt32(0),
                            Nom = reader.GetString(1),
                            Description = reader.GetString(2),
                            Ordre = reader.GetInt32(3)
                        });
                    }

                    Debug.Log(connectionString);
                }
            }
        }

        return levels;
    }

    public int GetQuestionCountByLevel(int idNiveau)
    {
        int count = 0;

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            // Requête qui relie les Questions aux Questionnaires, puis aux Niveaux
            string sql = @"
            SELECT COUNT(q.idQuestion) 
            FROM Question q
            JOIN Questionnaire qn ON q.idQuestionnaire = qn.idQuestionnaire
            WHERE qn.idNiveau = @idNiveau";

            using (var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@idNiveau", idNiveau);

                object result = command.ExecuteScalar();
                if (result != null)
                {
                    count = Convert.ToInt32(result);
                }
            }
        }

        return count;
    }


    public class ExportExamManager
    {
        public static void ExportLevelToZip(S_Niveau level, List<S_Questionnaire> questionnaires, string destinationFolder)
        {
            try
            {
                // 1. Création d'un dossier temporaire de travail
                string tempDir = Path.Combine(Application.temporaryCachePath, "ExamExport_" + level.IdNiveau);
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                Directory.CreateDirectory(tempDir);

                // 2. Traduction de la structure du niveau en format texte JSON léger
                // Vous pouvez créer une structure simple ou sérialiser vos objets directement
                string jsonContent = JsonUtility.ToJson(level);
                File.WriteAllText(Path.Combine(tempDir, "exam_structure.json"), jsonContent);

                // 3. Définir le chemin de sortie final (ex: sur le Bureau ou Documents de l'enseignant)
                string zipPath = Path.Combine(destinationFolder, $"Exam_Subject_{level.Nom.Replace(" ", "_")}.zip");
                if (File.Exists(zipPath)) File.Delete(zipPath);

                // 4. Compression automatique du dossier en fichier ZIP pour Teams
                ZipFile.CreateFromDirectory(tempDir, zipPath);

                // Nettoyage
                Directory.Delete(tempDir, true);
                Debug.Log($"[EXPORT] Succès ! Fichier d'examen généré pour Teams à l'emplacement : {zipPath}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[EXPORT] Échec de la génération du fichier compressé : {ex.Message}");
            }
        }


    }
}
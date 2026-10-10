using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

public class EvaluationRecord
{
    public int IdEvaluation;
    public string NomComplet;
    public bool EstCorrige;
}

// Structure correspondant au JSON exporté par l'application de l'étudiant
[Serializable]
public class S_StudentMetadata
{
    public string Nom;
    public string Prenom;
    public string Courriel;
    public int IdNiveau;
    public int IdQuestionnaire;
    public string NameQuestionnaire;
    public string DateSession;
    public List<S_TriggerLog> TriggersDetectes;
}

[Serializable]
public class S_TriggerLog
{
    public int IdQuestion;
    public string MotCle;
    public int Points;
}

public class EvaluationService
{
    private string connectionString;
    private string videoStorageDir;

    public EvaluationService()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";

        // Dossier permanent pour stocker les fichiers vidéos des étudiants
        videoStorageDir = Path.Combine(Application.persistentDataPath, "ImportedStudentVideos");
        if (!Directory.Exists(videoStorageDir)) Directory.CreateDirectory(videoStorageDir);
    }

    // 1. IMPORTATION DE MASSE DES ZIP DE TEAMS
    public int ImportStudentZips(string[] zipPaths)
    {
        int importCount = 0;
        string videoStorageDir = Path.Combine(Application.persistentDataPath, "ImportedStudentVideos");
        if (!Directory.Exists(videoStorageDir)) Directory.CreateDirectory(videoStorageDir);

        foreach (string zipPath in zipPaths)
        {
            if (!File.Exists(zipPath)) continue;

            try
            {
                // Génération d'un sous-dossier temporaire pour isoler l'extraction de ce ZIP précis
                string uniqueId = Guid.NewGuid().ToString().Substring(0, 8);
                string tempExtractDir = Path.Combine(Application.temporaryCachePath, "Extract_" + uniqueId);

                if (Directory.Exists(tempExtractDir)) Directory.Delete(tempExtractDir, true);

                // 🔥 VRAIE EXTRACTION PHYSIQUE DE L'ARCHIVE DEPUIS LE DISQUE DE LA PROF
                System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, tempExtractDir);

                string jsonPath = Path.Combine(tempExtractDir, "student_info.json");
                string rawVideoPath = Path.Combine(tempExtractDir, "student_recording.mp4");

                if (File.Exists(jsonPath) && File.Exists(rawVideoPath))
                {
                    // Lecture du fichier d'identité JSON généré par l'étudiant
                    string jsonText = File.ReadAllText(jsonPath);
                    S_StudentMetadata metadata = JsonUtility.FromJson<S_StudentMetadata>(jsonText);

                    // 🔥 VRAIE COPIE/DÉPLACEMENT DE LA VIDÉO DANS TON DOSSIER PERSISTANT
                    string finalVideoName = $"{metadata.Nom}_{metadata.Prenom}_{uniqueId}.mp4".Replace(" ", "_");
                    string finalVideoPath = Path.Combine(videoStorageDir, finalVideoName);
                    File.Move(rawVideoPath, finalVideoPath);

                    // Insertion des métadonnées et des scores dans ton SQLite (requêtes SQL habituelles)
                    int idEvaluation = InsertEvaluation(metadata, finalVideoPath);
                    foreach (var trigger in metadata.TriggersDetectes)
                    {
                        InsertDetectedTrigger(idEvaluation, trigger);
                    }

                    importCount++;
                }

                // Nettoyage immédiat du cache temporaire
                if (Directory.Exists(tempExtractDir)) Directory.Delete(tempExtractDir, true);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[EvaluationService] Échec du traitement pour {Path.GetFileName(zipPath)}: {ex.Message}");
            }
        }
        return importCount;
    }


    private int InsertEvaluation(S_StudentMetadata meta, string videoPath)
    {
        string sql = @"
            INSERT INTO EvaluationEtudiant (nomEtudiant, prenomEtudiant, courrielEtudiant, idNiveau, idQuestionnaire, cheminVideo, dateSoumission)
            VALUES (@nom, @prenom, @courriel, @idNiveau, @idQuestionnaire, @video, @date);
            SELECT last_insert_rowid();";

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@nom", meta.Nom);
                command.Parameters.AddWithValue("@prenom", meta.Prenom);
                command.Parameters.AddWithValue("@courriel", meta.Courriel);
                command.Parameters.AddWithValue("@idNiveau", meta.IdNiveau);
                command.Parameters.AddWithValue("@idQuestionnaire", meta.IdQuestionnaire);
                command.Parameters.AddWithValue("@video", videoPath);
                command.Parameters.AddWithValue("@date", meta.DateSession);

                return Convert.ToInt32(command.ExecuteScalar());
            }
        }
    }

    private void InsertDetectedTrigger(int idEvaluation, S_TriggerLog trigger)
    {
        string sql = @"
            INSERT INTO TriggersDeclenchesEtudiant (idEvaluation, idQuestion, motCleDetecte, pointsGagnes)
            VALUES (@idEval, @idQuest, @motCle, @pts);";

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@idEval", idEvaluation);
                command.Parameters.AddWithValue("@idQuest", trigger.IdQuestion);
                command.Parameters.AddWithValue("@motCle", trigger.MotCle);
                command.Parameters.AddWithValue("@pts", trigger.Points);
                command.ExecuteNonQuery();
            }
        }
    }

    // 2. RÉCUPÉRATION DES ÉTUDIANTS PAR NIVEAU
    public List<EvaluationRecord> GetEvaluationsByLevel(int idNiveau)
    {
        List<EvaluationRecord> records = new();
        string sql = "SELECT idEvaluation, nomEtudiant, prenomEtudiant, estCorrige FROM EvaluationEtudiant WHERE idNiveau = @idNiveau;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@idNiveau", idNiveau);
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            records.Add(new EvaluationRecord
                            {
                                IdEvaluation = reader.GetInt32(0),
                                NomComplet = reader.GetString(1) + " " + reader.GetString(2),
                                EstCorrige = reader.GetInt32(3) == 1
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[EvaluationService] Erreur SQL GetEvaluationsByLevel: {ex.Message}");
        }
        return records;
    }

    // 3. SAUVEGARDE DE LA NOTE ET DES COMMENTAIRES DE L'ENSEIGNANT
    public bool SaveTeacherGrade(int idEvaluation, double grade, string comment)
    {
        string sql = @"
            UPDATE EvaluationEtudiant 
            SET noteAjustee = @grade, commentaireEnseignant = @comment, estCorrige = 1 
            WHERE idEvaluation = @id;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@grade", grade);
                    command.Parameters.AddWithValue("@comment", comment);
                    command.Parameters.AddWithValue("@id", idEvaluation);

                    int rows = command.ExecuteNonQuery();
                    return rows > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[EvaluationService] Erreur lors de la sauvegarde de la note: {ex.Message}");
            return false;
        }
    }
}

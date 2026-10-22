using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

// Structures de données unifiées pour la sérialisation dans UN SEUL fichier JSON pour Teams
[Serializable]
public class S_ExportStructure
{
    public int IdNiveau;
    public string NomNiveau;
    public List<S_ExportQuestionnaire> Questionnaires = new List<S_ExportQuestionnaire>();

    // 🌟 LE TRONC COMMUN : Ajouté directement dans le même objet racine !
    public List<S_ExportMotGlossaire> GlossaireGlobal = new List<S_ExportMotGlossaire>();
}

[Serializable]
public class S_ExportQuestionnaire
{
    public int IdQuestionnaire;
    public string Titre;
    public string Description;
    public List<S_ExportQuestion> Questions = new List<S_ExportQuestion>();
}

[Serializable]
public class S_ExportQuestion
{
    public int IdQuestion;
    public string Texte;
    public List<S_ExportTrigger> Declencheurs = new List<S_ExportTrigger>();
}

[Serializable]
public class S_ExportTrigger
{
    public string MotCle;
    public int Points;
}

// Structure pour le dictionnaire de tronc commun imbriqué
[Serializable]
public class S_ExportMotGlossaire
{
    public string Mot;
    public string Definition;
}

public class ExportExamService
{
    private string connectionString;

    public ExportExamService()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";
    }

    public bool ExportLevelToZip(S_Niveau level, string finalZipPath)
    {
        try
        {
            if (File.Exists(finalZipPath)) File.Delete(finalZipPath);

            // 1. Instancier la structure racine unifiée
            S_ExportStructure exportData = new S_ExportStructure
            {
                IdNiveau = level.IdNiveau,
                NomNiveau = level.Nom
            };

            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                // ÉTAPE A : Récupérer les questionnaires du niveau
                string qSql = "SELECT idQuestionnaire, titre, description FROM Questionnaire WHERE idNiveau = @idNiveau;";
                using (var qCmd = connection.CreateCommand())
                {
                    qCmd.CommandText = qSql;
                    qCmd.Parameters.AddWithValue("@idNiveau", level.IdNiveau);
                    using (var qReader = qCmd.ExecuteReader())
                    {
                        while (qReader.Read())
                        {
                            var quiz = new S_ExportQuestionnaire
                            {
                                IdQuestionnaire = qReader.GetInt32(0),
                                Titre = qReader.GetString(1),
                                Description = qReader.IsDBNull(2) ? "" : qReader.GetString(2)
                            };
                            exportData.Questionnaires.Add(quiz);
                        }
                    }
                }

                // ÉTAPE B : Récupérer les questions pour chaque questionnaire
                foreach (var quiz in exportData.Questionnaires)
                {
                    string questSql = "SELECT idQuestion, texte FROM Question WHERE idQuestionnaire = @idQuiz;";
                    using (var questCmd = connection.CreateCommand())
                    {
                        questCmd.CommandText = questSql;
                        questCmd.Parameters.AddWithValue("@idQuiz", quiz.IdQuestionnaire);
                        using (var questReader = questCmd.ExecuteReader())
                        {
                            while (questReader.Read())
                            {
                                var question = new S_ExportQuestion
                                {
                                    IdQuestion = questReader.GetInt32(0),
                                    Texte = questReader.GetString(1)
                                };
                                quiz.Questions.Add(question);
                            }
                        }
                    }

                    // ÉTAPE C : Récupérer les déclencheurs (Mot-clé + Points) liés à chaque question
                    // 🌟 CORRECTION CRUCIALE : Remplacement de 'Trigger' par 'Declencheur' et de 'idQuestion' par 'idQuestionSource' pour correspondre à ton DatabaseManager !
                    foreach (var question in quiz.Questions)
                    {
                        string trigSql = "SELECT motCle, points FROM Declencheur WHERE idQuestionSource = @idQuest;";
                        using (var trigCmd = connection.CreateCommand())
                        {
                            trigCmd.CommandText = trigSql;
                            trigCmd.Parameters.AddWithValue("@idQuest", question.IdQuestion);
                            using (var trigReader = trigCmd.ExecuteReader())
                            {
                                while (trigReader.Read())
                                {
                                    var triggerObj = new S_ExportTrigger
                                    {
                                        MotCle = trigReader.GetString(0),
                                        Points = trigReader.GetInt32(1)
                                    };
                                    question.Declencheurs.Add(triggerObj);
                                }
                            }
                        }
                    }
                }

                // 🌟 ÉTAPE D (NOUVELLE) : Extraire tout le Glossaire Global (Tronc Commun Interv_You)
                // Extraction de tous les mots de ta table 'MotGlossaire'
                string glossSql = "SELECT mot, definition FROM MotGlossaire;";
                using (var glossCmd = connection.CreateCommand())
                {
                    glossCmd.CommandText = glossSql;
                    using (var glossReader = glossCmd.ExecuteReader())
                    {
                        while (glossReader.Read())
                        {
                            exportData.GlossaireGlobal.Add(new S_ExportMotGlossaire
                            {
                                Mot = glossReader.GetString(0),
                                Definition = glossReader.GetString(1)
                            });
                        }
                    }
                }
            }

            // 2. Écrire l'UNIQUE fichier JSON combiné dans le cache temporaire
            string tempDir = Path.Combine(Application.temporaryCachePath, "ExamBuild_" + Guid.NewGuid().ToString().Substring(0, 6));
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            Directory.CreateDirectory(tempDir);

            // Tout est empaqueté proprement ensemble !
            string jsonContent = JsonUtility.ToJson(exportData, true);
            File.WriteAllText(Path.Combine(tempDir, "exam_catalog.json"), jsonContent);

            // 3. Compression directe de l'archive vers l'emplacement choisi par le prof (Bureau, Clé USB...)
            ZipFile.CreateFromDirectory(tempDir, finalZipPath);
            Directory.Delete(tempDir, true);

            Debug.Log($"[EXPORT] 🟢 SUCCÈS : Catalogue d'examen et glossaire commun unifiés avec succès dans le ZIP de {level.Nom} !");
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[EXPORT SERVICE] Échec critique du packaging d'examen unifié : {ex.Message}");
            return false;
        }
    }
}

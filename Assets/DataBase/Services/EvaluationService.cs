using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

public class EvaluationRecord { public int IdEvaluation; public string NomComplet; public bool EstCorrige; }
[Serializable] public class S_StudentMetadata { public string Nom; public string Prenom; public string Courriel; public int IdNiveau; public int IdQuestionnaire; public string NameQuestionnaire; public string DateSession; public List<S_TriggerLog> TriggersDetectes; }
[Serializable] public class S_TriggerLog { public int IdQuestion; public string MotCle; public int Points; }

public class EvaluationService
{
    private readonly string connectionString;
    private readonly string videoStorageDir;
    public EvaluationService()
    {
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        videoStorageDir = Path.Combine(Application.persistentDataPath, "ImportedStudentVideos");
        if (!Directory.Exists(videoStorageDir)) Directory.CreateDirectory(videoStorageDir);
    }

    public int ImportStudentZips(string[] zipPaths, int teacherId)
    {
        if (teacherId <= 0 || zipPaths == null) return 0;
        int imported = 0;
        foreach (string zipPath in zipPaths)
        {
            string temp = Path.Combine(Application.temporaryCachePath, "Submission_" + Guid.NewGuid().ToString("N"));
            string savedVideo = null;
            try
            {
                if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath)) continue;
                Directory.CreateDirectory(temp);
                ZipFile.ExtractToDirectory(zipPath, temp);
                string jsonPath = Path.Combine(temp, "student_info.json");
                string sourceVideo = Path.Combine(temp, "student_recording.mp4");
                if (!File.Exists(jsonPath) || !File.Exists(sourceVideo)) throw new InvalidDataException("The ZIP is missing required submission files.");
                S_StudentMetadata metadata = JsonUtility.FromJson<S_StudentMetadata>(File.ReadAllText(jsonPath));
                if (metadata == null || string.IsNullOrWhiteSpace(metadata.Courriel) || metadata.IdNiveau <= 0 || metadata.IdQuestionnaire <= 0)
                    throw new InvalidDataException("The submission metadata is incomplete.");

                savedVideo = Path.Combine(videoStorageDir, Guid.NewGuid().ToString("N") + ".mp4");
                File.Copy(sourceVideo, savedVideo, false);
                using (SqliteConnection connection = new SqliteConnection(connectionString))
                {
                    connection.OpenWithForeignKeys();
                    using (SqliteTransaction tx = connection.BeginTransaction())
                    {
                        using (SqliteCommand validate = connection.CreateCommand())
                        {
                            validate.Transaction = tx;
                            validate.CommandText = @"SELECT COUNT(*) FROM Questionnaire q JOIN Niveau n ON n.idNiveau=q.idNiveau
                                WHERE q.idQuestionnaire=@quiz AND q.idNiveau=@level AND n.idEnseignant=@teacher;";
                            validate.Parameters.AddWithValue("@quiz", metadata.IdQuestionnaire); validate.Parameters.AddWithValue("@level", metadata.IdNiveau);
                            validate.Parameters.AddWithValue("@teacher", teacherId);
                            if (Convert.ToInt32(validate.ExecuteScalar()) != 1) throw new InvalidDataException("The submitted level or questionnaire does not belong to the active teacher.");
                        }
                        using (SqliteCommand link = connection.CreateCommand())
                        {
                            link.Transaction = tx;
                            link.CommandText = @"UPDATE Etudiant SET idNiveau_Actuel=@level, idEnseignant=@teacher
                                WHERE lower(courriel)=lower(@email) AND (idEnseignant IS NULL OR idEnseignant=0 OR idEnseignant=@teacher);";
                            link.Parameters.AddWithValue("@level", metadata.IdNiveau); link.Parameters.AddWithValue("@teacher", teacherId); link.Parameters.AddWithValue("@email", metadata.Courriel.Trim());
                            if (link.ExecuteNonQuery() != 1) throw new InvalidDataException("No unassigned student account matches this email, or the account belongs to another teacher.");
                        }
                        int studentId;
                        using (SqliteCommand findStudent = connection.CreateCommand())
                        {
                            findStudent.Transaction = tx; findStudent.CommandText = "SELECT idEtudiant FROM Etudiant WHERE lower(courriel)=lower(@email) AND idEnseignant=@teacher;";
                            findStudent.Parameters.AddWithValue("@email", metadata.Courriel.Trim()); findStudent.Parameters.AddWithValue("@teacher", teacherId);
                            studentId = Convert.ToInt32(findStudent.ExecuteScalar());
                        }
                        int evaluationId;
                        using (SqliteCommand insert = connection.CreateCommand())
                        {
                            insert.Transaction = tx;
                            insert.CommandText = @"INSERT INTO EvaluationEtudiant(nomEtudiant, prenomEtudiant, courrielEtudiant, idNiveau, idQuestionnaire,
                                cheminVideo, dateSoumission, idEnseignant, idEtudiant)
                                VALUES(@last, @first, @email, @level, @quiz, @video, @date, @teacher, @student);
                                SELECT last_insert_rowid();";
                            insert.Parameters.AddWithValue("@last", metadata.Nom ?? string.Empty); insert.Parameters.AddWithValue("@first", metadata.Prenom ?? string.Empty);
                            insert.Parameters.AddWithValue("@email", metadata.Courriel.Trim()); insert.Parameters.AddWithValue("@level", metadata.IdNiveau);
                            insert.Parameters.AddWithValue("@quiz", metadata.IdQuestionnaire); insert.Parameters.AddWithValue("@video", savedVideo);
                            insert.Parameters.AddWithValue("@date", (object)metadata.DateSession ?? DBNull.Value); insert.Parameters.AddWithValue("@teacher", teacherId);
                            insert.Parameters.AddWithValue("@student", studentId); evaluationId = Convert.ToInt32(insert.ExecuteScalar());
                        }
                        if (metadata.TriggersDetectes != null)
                        {
                            foreach (S_TriggerLog trigger in metadata.TriggersDetectes)
                            {
                                if (trigger == null || trigger.IdQuestion <= 0) continue;
                                using (SqliteCommand validateQuestion = connection.CreateCommand())
                                {
                                    validateQuestion.Transaction = tx;
                                    validateQuestion.CommandText = @"SELECT COUNT(*) FROM Question q JOIN Questionnaire quiz ON quiz.idQuestionnaire=q.idQuestionnaire
                                        JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE q.idQuestion=@question AND quiz.idQuestionnaire=@quiz AND n.idEnseignant=@teacher;";
                                    validateQuestion.Parameters.AddWithValue("@question", trigger.IdQuestion); validateQuestion.Parameters.AddWithValue("@quiz", metadata.IdQuestionnaire);
                                    validateQuestion.Parameters.AddWithValue("@teacher", teacherId);
                                    if (Convert.ToInt32(validateQuestion.ExecuteScalar()) == 0) continue;
                                }
                                using (SqliteCommand triggerInsert = connection.CreateCommand())
                                {
                                    triggerInsert.Transaction = tx;
                                    triggerInsert.CommandText = "INSERT INTO TriggersDeclenchesEtudiant(idEvaluation, idQuestion, motCleDetecte, pointsGagnes) VALUES(@eval, @question, @keyword, @points);";
                                    triggerInsert.Parameters.AddWithValue("@eval", evaluationId); triggerInsert.Parameters.AddWithValue("@question", trigger.IdQuestion);
                                    triggerInsert.Parameters.AddWithValue("@keyword", trigger.MotCle ?? string.Empty); triggerInsert.Parameters.AddWithValue("@points", trigger.Points);
                                    triggerInsert.ExecuteNonQuery();
                                }
                            }
                        }
                        tx.Commit();
                    }
                }
                imported++; savedVideo = null;
            }
            catch (Exception ex)
            {
                Debug.LogError("[EvaluationService] Could not import " + Path.GetFileName(zipPath) + ": " + ex.Message);
                if (savedVideo != null && File.Exists(savedVideo)) File.Delete(savedVideo);
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
        }
        return imported;
    }

    public List<EvaluationRecord> GetEvaluationsByLevel(int idNiveau)
    {
        List<EvaluationRecord> records = new List<EvaluationRecord>(); int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0) return records;
        const string sql = @"SELECT e.idEvaluation, e.nomEtudiant, e.prenomEtudiant, e.estCorrige FROM EvaluationEtudiant e
            JOIN Niveau n ON n.idNiveau=e.idNiveau WHERE e.idNiveau=@level AND e.idEnseignant=@teacher AND n.idEnseignant=@teacher;";
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys(); using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = sql; command.Parameters.AddWithValue("@level", idNiveau); command.Parameters.AddWithValue("@teacher", teacherId);
                    using (SqliteDataReader reader = command.ExecuteReader()) while (reader.Read()) records.Add(new EvaluationRecord
                    { IdEvaluation = reader.GetInt32(0), NomComplet = reader.GetString(1) + " " + reader.GetString(2), EstCorrige = reader.GetInt32(3) == 1 });
                }
            }
        }
        catch (Exception ex) { Debug.LogError("[EvaluationService] Could not read submissions: " + ex.Message); }
        return records;
    }

    public bool SaveTeacherGrade(int idEvaluation, double grade, string comment)
    {
        int teacherId = TeacherSession.CurrentTeacherId; if (teacherId <= 0) return false;
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys(); using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = @"UPDATE EvaluationEtudiant SET noteAjustee=@grade, commentaireEnseignant=@comment, estCorrige=1
                        WHERE idEvaluation=@id AND idEnseignant=@teacher;";
                    command.Parameters.AddWithValue("@grade", grade); command.Parameters.AddWithValue("@comment", comment ?? string.Empty);
                    command.Parameters.AddWithValue("@id", idEvaluation); command.Parameters.AddWithValue("@teacher", teacherId); return command.ExecuteNonQuery() == 1;
                }
            }
        }
        catch (Exception ex) { Debug.LogError("[EvaluationService] Could not save grade: " + ex.Message); return false; }
    }
}
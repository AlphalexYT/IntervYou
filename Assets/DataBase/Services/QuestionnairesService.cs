using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class QuestionnaireService
{
    private readonly string connectionString =
        "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    public List<S_Questionnaire> GetQuestionnairesByLevel(int idNiveau)
    {
        List<S_Questionnaire> questionnaires = new List<S_Questionnaire>();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return questionnaires;

        const string sql = @"
            SELECT q.idQuestionnaire, q.titre, q.description, q.idNiveau
            FROM Questionnaire q
            JOIN Niveau n ON n.idNiveau = q.idNiveau
            WHERE q.idNiveau = @level AND n.idEnseignant = @teacher
            ORDER BY q.titre;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@level", idNiveau);
                command.Parameters.AddWithValue("@teacher", teacherId);

                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        questionnaires.Add(new S_Questionnaire
                        {
                            IdQuestionnaire = reader.GetInt32(0),
                            Titre = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            Description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                            IdNiveau = reader.GetInt32(3)
                        });
                    }
                }
            }
        }

        return questionnaires;
    }

    public int GetQuestionCountByQuestionnaire(int idQuestionnaire)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return 0;

        const string sql = @"
            SELECT COUNT(*)
            FROM Question question
            JOIN Questionnaire questionnaire ON questionnaire.idQuestionnaire = question.idQuestionnaire
            JOIN Niveau level ON level.idNiveau = questionnaire.idNiveau
            WHERE questionnaire.idQuestionnaire = @id
              AND level.idEnseignant = @teacher;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@id", idQuestionnaire);
                command.Parameters.AddWithValue("@teacher", teacherId);
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }
    }

    public bool AddQuestionnaire(string title, string description, int levelId)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || levelId <= 0 || string.IsNullOrWhiteSpace(title))
        {
            Debug.LogWarning("[QUESTIONNAIRE DB] Insert rejected because the teacher session, level, or title is invalid. Teacher ID: " + teacherId + ", level ID: " + levelId);
            return false;
        }

        const string sql = @"
            INSERT INTO Questionnaire(titre, description, idNiveau)
            SELECT @title, @description, idNiveau
            FROM Niveau
            WHERE idNiveau = @level AND idEnseignant = @teacher;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteTransaction transaction = connection.BeginTransaction())
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                command.Parameters.AddWithValue("@title", title.Trim());
                command.Parameters.AddWithValue("@description", description ?? string.Empty);
                command.Parameters.AddWithValue("@level", levelId);
                command.Parameters.AddWithValue("@teacher", teacherId);

                int insertedRows = command.ExecuteNonQuery();
                if (insertedRows != 1)
                {
                    transaction.Rollback();
                    Debug.LogWarning("[QUESTIONNAIRE DB] Insert matched no level owned by the active teacher. Teacher ID: " + teacherId + ", level ID: " + levelId);
                    return false;
                }

                transaction.Commit();
                Debug.Log("[QUESTIONNAIRE DB] Questionnaire created for teacher " + teacherId + " at level " + levelId + ".");
                return true;
            }
        }
    }
    public bool UpdateQuestionnaire(S_Questionnaire questionnaire)
    {
        if (questionnaire == null)
            return false;

        return UpdateQuestionnaire(
            questionnaire.IdQuestionnaire,
            questionnaire.Titre,
            questionnaire.Description);
    }

    public bool UpdateQuestionnaire(int questionnaireId, string title, string description)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || questionnaireId <= 0 || string.IsNullOrWhiteSpace(title))
            return false;

        const string sql = @"
            UPDATE Questionnaire
            SET titre = @title,
                description = @description
            WHERE idQuestionnaire = @id
              AND EXISTS (
                  SELECT 1
                  FROM Niveau level
                  WHERE level.idNiveau = Questionnaire.idNiveau
                    AND level.idEnseignant = @teacher);";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteTransaction transaction = connection.BeginTransaction())
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                command.Parameters.AddWithValue("@title", title.Trim());
                command.Parameters.AddWithValue("@description", description ?? string.Empty);
                command.Parameters.AddWithValue("@id", questionnaireId);
                command.Parameters.AddWithValue("@teacher", teacherId);

                int affectedRows = command.ExecuteNonQuery();
                if (affectedRows != 1)
                {
                    transaction.Rollback();
                    return false;
                }

                transaction.Commit();
                return true;
            }
        }
    }
    // Counts the student results linked to a questionnaire (submissions, attempts, answers, detected keywords,
    // per-criterion grades). A questionnaire with results is never deleted: those results are history.
    public const string ResultsSql = @"
        SELECT
          (SELECT COUNT(*) FROM EvaluationEtudiant e WHERE e.idQuestionnaire = @id)
        + (SELECT COUNT(*) FROM Tentative t WHERE t.idQuestionnaire = @id)
        + (SELECT COUNT(*) FROM ReponseTentative r JOIN Question q ON q.idQuestion = r.idQuestion WHERE q.idQuestionnaire = @id)
        + (SELECT COUNT(*) FROM TriggersDeclenchesEtudiant d JOIN Question q ON q.idQuestion = d.idQuestion WHERE q.idQuestionnaire = @id);";

    /// <summary>Number of student submissions linked to the questionnaire (shown to the teacher).</summary>
    public int CountStudentSubmissions(int questionnaireId)
    {
        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT
                    (SELECT COUNT(*) FROM EvaluationEtudiant WHERE idQuestionnaire = @id)
                  + (SELECT COUNT(*) FROM Tentative WHERE idQuestionnaire = @id);";
                command.Parameters.AddWithValue("@id", questionnaireId);
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }
    }

    /// <summary>
    /// Deletes the questionnaire only when no student result is linked to it.
    /// Returns null on success, otherwise the reason (nothing is deleted).
    /// </summary>
    public string TryDeleteQuestionnaire(int questionnaireId)
    {
        int submissions;
        try
        {
            submissions = CountStudentSubmissions(questionnaireId);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[QUESTIONNAIRE] Could not check student results: " + exception.Message);
            return "This questionnaire could not be checked. Nothing was deleted.";
        }
        if (submissions > 0)
            return submissions + (submissions == 1 ? " student submission is" : " student submissions are") +
                   " linked to this questionnaire. It can't be deleted, so those results are kept.";
        return DeleteQuestionnaire(questionnaireId)
            ? null
            : "This questionnaire can't be deleted because student results are linked to it. Nothing was deleted.";
    }

    public bool DeleteQuestionnaire(int questionnaireId)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || questionnaireId <= 0)
            return false;

        List<string> videoPaths = new List<string>();

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();

            using (SqliteTransaction transaction = connection.BeginTransaction())
            {
                try
                {
                    using (SqliteCommand ownershipCheck = connection.CreateCommand())
                    {
                        ownershipCheck.Transaction = transaction;
                        ownershipCheck.CommandText = @"
                            SELECT 1
                            FROM Questionnaire q
                            JOIN Niveau n ON n.idNiveau = q.idNiveau
                            WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher
                            LIMIT 1;";
                        ownershipCheck.Parameters.AddWithValue("@id", questionnaireId);
                        ownershipCheck.Parameters.AddWithValue("@teacher", teacherId);
                        if (ownershipCheck.ExecuteScalar() == null)
                        {
                            transaction.Rollback();
                            return false;
                        }
                    }

                    // Business rule enforced here, not only in the screen: never delete student results.
                    using (SqliteCommand results = connection.CreateCommand())
                    {
                        results.Transaction = transaction;
                        results.CommandText = ResultsSql;
                        results.Parameters.AddWithValue("@id", questionnaireId);
                        if (Convert.ToInt64(results.ExecuteScalar()) > 0)
                        {
                            transaction.Rollback();
                            Debug.LogWarning("[QUESTIONNAIRE] Deletion of questionnaire " + questionnaireId + " refused: student results are linked to it.");
                            return false;
                        }
                    }

                    using (SqliteCommand videos = connection.CreateCommand())
                    {
                        videos.Transaction = transaction;
                        videos.CommandText = @"
                            SELECT cheminVideo
                            FROM EvaluationEtudiant
                            WHERE idQuestionnaire = @id AND idEnseignant = @teacher
                              AND cheminVideo IS NOT NULL AND cheminVideo <> '';";
                        videos.Parameters.AddWithValue("@id", questionnaireId);
                        videos.Parameters.AddWithValue("@teacher", teacherId);
                        using (SqliteDataReader reader = videos.ExecuteReader())
                        {
                            while (reader.Read())
                                videoPaths.Add(reader.GetString(0));
                        }
                    }

                    // Remove dependents before their parent rows while foreign keys are enforced.
                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM TriggersDeclenchesEtudiant
                        WHERE idEvaluation IN (
                            SELECT e.idEvaluation FROM EvaluationEtudiant e
                            WHERE e.idQuestionnaire = @id AND e.idEnseignant = @teacher);",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM EvaluationEtudiant
                        WHERE idQuestionnaire = @id AND idEnseignant = @teacher;",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM ReponseTentative
                        WHERE idTentative IN (
                            SELECT attempt.idTentative
                            FROM Tentative attempt
                            JOIN Questionnaire q ON q.idQuestionnaire = attempt.idQuestionnaire
                            JOIN Niveau n ON n.idNiveau = q.idNiveau
                            WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher);",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM Evaluation
                        WHERE idTentative IN (
                            SELECT attempt.idTentative
                            FROM Tentative attempt
                            JOIN Questionnaire q ON q.idQuestionnaire = attempt.idQuestionnaire
                            JOIN Niveau n ON n.idNiveau = q.idNiveau
                            WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher);",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM Tentative
                        WHERE idQuestionnaire = @id
                          AND EXISTS (
                              SELECT 1 FROM Questionnaire q
                              JOIN Niveau n ON n.idNiveau = q.idNiveau
                              WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher);",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM QuestionnaireGlossaire
                        WHERE idQuestionnaire = @id
                          AND EXISTS (
                              SELECT 1 FROM Questionnaire q
                              JOIN Niveau n ON n.idNiveau = q.idNiveau
                              WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher);",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM QuestionnaireQuestion
                        WHERE idQuestionnaire = @id
                           OR idQuestion IN (
                               SELECT question.idQuestion
                               FROM Question question
                               WHERE question.idQuestionnaire = @id
                                 AND EXISTS (
                                     SELECT 1 FROM Questionnaire q
                                     JOIN Niveau n ON n.idNiveau = q.idNiveau
                                     WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher));",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM ReponseTentative
                        WHERE idQuestion IN (
                            SELECT question.idQuestion
                            FROM Question question
                            WHERE question.idQuestionnaire = @id
                              AND EXISTS (
                                  SELECT 1 FROM Questionnaire q
                                  JOIN Niveau n ON n.idNiveau = q.idNiveau
                                  WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher));",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM TriggersDeclenchesEtudiant
                        WHERE idQuestion IN (
                            SELECT question.idQuestion
                            FROM Question question
                            WHERE question.idQuestionnaire = @id
                              AND EXISTS (
                                  SELECT 1 FROM Questionnaire q
                                  JOIN Niveau n ON n.idNiveau = q.idNiveau
                                  WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher));",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM MotDeclencheur
                        WHERE idDeclencheur IN (
                            SELECT d.idDeclencheur
                            FROM Declencheur d
                            WHERE d.idQuestionSource IN (
                                      SELECT question.idQuestion FROM Question question
                                      WHERE question.idQuestionnaire = @id)
                               OR d.idQuestionDestination IN (
                                      SELECT question.idQuestion FROM Question question
                                      WHERE question.idQuestionnaire = @id));",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM Declencheur
                        WHERE idQuestionSource IN (
                                  SELECT question.idQuestion FROM Question question
                                  WHERE question.idQuestionnaire = @id)
                           OR idQuestionDestination IN (
                                  SELECT question.idQuestion FROM Question question
                                  WHERE question.idQuestionnaire = @id);",
                        questionnaireId, teacherId);

                    ExecuteDelete(connection, transaction, @"
                        DELETE FROM Question
                        WHERE idQuestionnaire = @id
                          AND EXISTS (
                              SELECT 1 FROM Questionnaire q
                              JOIN Niveau n ON n.idNiveau = q.idNiveau
                              WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher);",
                        questionnaireId, teacherId);

                    int deletedQuestionnaire = ExecuteDelete(connection, transaction, @"
                        DELETE FROM Questionnaire
                        WHERE idQuestionnaire = @id
                          AND EXISTS (
                              SELECT 1 FROM Niveau n
                              WHERE n.idNiveau = Questionnaire.idNiveau
                                AND n.idEnseignant = @teacher);",
                        questionnaireId, teacherId);

                    if (deletedQuestionnaire != 1)
                        throw new InvalidOperationException("The questionnaire was not deleted from the active teacher workspace.");

                    transaction.Commit();
                }
                catch (Exception exception)
                {
                    try { transaction.Rollback(); }
                    catch (Exception rollbackException)
                    {
                        Debug.LogWarning("[QUESTIONNAIRE] Rollback also failed: " + rollbackException);
                    }

                    Debug.LogWarning("[QUESTIONNAIRE] Deletion was rolled back because dependent data could not be removed:\n" + exception);
                    return false;
                }
            }
        }

        DeleteManagedVideos(videoPaths);
        return true;
    }

    private static int ExecuteDelete(SqliteConnection connection, SqliteTransaction transaction,
        string sql, int questionnaireId, int teacherId)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("@id", questionnaireId);
            if (sql.IndexOf("@teacher", StringComparison.Ordinal) >= 0)
                command.Parameters.AddWithValue("@teacher", teacherId);
            return command.ExecuteNonQuery();
        }
    }
    private static void DeleteManagedVideos(List<string> videoPaths)
    {
        if (videoPaths == null || videoPaths.Count == 0)
            return;

        string managedRoot = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "ImportedStudentVideos"))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        foreach (string videoPath in videoPaths)
        {
            if (string.IsNullOrWhiteSpace(videoPath))
                continue;

            try
            {
                string fullPath = Path.GetFullPath(videoPath);
                if (!fullPath.StartsWith(managedRoot, StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogWarning("[QUESTIONNAIRE] Kept a linked video outside the managed import folder: " + fullPath);
                    continue;
                }

                if (File.Exists(fullPath))
                    File.Delete(fullPath);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[QUESTIONNAIRE] Could not remove a linked imported video: " + exception);
            }
        }
    }
}
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class QuestionnaireService
{
    private readonly string connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    public List<S_Questionnaire> GetQuestionnairesByLevel(int idNiveau)
    {
        List<S_Questionnaire> list = new List<S_Questionnaire>();
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0)
            return list;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT q.idQuestionnaire, q.titre, q.description, q.idNiveau
                    FROM Questionnaire q
                    JOIN Niveau n ON n.idNiveau = q.idNiveau
                    WHERE q.idNiveau = @level AND n.idEnseignant = @teacher
                    ORDER BY q.titre;";
                command.Parameters.AddWithValue("@level", idNiveau);
                command.Parameters.AddWithValue("@teacher", teacher);

                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new S_Questionnaire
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

        return list;
    }

    public int GetQuestionCountByQuestionnaire(int idQuestionnaire)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0)
            return 0;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT COUNT(*)
                    FROM Question x
                    JOIN Questionnaire quiz ON quiz.idQuestionnaire = x.idQuestionnaire
                    JOIN Niveau n ON n.idNiveau = quiz.idNiveau
                    WHERE quiz.idQuestionnaire = @id AND n.idEnseignant = @teacher;";
                command.Parameters.AddWithValue("@id", idQuestionnaire);
                command.Parameters.AddWithValue("@teacher", teacher);
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }
    }

    public bool AddQuestionnaire(string titre, string description, int idNiveau)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0 || string.IsNullOrWhiteSpace(titre))
            return false;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO Questionnaire(titre, description, idNiveau)
                    SELECT @title, @description, idNiveau
                    FROM Niveau
                    WHERE idNiveau = @level AND idEnseignant = @teacher;";
                command.Parameters.AddWithValue("@title", titre.Trim());
                command.Parameters.AddWithValue("@description", description ?? string.Empty);
                command.Parameters.AddWithValue("@level", idNiveau);
                command.Parameters.AddWithValue("@teacher", teacher);
                return command.ExecuteNonQuery() == 1;
            }
        }
    }

    public bool UpdateQuestionnaire(S_Questionnaire item)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0 || item == null || string.IsNullOrWhiteSpace(item.Titre))
            return false;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"UPDATE Questionnaire
                    SET titre = @title, description = @description, idNiveau = @level
                    WHERE idQuestionnaire = @id
                      AND EXISTS (SELECT 1 FROM Niveau currentLevel
                                  WHERE currentLevel.idNiveau = Questionnaire.idNiveau
                                    AND currentLevel.idEnseignant = @teacher)
                      AND EXISTS (SELECT 1 FROM Niveau targetLevel
                                  WHERE targetLevel.idNiveau = @level
                                    AND targetLevel.idEnseignant = @teacher);";
                command.Parameters.AddWithValue("@title", item.Titre.Trim());
                command.Parameters.AddWithValue("@description", item.Description ?? string.Empty);
                command.Parameters.AddWithValue("@level", item.IdNiveau);
                command.Parameters.AddWithValue("@id", item.IdQuestionnaire);
                command.Parameters.AddWithValue("@teacher", teacher);
                return command.ExecuteNonQuery() == 1;
            }
        }
    }

    public bool DeleteQuestionnaire(int id)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0)
            return false;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            SqliteTransaction transaction = null;

            try
            {
                connection.OpenWithForeignKeys();
                transaction = connection.BeginTransaction();

                const string ownedQuestionnaireSql = @"
                    SELECT COUNT(*)
                    FROM Questionnaire q
                    JOIN Niveau n ON n.idNiveau = q.idNiveau
                    WHERE q.idQuestionnaire = @id AND n.idEnseignant = @teacher;";

                if (CountRows(connection, transaction, ownedQuestionnaireSql, id, teacher) == 0)
                {
                    transaction.Rollback();
                    return false;
                }

                const string gradedSubmissionSql = @"
                    SELECT COUNT(*)
                    FROM EvaluationEtudiant
                    WHERE idQuestionnaire = @id
                      AND idEnseignant = @teacher
                      AND COALESCE(estCorrige, 0) = 1;";

                const string studentAttemptSql = @"
                    SELECT COUNT(*)
                    FROM Tentative
                    WHERE idQuestionnaire = @id;";

                if (CountRows(connection, transaction, gradedSubmissionSql, id, teacher) > 0 ||
                    CountRows(connection, transaction, studentAttemptSql, id) > 0)
                {
                    throw new InvalidOperationException(
                        "This questionnaire has graded submissions or student attempt history. Its data was preserved.");
                }

                const string protectedQuestionSql = @"
                    SELECT COUNT(*)
                    FROM Question q
                    WHERE q.idQuestionnaire = @id
                      AND (
                        EXISTS (SELECT 1 FROM QuestionnaireQuestion link
                                WHERE link.idQuestion = q.idQuestion
                                  AND link.idQuestionnaire <> @id)
                        OR EXISTS (SELECT 1 FROM ReponseTentative answer
                                   WHERE answer.idQuestion = q.idQuestion)
                        OR EXISTS (SELECT 1 FROM TriggersDeclenchesEtudiant triggered
                                   WHERE triggered.idQuestion = q.idQuestion
                                     AND NOT EXISTS (
                                         SELECT 1
                                         FROM EvaluationEtudiant evaluation
                                         WHERE evaluation.idEvaluation = triggered.idEvaluation
                                           AND evaluation.idQuestionnaire = @id
                                           AND evaluation.idEnseignant = @teacher
                                           AND COALESCE(evaluation.estCorrige, 0) = 0))
                        OR EXISTS (SELECT 1 FROM Declencheur rule
                                   WHERE rule.idQuestionDestination = q.idQuestion
                                     AND NOT EXISTS (
                                         SELECT 1 FROM Question source
                                         WHERE source.idQuestion = rule.idQuestionSource
                                           AND source.idQuestionnaire = @id))
                      );";

                if (CountRows(connection, transaction, protectedQuestionSql, id, teacher) > 0)
                {
                    throw new InvalidOperationException(
                        "One or more questions are still used by another questionnaire or student history. Its data was preserved.");
                }

                ExecuteQuestionnaireCommand(connection, transaction,
                    "DELETE FROM QuestionnaireQuestion WHERE idQuestionnaire = @id;", id);
                ExecuteQuestionnaireCommand(connection, transaction,
                    "DELETE FROM QuestionnaireGlossaire WHERE idQuestionnaire = @id;", id);

                ExecuteQuestionnaireCommand(connection, transaction, @"
                    DELETE FROM TriggersDeclenchesEtudiant
                    WHERE idEvaluation IN (
                        SELECT idEvaluation
                        FROM EvaluationEtudiant
                        WHERE idQuestionnaire = @id
                          AND idEnseignant = @teacher
                          AND COALESCE(estCorrige, 0) = 0);", id, teacher);

                ExecuteQuestionnaireCommand(connection, transaction, @"
                    DELETE FROM EvaluationEtudiant
                    WHERE idQuestionnaire = @id
                      AND idEnseignant = @teacher
                      AND COALESCE(estCorrige, 0) = 0;", id, teacher);

                ExecuteQuestionnaireCommand(connection, transaction, @"
                    DELETE FROM MotDeclencheur
                    WHERE idDeclencheur IN (
                        SELECT idDeclencheur
                        FROM Declencheur
                        WHERE idQuestionSource IN (
                            SELECT idQuestion FROM Question WHERE idQuestionnaire = @id));", id);

                ExecuteQuestionnaireCommand(connection, transaction, @"
                    DELETE FROM Declencheur
                    WHERE idQuestionSource IN (
                        SELECT idQuestion FROM Question WHERE idQuestionnaire = @id);", id);

                ExecuteQuestionnaireCommand(connection, transaction,
                    "DELETE FROM Question WHERE idQuestionnaire = @id;", id);

                using (SqliteCommand deleteQuestionnaire = connection.CreateCommand())
                {
                    deleteQuestionnaire.Transaction = transaction;
                    deleteQuestionnaire.CommandText = @"DELETE FROM Questionnaire
                        WHERE idQuestionnaire = @id
                          AND EXISTS (SELECT 1 FROM Niveau n
                                      WHERE n.idNiveau = Questionnaire.idNiveau
                                        AND n.idEnseignant = @teacher);";
                    deleteQuestionnaire.Parameters.AddWithValue("@id", id);
                    deleteQuestionnaire.Parameters.AddWithValue("@teacher", teacher);

                    if (deleteQuestionnaire.ExecuteNonQuery() != 1)
                    {
                        throw new InvalidOperationException(
                            "The questionnaire no longer exists in the active teacher workspace.");
                    }
                }

                transaction.Commit();
                return true;
            }
            catch (Exception exception)
            {
                if (transaction != null)
                {
                    try
                    {
                        transaction.Rollback();
                    }
                    catch (Exception rollbackException)
                    {
                        Debug.LogWarning("[QuestionnaireService] Rollback also failed: " + rollbackException.Message);
                    }
                }

                Debug.LogWarning("[QuestionnaireService] Questionnaire deletion was aborted and rolled back: " +
                                 exception.Message);
                return false;
            }
            finally
            {
                if (transaction != null)
                    transaction.Dispose();
            }
        }
    }

    private static long CountRows(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        int questionnaireId,
        int? teacherId = null)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("@id", questionnaireId);
            if (teacherId.HasValue)
                command.Parameters.AddWithValue("@teacher", teacherId.Value);

            return Convert.ToInt64(command.ExecuteScalar());
        }
    }

    private static int ExecuteQuestionnaireCommand(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        int questionnaireId,
        int? teacherId = null)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("@id", questionnaireId);
            if (teacherId.HasValue)
                command.Parameters.AddWithValue("@teacher", teacherId.Value);

            return command.ExecuteNonQuery();
        }
    }
}
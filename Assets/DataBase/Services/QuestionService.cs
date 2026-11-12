using System;
using Microsoft.Data.Sqlite;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class QuestionService
{
    private readonly string connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
    public List<S_Questions> GetQuestionsByQuestionnaire(int idQuestionnaire)
    {
        List<S_Questions> items=new List<S_Questions>();int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0)return items;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"SELECT x.idQuestion,x.texte,x.ordre,x.idQuestionnaire FROM Question x JOIN Questionnaire quiz ON quiz.idQuestionnaire=x.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE x.idQuestionnaire=@id AND n.idEnseignant=@teacher AND COALESCE(x.typeQuestion,'Principale')='Principale' ORDER BY x.ordre;";q.Parameters.AddWithValue("@id",idQuestionnaire);q.Parameters.AddWithValue("@teacher",teacher);using(SqliteDataReader r=q.ExecuteReader())while(r.Read())items.Add(new S_Questions{IdQuestion=r.GetInt32(0),Texte=r.IsDBNull(1)?string.Empty:r.GetString(1),Ordre=r.GetInt32(2),IdQuestionnaire=r.GetInt32(3)});}}
        return items;
    }
    public List<S_Questions> GetQuestionsForStudent(int idQuestionnaire)
    {
        List<S_Questions> items = new List<S_Questions>();
        int studentId = SessionEtudiant.Id;
        if (!SessionEtudiant.EstConnecte || studentId <= 0) return items;

        const string sql = @"
            SELECT x.idQuestion, x.texte, x.ordre, x.idQuestionnaire, COALESCE(x.typeQuestion, 'Principale')
            FROM Etudiant e
            JOIN Niveau n ON n.idNiveau = e.idNiveau_Actuel AND n.idEnseignant = e.idEnseignant
            JOIN Questionnaire quiz ON quiz.idNiveau = n.idNiveau
            JOIN Question x ON x.idQuestionnaire = quiz.idQuestionnaire
            WHERE e.idEtudiant = @student
              AND (@quiz <= 0 OR quiz.idQuestionnaire = @quiz)
            ORDER BY quiz.idQuestionnaire, x.ordre;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@student", studentId);
                command.Parameters.AddWithValue("@quiz", idQuestionnaire);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        items.Add(new S_Questions
                        {
                            IdQuestion = reader.GetInt32(0),
                            Texte = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            Ordre = reader.GetInt32(2),
                            IdQuestionnaire = reader.GetInt32(3),
                            TypeQuestion = reader.IsDBNull(4) ? "Principale" : reader.GetString(4)
                        });
                    }
                }
            }
        }
        return items;
    }
    public List<S_Questions> GetQuestionDestinationOptions(int idQuestionnaire, int excludedQuestionId)
    {
        List<S_Questions> items = new List<S_Questions>();
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0) return items;

        const string sql = @"
            SELECT q.idQuestion, q.texte, q.ordre, q.idQuestionnaire,
                   COALESCE(q.typeQuestion, 'Principale')
            FROM Question q
            JOIN Questionnaire quiz ON quiz.idQuestionnaire = q.idQuestionnaire
            JOIN Niveau n ON n.idNiveau = quiz.idNiveau
            WHERE q.idQuestionnaire = @questionnaire
              AND q.idQuestion <> @excluded AND n.idEnseignant = @teacher
              AND COALESCE(q.typeQuestion, 'Principale') = 'Rebond'
            ORDER BY CASE COALESCE(q.typeQuestion, 'Principale')
                         WHEN 'Principale' THEN 0 ELSE 1 END, q.ordre, q.idQuestion;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                command.Parameters.AddWithValue("@excluded", excludedQuestionId);
                command.Parameters.AddWithValue("@teacher", teacher);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                        items.Add(new S_Questions
                        {
                            IdQuestion = reader.GetInt32(0),
                            Texte = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            Ordre = reader.GetInt32(2),
                            IdQuestionnaire = reader.GetInt32(3),
                            TypeQuestion = reader.IsDBNull(4) ? "Principale" : reader.GetString(4)
                        });
                }
            }
        }
        return items;
    }
    public S_Questions GetQuestionById(int idQuestion, int idQuestionnaire)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0 || idQuestion <= 0) return null;

        const string sql = @"
            SELECT q.idQuestion, q.texte, q.ordre, q.idQuestionnaire,
                   COALESCE(q.typeQuestion, 'Principale')
            FROM Question q
            JOIN Questionnaire quiz ON quiz.idQuestionnaire = q.idQuestionnaire
            JOIN Niveau n ON n.idNiveau = quiz.idNiveau
            WHERE q.idQuestion = @question
              AND (@questionnaire <= 0 OR q.idQuestionnaire = @questionnaire)
              AND n.idEnseignant = @teacher
            LIMIT 1;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@question", idQuestion);
                command.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                command.Parameters.AddWithValue("@teacher", teacher);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    return new S_Questions
                    {
                        IdQuestion = reader.GetInt32(0),
                        Texte = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                        Ordre = reader.GetInt32(2),
                        IdQuestionnaire = reader.GetInt32(3),
                        TypeQuestion = reader.IsDBNull(4) ? "Principale" : reader.GetString(4)
                    };
                }
            }
        }
    }
    public bool AddQuestion(string texte,int ordre,int idQuestionnaire)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||string.IsNullOrWhiteSpace(texte))return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"INSERT INTO Question(texte,ordre,idQuestionnaire) SELECT @text,@order,quiz.idQuestionnaire FROM Questionnaire quiz JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE quiz.idQuestionnaire=@quiz AND n.idEnseignant=@teacher;";q.Parameters.AddWithValue("@text",texte.Trim());q.Parameters.AddWithValue("@order",ordre);q.Parameters.AddWithValue("@quiz",idQuestionnaire);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
    public bool UpdateQuestion(S_Questions item)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||item==null||string.IsNullOrWhiteSpace(item.Texte))return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"UPDATE Question SET texte=@text,ordre=@order,idQuestionnaire=@quiz WHERE idQuestion=@id AND EXISTS(SELECT 1 FROM Questionnaire old JOIN Niveau n ON n.idNiveau=old.idNiveau WHERE old.idQuestionnaire=Question.idQuestionnaire AND n.idEnseignant=@teacher) AND EXISTS(SELECT 1 FROM Questionnaire target JOIN Niveau n ON n.idNiveau=target.idNiveau WHERE target.idQuestionnaire=@quiz AND n.idEnseignant=@teacher);";q.Parameters.AddWithValue("@text",item.Texte.Trim());q.Parameters.AddWithValue("@order",item.Ordre);q.Parameters.AddWithValue("@quiz",item.IdQuestionnaire);q.Parameters.AddWithValue("@id",item.IdQuestion);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
    public bool UpdateReboundQuestionText(int idQuestion, int idQuestionnaire, string texte)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0 || idQuestion <= 0 || idQuestionnaire <= 0 || string.IsNullOrWhiteSpace(texte))
            return false;

        const string sql = @"
            UPDATE Question
            SET texte = @text
            WHERE idQuestion = @question
              AND idQuestionnaire = @questionnaire
              AND COALESCE(typeQuestion, 'Principale') = 'Rebond'
              AND EXISTS (
                  SELECT 1
                  FROM Questionnaire quiz
                  JOIN Niveau level ON level.idNiveau = quiz.idNiveau
                  WHERE quiz.idQuestionnaire = Question.idQuestionnaire
                    AND level.idEnseignant = @teacher
              );";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@text", texte.Trim());
                command.Parameters.AddWithValue("@question", idQuestion);
                command.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                command.Parameters.AddWithValue("@teacher", teacher);
                return command.ExecuteNonQuery() == 1;
            }
        }
    }

    public bool DeleteQuestion(int id)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0 || id <= 0)
            return false;

        const string buildTreeSql = @"
            WITH RECURSIVE question_tree(idQuestion) AS (
                SELECT question.idQuestion
                FROM Question question
                JOIN Questionnaire quiz ON quiz.idQuestionnaire = question.idQuestionnaire
                JOIN Niveau level ON level.idNiveau = quiz.idNiveau
                WHERE question.idQuestion = @root
                  AND level.idEnseignant = @teacher
                UNION
                SELECT destination.idQuestion
                FROM question_tree parent
                JOIN Declencheur edge ON edge.idQuestionSource = parent.idQuestion
                JOIN Question destination ON destination.idQuestion = edge.idQuestionDestination
                JOIN Questionnaire quiz ON quiz.idQuestionnaire = destination.idQuestionnaire
                JOIN Niveau level ON level.idNiveau = quiz.idNiveau
                WHERE destination.idQuestionnaire = (
                    SELECT root.idQuestionnaire FROM Question root WHERE root.idQuestion = @root
                )
                  AND COALESCE(destination.typeQuestion, 'Principale') = 'Rebond'
                  AND level.idEnseignant = @teacher
            )
            INSERT OR IGNORE INTO _QuestionDeleteTree(idQuestion)
            SELECT idQuestion FROM question_tree;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteTransaction transaction = connection.BeginTransaction())
            {
                try
                {
                    using (SqliteCommand createTree = connection.CreateCommand())
                    {
                        createTree.Transaction = transaction;
                        createTree.CommandText = "CREATE TEMP TABLE _QuestionDeleteTree(idQuestion INTEGER PRIMARY KEY);";
                        createTree.ExecuteNonQuery();
                    }

                    using (SqliteCommand buildTree = connection.CreateCommand())
                    {
                        buildTree.Transaction = transaction;
                        buildTree.CommandText = buildTreeSql;
                        buildTree.Parameters.AddWithValue("@root", id);
                        buildTree.Parameters.AddWithValue("@teacher", teacher);
                        buildTree.ExecuteNonQuery();
                    }

                    using (SqliteCommand countTree = connection.CreateCommand())
                    {
                        countTree.Transaction = transaction;
                        countTree.CommandText = "SELECT COUNT(*) FROM _QuestionDeleteTree;";
                        if (System.Convert.ToInt32(countTree.ExecuteScalar()) == 0)
                            return false;
                    }

                    // Never delete student results: refuse when answers or detected keywords reference these questions.
                    using (SqliteCommand results = connection.CreateCommand())
                    {
                        results.Transaction = transaction;
                        results.CommandText = @"SELECT
                              (SELECT COUNT(*) FROM ReponseTentative WHERE idQuestion IN (SELECT idQuestion FROM _QuestionDeleteTree))
                            + (SELECT COUNT(*) FROM TriggersDeclenchesEtudiant WHERE idQuestion IN (SELECT idQuestion FROM _QuestionDeleteTree));";
                        if (System.Convert.ToInt64(results.ExecuteScalar()) > 0)
                        {
                            UnityEngine.Debug.LogWarning("[QUESTION] Deletion refused: student results reference this question.");
                            return false;
                        }
                    }

                    ExecuteTreeDelete(connection, transaction, @"
                        DELETE FROM MotDeclencheur
                        WHERE idDeclencheur IN (
                            SELECT edge.idDeclencheur
                            FROM Declencheur edge
                            JOIN _QuestionDeleteTree tree ON tree.idQuestion = edge.idQuestionSource
                        );");
                    ExecuteTreeDelete(connection, transaction, @"
                        DELETE FROM QuestionnaireQuestion
                        WHERE idQuestion IN (SELECT idQuestion FROM _QuestionDeleteTree);");
                    ExecuteTreeDelete(connection, transaction, @"
                        DELETE FROM ReponseTentative
                        WHERE idQuestion IN (SELECT idQuestion FROM _QuestionDeleteTree);");
                    ExecuteTreeDelete(connection, transaction, @"
                        DELETE FROM TriggersDeclenchesEtudiant
                        WHERE idQuestion IN (SELECT idQuestion FROM _QuestionDeleteTree);");
                    using (SqliteCommand detachIncomingTriggers = connection.CreateCommand())
                    {
                        detachIncomingTriggers.Transaction = transaction;
                        detachIncomingTriggers.CommandText = @"
                            UPDATE Declencheur
                            SET idQuestionDestination = NULL
                            WHERE idQuestionDestination IN (SELECT idQuestion FROM _QuestionDeleteTree)
                              AND idQuestionSource NOT IN (SELECT idQuestion FROM _QuestionDeleteTree)
                              AND EXISTS (
                                  SELECT 1
                                  FROM Question source
                                  JOIN Questionnaire sourceQuiz ON sourceQuiz.idQuestionnaire = source.idQuestionnaire
                                  JOIN Niveau sourceLevel ON sourceLevel.idNiveau = sourceQuiz.idNiveau
                                  WHERE source.idQuestion = Declencheur.idQuestionSource
                                    AND source.idQuestionnaire = (
                                        SELECT root.idQuestionnaire FROM Question root WHERE root.idQuestion = @root
                                    )
                                    AND sourceLevel.idEnseignant = @teacher
                              );";
                        detachIncomingTriggers.Parameters.AddWithValue("@root", id);
                        detachIncomingTriggers.Parameters.AddWithValue("@teacher", teacher);
                        detachIncomingTriggers.ExecuteNonQuery();
                    }
                    ExecuteTreeDelete(connection, transaction, @"
                        DELETE FROM Declencheur
                        WHERE idQuestionSource IN (SELECT idQuestion FROM _QuestionDeleteTree);");

                    int deletedQuestions;
                    using (SqliteCommand deleteQuestions = connection.CreateCommand())
                    {
                        deleteQuestions.Transaction = transaction;
                        deleteQuestions.CommandText = @"
                            DELETE FROM Question
                            WHERE idQuestion IN (SELECT idQuestion FROM _QuestionDeleteTree);";
                        deletedQuestions = deleteQuestions.ExecuteNonQuery();
                    }

                    ExecuteTreeDelete(connection, transaction, "DROP TABLE _QuestionDeleteTree;");
                    transaction.Commit();
                    return deletedQuestions > 0;
                }
                catch (System.Exception exception)
                {
                    try { transaction.Rollback(); }
                    catch (System.Exception rollbackException) { Debug.LogWarning("[QUESTION DELETE] Rollback failed: " + rollbackException); }
                    Debug.LogError("[QUESTION DELETE] Recursive delete failed for question " + id + ": " + exception);
                    return false;
                }
            }
        }
    }

    private static void ExecuteTreeDelete(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }
}
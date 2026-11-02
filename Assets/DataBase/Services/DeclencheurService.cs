using Microsoft.Data.Sqlite;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class DeclencheurService
{
    private readonly string connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
    private const string OwnedQuestion = "EXISTS(SELECT 1 FROM Question q JOIN Questionnaire quiz ON quiz.idQuestionnaire=q.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE q.idQuestion=@question AND n.idEnseignant=@teacher)";
    public List<S_Declencheur> GetDeclencheursByQuestion(int idQuestion)
    {
        List<S_Declencheur> list=new List<S_Declencheur>();int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0)return list;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"SELECT d.idDeclencheur,d.motCle,d.points,d.idQuestionSource,d.idQuestionDestination,COALESCE(destination.texte,'') FROM Declencheur d JOIN Question x ON x.idQuestion=d.idQuestionSource LEFT JOIN Question destination ON destination.idQuestion=d.idQuestionDestination JOIN Questionnaire quiz ON quiz.idQuestionnaire=x.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE d.idQuestionSource=@question AND n.idEnseignant=@teacher ORDER BY d.idDeclencheur;";q.Parameters.AddWithValue("@question",idQuestion);q.Parameters.AddWithValue("@teacher",teacher);using(SqliteDataReader r=q.ExecuteReader())while(r.Read())list.Add(new S_Declencheur{IdDeclencheur=r.GetInt32(0),MotCle=r.IsDBNull(1)?string.Empty:r.GetString(1),Points=r.IsDBNull(2)?0:r.GetInt32(2),IdQuestionSource=r.GetInt32(3),IdQuestionDestination=r.IsDBNull(4)?(int?)null:r.GetInt32(4),TexteQuestionDestination=r.IsDBNull(5)?string.Empty:r.GetString(5)});}}
        return list;
    }
    public bool AddDeclencheur(string motCle,int points,int idQuestionSource,int? idQuestionDestination)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||string.IsNullOrWhiteSpace(motCle))return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"INSERT INTO Declencheur(motCle,points,idQuestionSource,idQuestionDestination) SELECT @word,@points,@source,@destination WHERE " + OwnedQuestion + " AND (@destination IS NULL OR EXISTS(SELECT 1 FROM Question q JOIN Questionnaire quiz ON quiz.idQuestionnaire=q.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE q.idQuestion=@destination AND n.idEnseignant=@teacher));";q.Parameters.AddWithValue("@word",motCle.Trim());q.Parameters.AddWithValue("@points",points);q.Parameters.AddWithValue("@source",idQuestionSource);q.Parameters.AddWithValue("@question",idQuestionSource);q.Parameters.AddWithValue("@destination",(object)idQuestionDestination??System.DBNull.Value);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
    public bool AddDeclencheurWithNewReboundQuestion(string motCle, int points, int idQuestionSource, int idQuestionnaire, string reboundQuestionText)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0 || idQuestionSource <= 0 || idQuestionnaire <= 0 ||
            string.IsNullOrWhiteSpace(motCle) || string.IsNullOrWhiteSpace(reboundQuestionText))
            return false;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteTransaction transaction = connection.BeginTransaction())
            {
                using (SqliteCommand createQuestion = connection.CreateCommand())
                {
                    createQuestion.Transaction = transaction;
                    createQuestion.CommandText = @"
                        INSERT INTO Question(texte, ordre, idQuestionnaire, typeQuestion)
                        SELECT @text,
                               COALESCE((SELECT MAX(q.ordre) + 1 FROM Question q
                                         WHERE q.idQuestionnaire = @questionnaire), 0),
                               @questionnaire, 'Rebond'
                        WHERE EXISTS (
                            SELECT 1 FROM Question source
                            JOIN Questionnaire quiz ON quiz.idQuestionnaire = source.idQuestionnaire
                            JOIN Niveau n ON n.idNiveau = quiz.idNiveau
                            WHERE source.idQuestion = @source
                              AND source.idQuestionnaire = @questionnaire
                              AND n.idEnseignant = @teacher);";
                    createQuestion.Parameters.AddWithValue("@text", reboundQuestionText.Trim());
                    createQuestion.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                    createQuestion.Parameters.AddWithValue("@source", idQuestionSource);
                    createQuestion.Parameters.AddWithValue("@teacher", teacher);
                    if (createQuestion.ExecuteNonQuery() != 1) return false;
                }

                int reboundQuestionId;
                using (SqliteCommand idCommand = connection.CreateCommand())
                {
                    idCommand.Transaction = transaction;
                    idCommand.CommandText = "SELECT last_insert_rowid();";
                    reboundQuestionId = System.Convert.ToInt32(idCommand.ExecuteScalar());
                }

                using (SqliteCommand createTrigger = connection.CreateCommand())
                {
                    createTrigger.Transaction = transaction;
                    createTrigger.CommandText = @"
                        INSERT INTO Declencheur(motCle, points, idQuestionSource, idQuestionDestination)
                        SELECT @word, @points, @source, @destination
                        WHERE " + OwnedQuestion + @"
                          AND EXISTS (SELECT 1 FROM Question d
                                      WHERE d.idQuestion = @destination
                                        AND d.idQuestionnaire = @questionnaire
                                        AND d.typeQuestion = 'Rebond');";
                    createTrigger.Parameters.AddWithValue("@word", motCle.Trim());
                    createTrigger.Parameters.AddWithValue("@points", points);
                    createTrigger.Parameters.AddWithValue("@source", idQuestionSource);
                    createTrigger.Parameters.AddWithValue("@question", idQuestionSource);
                    createTrigger.Parameters.AddWithValue("@destination", reboundQuestionId);
                    createTrigger.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                    createTrigger.Parameters.AddWithValue("@teacher", teacher);
                    if (createTrigger.ExecuteNonQuery() != 1) return false;
                }

                transaction.Commit();
                return true;
            }
        }
    }
    public bool UpdateDeclencheur(S_Declencheur item)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||item==null||string.IsNullOrWhiteSpace(item.MotCle))return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"UPDATE Declencheur SET motCle=@word,points=@points,idQuestionSource=@source,idQuestionDestination=@destination WHERE idDeclencheur=@id AND " + OwnedQuestion + " AND (@destination IS NULL OR EXISTS(SELECT 1 FROM Question q JOIN Questionnaire quiz ON quiz.idQuestionnaire=q.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE q.idQuestion=@destination AND n.idEnseignant=@teacher));";q.Parameters.AddWithValue("@word",item.MotCle.Trim());q.Parameters.AddWithValue("@points",item.Points);q.Parameters.AddWithValue("@source",item.IdQuestionSource);q.Parameters.AddWithValue("@destination",(object)item.IdQuestionDestination??System.DBNull.Value);q.Parameters.AddWithValue("@id",item.IdDeclencheur);q.Parameters.AddWithValue("@question",item.IdQuestionSource);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
    public bool DeleteDeclencheur(int id)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        if (teacher <= 0 || id <= 0)
            return false;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteTransaction transaction = connection.BeginTransaction())
            {
                using (SqliteCommand verify = connection.CreateCommand())
                {
                    verify.Transaction = transaction;
                    verify.CommandText = @"
                        SELECT COUNT(*)
                        FROM Declencheur edge
                        JOIN Question question ON question.idQuestion = edge.idQuestionSource
                        JOIN Questionnaire quiz ON quiz.idQuestionnaire = question.idQuestionnaire
                        JOIN Niveau level ON level.idNiveau = quiz.idNiveau
                        WHERE edge.idDeclencheur = @id AND level.idEnseignant = @teacher;";
                    verify.Parameters.AddWithValue("@id", id);
                    verify.Parameters.AddWithValue("@teacher", teacher);
                    if (System.Convert.ToInt32(verify.ExecuteScalar()) != 1)
                        return false;
                }

                try
                {
                    using (SqliteCommand deleteWords = connection.CreateCommand())
                    {
                        deleteWords.Transaction = transaction;
                        deleteWords.CommandText = "DELETE FROM MotDeclencheur WHERE idDeclencheur = @id;";
                        deleteWords.Parameters.AddWithValue("@id", id);
                        deleteWords.ExecuteNonQuery();
                    }

                    using (SqliteCommand deleteTrigger = connection.CreateCommand())
                    {
                        deleteTrigger.Transaction = transaction;
                        deleteTrigger.CommandText = @"
                            DELETE FROM Declencheur
                            WHERE idDeclencheur = @id
                              AND EXISTS (
                                  SELECT 1 FROM Question question
                                  JOIN Questionnaire quiz ON quiz.idQuestionnaire = question.idQuestionnaire
                                  JOIN Niveau level ON level.idNiveau = quiz.idNiveau
                                  WHERE question.idQuestion = Declencheur.idQuestionSource
                                    AND level.idEnseignant = @teacher
                              );";
                        deleteTrigger.Parameters.AddWithValue("@id", id);
                        deleteTrigger.Parameters.AddWithValue("@teacher", teacher);
                        if (deleteTrigger.ExecuteNonQuery() != 1)
                            return false;
                    }

                    transaction.Commit();
                    return true;
                }
                catch (System.Exception exception)
                {
                    try { transaction.Rollback(); }
                    catch (System.Exception rollbackException) { Debug.LogWarning("[TRIGGER DELETE] Rollback failed: " + rollbackException); }
                    Debug.LogError("[TRIGGER DELETE] Could not delete trigger " + id + ": " + exception);
                    return false;
                }
            }
        }
    }
}
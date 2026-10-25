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
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"SELECT x.idQuestion,x.texte,x.ordre,x.idQuestionnaire FROM Question x JOIN Questionnaire quiz ON quiz.idQuestionnaire=x.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE x.idQuestionnaire=@id AND n.idEnseignant=@teacher ORDER BY x.ordre;";q.Parameters.AddWithValue("@id",idQuestionnaire);q.Parameters.AddWithValue("@teacher",teacher);using(SqliteDataReader r=q.ExecuteReader())while(r.Read())items.Add(new S_Questions{IdQuestion=r.GetInt32(0),Texte=r.IsDBNull(1)?string.Empty:r.GetString(1),Ordre=r.GetInt32(2),IdQuestionnaire=r.GetInt32(3)});}}
        return items;
    }
    public List<S_Questions> GetQuestionsForStudent(int idQuestionnaire)
    {
        List<S_Questions> items = new List<S_Questions>();
        int studentId = SessionEtudiant.Id;
        if (!SessionEtudiant.EstConnecte || studentId <= 0) return items;

        const string sql = @"
            SELECT x.idQuestion, x.texte, x.ordre, x.idQuestionnaire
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
                            IdQuestionnaire = reader.GetInt32(3)
                        });
                    }
                }
            }
        }
        return items;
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
    public bool DeleteQuestion(int id)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0)return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"DELETE FROM Question WHERE idQuestion=@id AND EXISTS(SELECT 1 FROM Questionnaire quiz JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE quiz.idQuestionnaire=Question.idQuestionnaire AND n.idEnseignant=@teacher);";q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
}
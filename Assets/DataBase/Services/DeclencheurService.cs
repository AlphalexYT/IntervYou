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
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"SELECT d.idDeclencheur,d.motCle,d.points,d.idQuestionSource,d.idQuestionDestination FROM Declencheur d JOIN Question x ON x.idQuestion=d.idQuestionSource JOIN Questionnaire quiz ON quiz.idQuestionnaire=x.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE d.idQuestionSource=@question AND n.idEnseignant=@teacher;";q.Parameters.AddWithValue("@question",idQuestion);q.Parameters.AddWithValue("@teacher",teacher);using(SqliteDataReader r=q.ExecuteReader())while(r.Read())list.Add(new S_Declencheur{IdDeclencheur=r.GetInt32(0),MotCle=r.IsDBNull(1)?string.Empty:r.GetString(1),Points=r.IsDBNull(2)?0:r.GetInt32(2),IdQuestionSource=r.GetInt32(3),IdQuestionDestination=r.IsDBNull(4)?(int?)null:r.GetInt32(4)});}}
        return list;
    }
    public bool AddDeclencheur(string motCle,int points,int idQuestionSource,int? idQuestionDestination)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||string.IsNullOrWhiteSpace(motCle))return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"INSERT INTO Declencheur(motCle,points,idQuestionSource,idQuestionDestination) SELECT @word,@points,@source,@destination WHERE " + OwnedQuestion + " AND (@destination IS NULL OR EXISTS(SELECT 1 FROM Question q JOIN Questionnaire quiz ON quiz.idQuestionnaire=q.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE q.idQuestion=@destination AND n.idEnseignant=@teacher));";q.Parameters.AddWithValue("@word",motCle.Trim());q.Parameters.AddWithValue("@points",points);q.Parameters.AddWithValue("@source",idQuestionSource);q.Parameters.AddWithValue("@question",idQuestionSource);q.Parameters.AddWithValue("@destination",(object)idQuestionDestination??System.DBNull.Value);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
    public bool UpdateDeclencheur(S_Declencheur item)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||item==null||string.IsNullOrWhiteSpace(item.MotCle))return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"UPDATE Declencheur SET motCle=@word,points=@points,idQuestionSource=@source,idQuestionDestination=@destination WHERE idDeclencheur=@id AND " + OwnedQuestion + " AND (@destination IS NULL OR EXISTS(SELECT 1 FROM Question q JOIN Questionnaire quiz ON quiz.idQuestionnaire=q.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE q.idQuestion=@destination AND n.idEnseignant=@teacher));";q.Parameters.AddWithValue("@word",item.MotCle.Trim());q.Parameters.AddWithValue("@points",item.Points);q.Parameters.AddWithValue("@source",item.IdQuestionSource);q.Parameters.AddWithValue("@destination",(object)item.IdQuestionDestination??System.DBNull.Value);q.Parameters.AddWithValue("@id",item.IdDeclencheur);q.Parameters.AddWithValue("@question",item.IdQuestionSource);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
    public bool DeleteDeclencheur(int id)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0)return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"DELETE FROM Declencheur WHERE idDeclencheur=@id AND EXISTS(SELECT 1 FROM Question x JOIN Questionnaire quiz ON quiz.idQuestionnaire=x.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE x.idQuestion=Declencheur.idQuestionSource AND n.idEnseignant=@teacher);";q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
}
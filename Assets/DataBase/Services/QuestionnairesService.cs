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
        List<S_Questionnaire> list = new List<S_Questionnaire>(); int teacher = TeacherSession.CurrentTeacherId; if (teacher <= 0) return list;
        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys(); using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT q.idQuestionnaire,q.titre,q.description,q.idNiveau FROM Questionnaire q JOIN Niveau n ON n.idNiveau=q.idNiveau
                    WHERE q.idNiveau=@level AND n.idEnseignant=@teacher ORDER BY q.titre;";
                command.Parameters.AddWithValue("@level", idNiveau); command.Parameters.AddWithValue("@teacher", teacher);
                using (SqliteDataReader reader = command.ExecuteReader()) while (reader.Read()) list.Add(new S_Questionnaire { IdQuestionnaire=reader.GetInt32(0), Titre=reader.IsDBNull(1)?string.Empty:reader.GetString(1), Description=reader.IsDBNull(2)?string.Empty:reader.GetString(2), IdNiveau=reader.GetInt32(3) });
            }
        }
        return list;
    }
    public int GetQuestionCountByQuestionnaire(int idQuestionnaire)
    {
        int teacher=TeacherSession.CurrentTeacherId; if(teacher<=0)return 0;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"SELECT COUNT(*) FROM Question x JOIN Questionnaire quiz ON quiz.idQuestionnaire=x.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE quiz.idQuestionnaire=@id AND n.idEnseignant=@teacher;";q.Parameters.AddWithValue("@id",idQuestionnaire);q.Parameters.AddWithValue("@teacher",teacher);return Convert.ToInt32(q.ExecuteScalar());}}
    }
    public bool AddQuestionnaire(string titre,string description,int idNiveau)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||string.IsNullOrWhiteSpace(titre))return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"INSERT INTO Questionnaire(titre,description,idNiveau) SELECT @title,@description,idNiveau FROM Niveau WHERE idNiveau=@level AND idEnseignant=@teacher;";q.Parameters.AddWithValue("@title",titre.Trim());q.Parameters.AddWithValue("@description",description??string.Empty);q.Parameters.AddWithValue("@level",idNiveau);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
    public bool UpdateQuestionnaire(S_Questionnaire item)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||item==null||string.IsNullOrWhiteSpace(item.Titre))return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"UPDATE Questionnaire SET titre=@title,description=@description,idNiveau=@level WHERE idQuestionnaire=@id AND EXISTS(SELECT 1 FROM Niveau n WHERE n.idNiveau=Questionnaire.idNiveau AND n.idEnseignant=@teacher) AND EXISTS(SELECT 1 FROM Niveau n WHERE n.idNiveau=@level AND n.idEnseignant=@teacher);";q.Parameters.AddWithValue("@title",item.Titre.Trim());q.Parameters.AddWithValue("@description",item.Description??string.Empty);q.Parameters.AddWithValue("@level",item.IdNiveau);q.Parameters.AddWithValue("@id",item.IdQuestionnaire);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
    public bool DeleteQuestionnaire(int id)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0)return false;
        using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText=@"DELETE FROM Questionnaire WHERE idQuestionnaire=@id AND EXISTS(SELECT 1 FROM Niveau n WHERE n.idNiveau=Questionnaire.idNiveau AND n.idEnseignant=@teacher);";q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@teacher",teacher);return q.ExecuteNonQuery()==1;}}
    }
}
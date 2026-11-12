using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
[Serializable] public class S_ExportStructure { public int IdNiveau; public string NomNiveau; public List<S_ExportQuestionnaire> Questionnaires=new List<S_ExportQuestionnaire>(); public List<S_ExportMotGlossaire> GlossaireGlobal=new List<S_ExportMotGlossaire>(); public List<S_ExportGroupe> Groupes=new List<S_ExportGroupe>(); }
[Serializable] public class S_ExportQuestionnaire { public int IdQuestionnaire; public string Titre; public string Description; public List<S_ExportQuestion> Questions=new List<S_ExportQuestion>(); }
[Serializable] public class S_ExportQuestion { public int IdQuestion; public string Texte; public string TypeQuestion; public List<S_ExportTrigger> Declencheurs=new List<S_ExportTrigger>(); }
[Serializable] public class S_ExportTrigger { public string MotCle; public int Points; public int IdQuestionDestination; }
[Serializable] public class S_ExportMotGlossaire { public string Mot; public string Definition; }
// Groupes du niveau : l'étudiant choisit le sien après avoir importé le devoir
[Serializable] public class S_ExportGroupe { public int IdGroupe; public string Nom; }
public class ExportExamService
{
    private readonly string connectionString="Data Source="+Path.Combine(Application.persistentDataPath,"InterviewSimulator.db");
    public bool ExportLevelToZip(S_Niveau level,string finalZipPath)
    {
        int teacher=TeacherSession.CurrentTeacherId;if(teacher<=0||level==null||string.IsNullOrWhiteSpace(finalZipPath))return false;
        try
        {
            S_ExportStructure data=new S_ExportStructure{IdNiveau=level.IdNiveau,NomNiveau=level.Nom};
            using(SqliteConnection c=new SqliteConnection(connectionString))
            {
                c.OpenWithForeignKeys();using(SqliteCommand verify=c.CreateCommand()){verify.CommandText="SELECT COUNT(*) FROM Niveau WHERE idNiveau=@level AND idEnseignant=@teacher;";verify.Parameters.AddWithValue("@level",level.IdNiveau);verify.Parameters.AddWithValue("@teacher",teacher);if(Convert.ToInt32(verify.ExecuteScalar())!=1)return false;}
                using(SqliteCommand q=c.CreateCommand()){q.CommandText="SELECT idQuestionnaire,titre,description FROM Questionnaire WHERE idNiveau=@level;";q.Parameters.AddWithValue("@level",level.IdNiveau);using(SqliteDataReader r=q.ExecuteReader())while(r.Read())data.Questionnaires.Add(new S_ExportQuestionnaire{IdQuestionnaire=r.GetInt32(0),Titre=r.GetString(1),Description=r.IsDBNull(2)?string.Empty:r.GetString(2)});}
                foreach(S_ExportQuestionnaire quiz in data.Questionnaires)
                {
                    using(SqliteCommand q=c.CreateCommand()){q.CommandText="SELECT idQuestion,texte,COALESCE(typeQuestion,'Principale') FROM Question WHERE idQuestionnaire=@quiz ORDER BY ordre;";q.Parameters.AddWithValue("@quiz",quiz.IdQuestionnaire);using(SqliteDataReader r=q.ExecuteReader())while(r.Read())quiz.Questions.Add(new S_ExportQuestion{IdQuestion=r.GetInt32(0),Texte=r.GetString(1),TypeQuestion=r.IsDBNull(2)?"Principale":r.GetString(2)});}
                    foreach(S_ExportQuestion question in quiz.Questions)using(SqliteCommand q=c.CreateCommand()){q.CommandText="SELECT d.motCle,d.points,COALESCE(d.idQuestionDestination,0) FROM Declencheur d JOIN Question x ON x.idQuestion=d.idQuestionSource JOIN Questionnaire z ON z.idQuestionnaire=x.idQuestionnaire JOIN Niveau n ON n.idNiveau=z.idNiveau WHERE d.idQuestionSource=@question AND n.idEnseignant=@teacher ORDER BY d.idDeclencheur;";q.Parameters.AddWithValue("@question",question.IdQuestion);q.Parameters.AddWithValue("@teacher",teacher);using(SqliteDataReader r=q.ExecuteReader())while(r.Read())question.Declencheurs.Add(new S_ExportTrigger{MotCle=r.GetString(0),Points=r.GetInt32(1),IdQuestionDestination=r.GetInt32(2)});}
                }
                using(SqliteCommand q=c.CreateCommand()){q.CommandText="SELECT m.mot,m.definition FROM MotGlossaire m JOIN Glossaire g ON g.idGlossaire=m.idGlossaire WHERE g.idEnseignant=@teacher;";q.Parameters.AddWithValue("@teacher",teacher);using(SqliteDataReader r=q.ExecuteReader())while(r.Read())data.GlossaireGlobal.Add(new S_ExportMotGlossaire{Mot=r.GetString(0),Definition=r.GetString(1)});}
            }
            // Groupes de ce niveau (créés par l'enseignant) : l'étudiant choisira le sien
            foreach(StudentGroup g in new StudentGroupService().GetGroups(level.IdNiveau))
                data.Groupes.Add(new S_ExportGroupe{IdGroupe=g.Id,Nom=g.Name});
            string temp=Path.Combine(Application.temporaryCachePath,"ExamBuild_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
            try{File.WriteAllText(Path.Combine(temp,"exam_catalog.json"),JsonUtility.ToJson(data,true));if(File.Exists(finalZipPath))File.Delete(finalZipPath);ZipFile.CreateFromDirectory(temp,finalZipPath);}finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
            return true;
        }
        catch(Exception ex){Debug.LogError("[ExportExam] Export failed: "+ex.Message);return false;}
    }
}

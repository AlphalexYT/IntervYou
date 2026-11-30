using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using UnityEngine;

// Content of exam_catalog.json, the file inside the exam .zip given to the students.
// The student path reads the same field names (TableauBordController): don't rename them.
[Serializable] public class S_ExportStructure
{
    public int IdNiveau;
    public string NomNiveau;
    public List<S_ExportQuestionnaire> Questionnaires = new List<S_ExportQuestionnaire>();
    public List<S_ExportMotGlossaire> GlossaireGlobal = new List<S_ExportMotGlossaire>();
    public List<S_ExportGroupe> Groupes = new List<S_ExportGroupe>(); // the student chooses their group
}
[Serializable] public class S_ExportQuestionnaire { public int IdQuestionnaire; public string Titre; public string Description; public List<S_ExportQuestion> Questions = new List<S_ExportQuestion>(); }
[Serializable] public class S_ExportQuestion { public int IdQuestion; public string Texte; public string TypeQuestion; public List<S_ExportTrigger> Declencheurs = new List<S_ExportTrigger>(); }
[Serializable] public class S_ExportTrigger { public string MotCle; public int Points; public int IdQuestionDestination; }
[Serializable] public class S_ExportMotGlossaire { public string Mot; public string Definition; }
[Serializable] public class S_ExportGroupe { public int IdGroupe; public string Nom; }

// Exports one level (questionnaires, questions, triggers, glossary, groups) as a .zip for the students.
public class ExportExamService
{
    public void ExportLevelToZip(S_Niveau level, string zipPath)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        S_ExportStructure exam = new S_ExportStructure { IdNiveau = level.IdNiveau, NomNiveau = level.Nom };

        using (SqliteConnection db = Db.Open())
        {
            exam.Questionnaires = db.Rows(
                "SELECT q.idQuestionnaire, q.titre, q.description FROM Questionnaire q JOIN Niveau n ON n.idNiveau=q.idNiveau WHERE q.idNiveau=@level AND n.idEnseignant=@teacher",
                r => new S_ExportQuestionnaire { IdQuestionnaire = r.Int(0), Titre = r.Str(1), Description = r.Str(2) },
                "@level", level.IdNiveau, "@teacher", teacher);

            foreach (S_ExportQuestionnaire questionnaire in exam.Questionnaires)
            {
                questionnaire.Questions = db.Rows(
                    "SELECT idQuestion, texte, COALESCE(typeQuestion,'Principale') FROM Question WHERE idQuestionnaire=@id ORDER BY ordre",
                    r => new S_ExportQuestion { IdQuestion = r.Int(0), Texte = r.Str(1), TypeQuestion = r.Str(2) },
                    "@id", questionnaire.IdQuestionnaire);

                foreach (S_ExportQuestion question in questionnaire.Questions)
                    question.Declencheurs = db.Rows(
                        "SELECT motCle, points, COALESCE(idQuestionDestination,0) FROM Declencheur WHERE idQuestionSource=@id ORDER BY idDeclencheur",
                        r => new S_ExportTrigger { MotCle = r.Str(0), Points = r.Int(1), IdQuestionDestination = r.Int(2) },
                        "@id", question.IdQuestion);
            }

            exam.GlossaireGlobal = db.Rows(
                "SELECT m.mot, m.definition FROM MotGlossaire m JOIN Glossaire g ON g.idGlossaire=m.idGlossaire WHERE g.idEnseignant=@teacher",
                r => new S_ExportMotGlossaire { Mot = r.Str(0), Definition = r.Str(1) },
                "@teacher", teacher);

            exam.Groupes = db.Rows("SELECT idGroupe, nom FROM Groupe WHERE idNiveau=@level AND idEnseignant=@teacher ORDER BY nom",
                r => new S_ExportGroupe { IdGroupe = r.Int(0), Nom = r.Str(1) },
                "@level", level.IdNiveau, "@teacher", teacher);
        }

        // The zip contains a single file: exam_catalog.json
        if (File.Exists(zipPath))
            File.Delete(zipPath);
        using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        using (StreamWriter writer = new StreamWriter(zip.CreateEntry("exam_catalog.json").Open()))
            writer.Write(JsonUtility.ToJson(exam, true));
    }
}

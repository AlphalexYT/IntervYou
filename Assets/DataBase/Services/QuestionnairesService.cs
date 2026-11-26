using System.Collections.Generic;
using Microsoft.Data.Sqlite;

// Questionnaires of a level (only levels of the signed-in teacher are touched).
public class QuestionnaireService
{
    private const string OwnedQuestionnaire =
        "idQuestionnaire=@id AND idNiveau IN (SELECT idNiveau FROM Niveau WHERE idEnseignant=@teacher)";

    public List<S_Questionnaire> GetQuestionnairesByLevel(int levelId)
    {
        using (SqliteConnection db = Db.Open())
            return db.Rows(@"SELECT q.idQuestionnaire, q.titre, q.description, q.idNiveau FROM Questionnaire q
                             JOIN Niveau n ON n.idNiveau = q.idNiveau
                             WHERE q.idNiveau=@level AND n.idEnseignant=@teacher ORDER BY q.titre",
                r => new S_Questionnaire { IdQuestionnaire = r.Int(0), Titre = r.Str(1), Description = r.Str(2), IdNiveau = r.Int(3) },
                "@level", levelId, "@teacher", TeacherSession.CurrentTeacherId);
    }

    public int GetQuestionCountByQuestionnaire(int questionnaireId)
    {
        using (SqliteConnection db = Db.Open())
            return (int)db.Number("SELECT COUNT(*) FROM Question WHERE idQuestionnaire=@id", "@id", questionnaireId);
    }

    public bool AddQuestionnaire(string title, string description, int levelId)
    {
        using (SqliteConnection db = Db.Open())
            return db.Exec(@"INSERT INTO Questionnaire(titre, description, idNiveau)
                             SELECT @title, @description, idNiveau FROM Niveau WHERE idNiveau=@level AND idEnseignant=@teacher",
                "@title", title, "@description", description, "@level", levelId, "@teacher", TeacherSession.CurrentTeacherId) == 1;
    }

    public bool UpdateQuestionnaire(int questionnaireId, string title, string description)
    {
        using (SqliteConnection db = Db.Open())
            return db.Exec("UPDATE Questionnaire SET titre=@title, description=@description WHERE " + OwnedQuestionnaire,
                "@title", title, "@description", description, "@id", questionnaireId, "@teacher", TeacherSession.CurrentTeacherId) == 1;
    }

    // Student submissions and attempts that use this questionnaire.
    public int CountStudentSubmissions(int questionnaireId)
    {
        using (SqliteConnection db = Db.Open())
            return (int)db.Number(@"SELECT (SELECT COUNT(*) FROM EvaluationEtudiant WHERE idQuestionnaire=@id)
                                         + (SELECT COUNT(*) FROM Tentative WHERE idQuestionnaire=@id)", "@id", questionnaireId);
    }

    // Rule: a questionnaire used by student results is never deleted (those results are history).
    // Returns null when it was deleted, otherwise the reason.
    public string TryDeleteQuestionnaire(int questionnaireId)
    {
        if (CountStudentSubmissions(questionnaireId) > 0)
            return "Student submissions use this questionnaire. It can't be deleted.";

        int teacher = TeacherSession.CurrentTeacherId;
        using (SqliteConnection db = Db.Open())
        {
            if (db.Number("SELECT COUNT(*) FROM Questionnaire WHERE " + OwnedQuestionnaire, "@id", questionnaireId, "@teacher", teacher) == 0)
                return "This questionnaire was not found.";

            db.Transaction(() =>
            {
                // Triggers first, then questions, then the questionnaire (foreign keys).
                db.Exec(@"DELETE FROM Declencheur WHERE idQuestionSource IN (SELECT idQuestion FROM Question WHERE idQuestionnaire=@id)
                          OR idQuestionDestination IN (SELECT idQuestion FROM Question WHERE idQuestionnaire=@id)", "@id", questionnaireId);
                db.Exec("DELETE FROM Question WHERE idQuestionnaire=@id", "@id", questionnaireId);
                db.Exec("DELETE FROM Questionnaire WHERE idQuestionnaire=@id", "@id", questionnaireId);
            });
        }
        return null;
    }
}

using System.Collections.Generic;
using Microsoft.Data.Sqlite;

public class LevelContentSummary
{
    public S_Niveau Level;
    public int QuestionnaireCount;
    public int QuestionCount;
}

// Levels of the signed-in teacher.
public class LevelService
{
    public List<S_Niveau> GetLevels()
    {
        using (SqliteConnection db = Db.Open())
            return db.Rows("SELECT idNiveau, nom, description, ordre FROM Niveau WHERE idEnseignant=@teacher ORDER BY ordre",
                ReadLevel, "@teacher", TeacherSession.CurrentTeacherId);
    }

    // Each level with its number of questionnaires and questions (level cards).
    public List<LevelContentSummary> GetLevelContentSummaries()
    {
        using (SqliteConnection db = Db.Open())
            return db.Rows(@"SELECT n.idNiveau, n.nom, n.description, n.ordre,
                    COUNT(DISTINCT q.idQuestionnaire), COUNT(DISTINCT qu.idQuestion)
                FROM Niveau n
                LEFT JOIN Questionnaire q ON q.idNiveau = n.idNiveau
                LEFT JOIN Question qu ON qu.idQuestionnaire = q.idQuestionnaire
                WHERE n.idEnseignant = @teacher
                GROUP BY n.idNiveau ORDER BY n.ordre",
                r => new LevelContentSummary { Level = ReadLevel(r), QuestionnaireCount = r.Int(4), QuestionCount = r.Int(5) },
                "@teacher", TeacherSession.CurrentTeacherId);
    }

    private static S_Niveau ReadLevel(SqliteDataReader r)
    {
        return new S_Niveau { IdNiveau = r.Int(0), Nom = r.Str(1), Description = r.Str(2), Ordre = r.Int(3) };
    }
}

using System.Collections.Generic;
using Microsoft.Data.Sqlite;

public class GlossaryWord
{
    public int Id;
    public string Word;
    public string Definition;
}

// Glossary of the signed-in teacher (one glossary per teacher, created with the first word).
public class GlossaryService
{
    public List<GlossaryWord> GetWords()
    {
        using (SqliteConnection db = Db.Open())
            return db.Rows(@"SELECT m.idMotGlossaire, m.mot, m.definition FROM MotGlossaire m
                             JOIN Glossaire g ON g.idGlossaire = m.idGlossaire
                             WHERE g.idEnseignant = @teacher ORDER BY m.mot COLLATE NOCASE",
                r => new GlossaryWord { Id = r.Int(0), Word = r.Str(1), Definition = r.Str(2) },
                "@teacher", TeacherSession.CurrentTeacherId);
    }

    public void AddWord(string word, string definition)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        using (SqliteConnection db = Db.Open())
        {
            int glossaryId = (int)db.Number("SELECT idGlossaire FROM Glossaire WHERE idEnseignant=@teacher LIMIT 1", "@teacher", teacher);
            if (glossaryId == 0)
            {
                db.Exec("INSERT INTO Glossaire(nom, description, idEnseignant) VALUES('My glossary', 'Teacher vocabulary', @teacher)", "@teacher", teacher);
                glossaryId = db.LastId();
            }
            db.Exec("INSERT INTO MotGlossaire(mot, definition, idGlossaire) VALUES(@word, @definition, @glossary)",
                "@word", word, "@definition", definition, "@glossary", glossaryId);
        }
    }

    public void DeleteWord(int wordId)
    {
        using (SqliteConnection db = Db.Open())
            db.Exec(@"DELETE FROM MotGlossaire WHERE idMotGlossaire=@id
                      AND idGlossaire IN (SELECT idGlossaire FROM Glossaire WHERE idEnseignant=@teacher)",
                "@id", wordId, "@teacher", TeacherSession.CurrentTeacherId);
    }
}

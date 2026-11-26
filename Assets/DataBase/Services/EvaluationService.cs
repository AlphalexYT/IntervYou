using System.Collections.Generic;
using Microsoft.Data.Sqlite;

public class Submission
{
    public int Id;
    public int StudentId;
    public string Name;
    public string Email;
    public bool IsGraded;
    public string SubmittedAt;
    public double Score;
}

public class LevelStudent
{
    public int Id;
    public string Name;
    public string Email;
}

// Lists of the Evaluations section (signed-in teacher's data only).
public class EvaluationService
{
    // Level id -> (submissions to grade, all submissions)
    public Dictionary<int, (int toGrade, int total)> GetSubmissionCountsByLevel()
    {
        var counts = new Dictionary<int, (int, int)>();
        using (SqliteConnection db = Db.Open())
            foreach (int[] row in db.Rows("SELECT idNiveau, SUM(estCorrige=0), COUNT(*) FROM EvaluationEtudiant WHERE idEnseignant=@teacher GROUP BY idNiveau",
                         r => new[] { r.Int(0), r.Int(1), r.Int(2) }, "@teacher", TeacherSession.CurrentTeacherId))
                counts[row[0]] = (row[1], row[2]);
        return counts;
    }

    public List<Submission> GetSubmissions(int levelId)
    {
        using (SqliteConnection db = Db.Open())
            return db.Rows(@"SELECT idEvaluation, COALESCE(idEtudiant,0), trim(prenomEtudiant || ' ' || nomEtudiant), courrielEtudiant,
                                    estCorrige, COALESCE(dateSoumission,''), noteAjustee
                             FROM EvaluationEtudiant WHERE idNiveau=@level AND idEnseignant=@teacher
                             ORDER BY dateSoumission DESC, nomEtudiant COLLATE NOCASE",
                r => new Submission
                {
                    Id = r.Int(0), StudentId = r.Int(1), Name = r.Str(2), Email = r.Str(3),
                    IsGraded = r.Int(4) == 1, SubmittedAt = r.Str(5), Score = r.Dbl(6)
                },
                "@level", levelId, "@teacher", TeacherSession.CurrentTeacherId);
    }

    // Students of the level: registered there, or who sent a submission there.
    public List<LevelStudent> GetStudents(int levelId)
    {
        using (SqliteConnection db = Db.Open())
            return db.Rows(@"SELECT idEtudiant, trim(prenom || ' ' || nom), courriel FROM Etudiant s
                             WHERE idEnseignant=@teacher AND (idNiveau_Actuel=@level
                                OR EXISTS (SELECT 1 FROM EvaluationEtudiant e WHERE e.idEtudiant=s.idEtudiant AND e.idNiveau=@level))
                             ORDER BY nom COLLATE NOCASE, prenom COLLATE NOCASE",
                r => new LevelStudent { Id = r.Int(0), Name = r.Str(1), Email = r.Str(2) },
                "@level", levelId, "@teacher", TeacherSession.CurrentTeacherId);
    }
}

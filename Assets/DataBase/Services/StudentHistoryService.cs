using System.Collections.Generic;
using Microsoft.Data.Sqlite;

public class StudentHistorySubmission
{
    public int EvaluationId;
    public int LevelId;
    public string LevelName;
    public string QuestionnaireTitle;
    public string SubmittedAt;
    public bool IsGraded;
    public double Score;
    public List<string> Keywords = new List<string>();   // "team (+2)"
}

public class StudentHistory
{
    public string Name;
    public string Email;
    public List<string> Groups = new List<string>();     // "Beginner ESL · Group 1"
    public List<StudentHistorySubmission> Submissions = new List<StudentHistorySubmission>(); // oldest first
}

// Every interview the teacher received from one student (read only).
public class StudentHistoryService
{
    public StudentHistory GetHistory(int studentId)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        using (SqliteConnection db = Db.Open())
        {
            var found = db.Rows("SELECT trim(prenom || ' ' || nom), courriel FROM Etudiant WHERE idEtudiant=@s AND idEnseignant=@t",
                r => new StudentHistory { Name = r.Str(0), Email = r.Str(1) }, "@s", studentId, "@t", teacher);
            if (found.Count == 0)
                return null;
            StudentHistory history = found[0];

            history.Groups = db.Rows(@"SELECT n.nom || ' · ' || g.nom FROM MembreGroupe m
                                       JOIN Groupe g ON g.idGroupe = m.idGroupe JOIN Niveau n ON n.idNiveau = g.idNiveau
                                       WHERE m.idEtudiant=@s AND g.idEnseignant=@t ORDER BY n.ordre",
                r => r.Str(0), "@s", studentId, "@t", teacher);

            history.Submissions = db.Rows(@"SELECT e.idEvaluation, e.idNiveau, n.nom, COALESCE(q.titre,''), COALESCE(e.dateSoumission,''),
                                                   e.estCorrige, e.noteAjustee
                                            FROM EvaluationEtudiant e JOIN Niveau n ON n.idNiveau = e.idNiveau
                                            LEFT JOIN Questionnaire q ON q.idQuestionnaire = e.idQuestionnaire
                                            WHERE e.idEtudiant=@s AND e.idEnseignant=@t ORDER BY e.dateSoumission, e.idEvaluation",
                r => new StudentHistorySubmission
                {
                    EvaluationId = r.Int(0), LevelId = r.Int(1), LevelName = r.Str(2), QuestionnaireTitle = r.Str(3),
                    SubmittedAt = r.Str(4), IsGraded = r.Int(5) == 1, Score = r.Dbl(6)
                },
                "@s", studentId, "@t", teacher);

            foreach (StudentHistorySubmission s in history.Submissions)
                s.Keywords = db.Rows("SELECT motCleDetecte || ' (+' || pointsGagnes || ')' FROM TriggersDeclenchesEtudiant WHERE idEvaluation=@id ORDER BY idTrack",
                    r => r.Str(0), "@id", s.EvaluationId);
            return history;
        }
    }
}

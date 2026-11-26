using System.Collections.Generic;
using Microsoft.Data.Sqlite;

public class DashboardSummary
{
    public int TotalSubmissions;
    public int Graded;
    public int ToGrade => TotalSubmissions - Graded;
    public double? AverageScore; // null while nothing is graded
    public int Students;
    public int Groups;
    public List<DashboardPendingSubmission> RecentToGrade = new List<DashboardPendingSubmission>();
}

public class DashboardPendingSubmission
{
    public int EvaluationId;
    public string StudentName;
    public int LevelId;
    public string LevelName;
    public string QuestionnaireTitle;
    public string SubmittedAt;
}

// Figures of the teacher dashboard (read only, signed-in teacher's data only).
public class DashboardService
{
    public DashboardSummary GetSummary(int recentCount)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        DashboardSummary s = new DashboardSummary();
        using (SqliteConnection db = Db.Open())
        {
            s.TotalSubmissions = (int)db.Number("SELECT COUNT(*) FROM EvaluationEtudiant WHERE idEnseignant=@t", "@t", teacher);
            s.Graded = (int)db.Number("SELECT COUNT(*) FROM EvaluationEtudiant WHERE idEnseignant=@t AND estCorrige=1", "@t", teacher);
            string average = db.Text("SELECT AVG(noteAjustee) FROM EvaluationEtudiant WHERE idEnseignant=@t AND estCorrige=1", "@t", teacher);
            s.AverageScore = average == null ? (double?)null : double.Parse(average, System.Globalization.CultureInfo.InvariantCulture);
            s.Students = (int)db.Number("SELECT COUNT(*) FROM Etudiant WHERE idEnseignant=@t", "@t", teacher);
            s.Groups = (int)db.Number("SELECT COUNT(*) FROM Groupe WHERE idEnseignant=@t", "@t", teacher);
            s.RecentToGrade = db.Rows(@"SELECT e.idEvaluation, trim(e.prenomEtudiant || ' ' || e.nomEtudiant), e.idNiveau, n.nom,
                    COALESCE(q.titre, ''), COALESCE(e.dateSoumission, '')
                FROM EvaluationEtudiant e
                JOIN Niveau n ON n.idNiveau = e.idNiveau
                LEFT JOIN Questionnaire q ON q.idQuestionnaire = e.idQuestionnaire
                WHERE e.idEnseignant = @t AND e.estCorrige = 0
                ORDER BY e.dateSoumission DESC LIMIT @limit",
                r => new DashboardPendingSubmission
                {
                    EvaluationId = r.Int(0), StudentName = r.Str(1), LevelId = r.Int(2),
                    LevelName = r.Str(3), QuestionnaireTitle = r.Str(4), SubmittedAt = r.Str(5)
                },
                "@t", teacher, "@limit", recentCount);
        }
        return s;
    }
}

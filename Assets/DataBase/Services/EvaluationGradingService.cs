using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;

// Grading of one submission, saved as JSON in EvaluationEtudiant.gradingDetails.
[Serializable] public class CriterionGradingRecord { public string id; public int score; public string comment; }

[Serializable]
public class SubmissionGradingRecord
{
    public string rubricId;
    public int rubricVersion;
    public List<CriterionGradingRecord> criteria = new List<CriterionGradingRecord>();
    public string wentWell;
    public string toImprove;
    public List<string> observations = new List<string>();
    public int total;
    public string gradedAt;

    public CriterionGradingRecord Find(string criterionId) => criteria.Find(c => c.id == criterionId);
}

// Everything shown on the grading screen and in the PDF.
public class GradingSubmission
{
    public int EvaluationId;
    public string FirstName, LastName, LevelName, QuestionnaireTitle, SubmittedAt, VideoPath, GraderName, GroupName;
    public SubmissionGradingRecord Record;                   // null while the submission is not graded
    public List<KeyValuePair<string, int>> Keywords = new List<KeyValuePair<string, int>>();
    public S_DetailsEntrevue Details;                        // questions, answers and times in the video
    public string FullName => (FirstName + " " + LastName).Trim();
}

public class EvaluationGradingService
{
    public GradingSubmission Load(int evaluationId)
    {
        using (SqliteConnection db = Db.Open())
        {
            var found = db.Rows(@"SELECT e.prenomEtudiant, e.nomEtudiant, n.nom, q.titre, e.dateSoumission, e.cheminVideo,
                                         e.gradingDetails, e.detailsEntrevue, t.prenom || ' ' || t.nom
                                  FROM EvaluationEtudiant e
                                  JOIN Niveau n ON n.idNiveau = e.idNiveau
                                  LEFT JOIN Questionnaire q ON q.idQuestionnaire = e.idQuestionnaire
                                  JOIN Enseignant t ON t.idEnseignant = e.idEnseignant
                                  WHERE e.idEvaluation=@id AND e.idEnseignant=@teacher",
                r => new GradingSubmission
                {
                    EvaluationId = evaluationId, FirstName = r.Str(0), LastName = r.Str(1), LevelName = r.Str(2),
                    QuestionnaireTitle = r.Str(3), SubmittedAt = r.Str(4), VideoPath = r.Str(5),
                    Record = r.Str(6) == "" ? null : UnityEngine.JsonUtility.FromJson<SubmissionGradingRecord>(r.Str(6)),
                    Details = S_DetailsEntrevue.DepuisJson(r.Str(7)), GraderName = r.Str(8)
                },
                "@id", evaluationId, "@teacher", TeacherSession.CurrentTeacherId);
            if (found.Count == 0)
                return null;

            GradingSubmission submission = found[0];
            submission.Keywords = db.Rows("SELECT motCleDetecte, pointsGagnes FROM TriggersDeclenchesEtudiant WHERE idEvaluation=@id ORDER BY idTrack",
                r => new KeyValuePair<string, int>(r.Str(0), r.Int(1)), "@id", evaluationId);
            submission.GroupName = new StudentGroupService().GetGroupNameForSubmission(evaluationId);
            return submission;
        }
    }

    // Checks that every criterion has a score, computes the total and saves. Returns null when saved, otherwise the error.
    public string Save(int evaluationId, EvaluationRubric rubric, Dictionary<string, int> scores, Dictionary<string, string> comments,
        string wentWell, string toImprove, List<string> observations)
    {
        SubmissionGradingRecord record = new SubmissionGradingRecord
        {
            rubricId = rubric.rubricId,
            rubricVersion = rubric.version,
            wentWell = (wentWell ?? "").Trim(),
            toImprove = (toImprove ?? "").Trim(),
            observations = observations,
            gradedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        };

        foreach (EvaluationRubric.Section section in rubric.sections)
            foreach (EvaluationRubric.Criterion criterion in section.criteria)
            {
                if (!scores.TryGetValue(criterion.id, out int score))
                    return "Score all " + rubric.CriterionCount + " criteria before saving (" + (rubric.CriterionCount - scores.Count) + " left).";
                comments.TryGetValue(criterion.id, out string comment);
                record.criteria.Add(new CriterionGradingRecord { id = criterion.id, score = score, comment = (comment ?? "").Trim() });
                record.total += score;
            }

        // Plain-text comment kept in its own column (readable without the JSON)
        string teacherComment = (record.wentWell == "" ? "" : "What went well: " + record.wentWell + "\n\n")
                              + (record.toImprove == "" ? "" : "What to improve: " + record.toImprove);

        using (SqliteConnection db = Db.Open())
            db.Exec(@"UPDATE EvaluationEtudiant SET noteAjustee=@total, commentaireEnseignant=@comment, gradingDetails=@details, estCorrige=1
                      WHERE idEvaluation=@id AND idEnseignant=@teacher",
                "@total", record.total, "@comment", teacherComment.Trim(), "@details", UnityEngine.JsonUtility.ToJson(record),
                "@id", evaluationId, "@teacher", TeacherSession.CurrentTeacherId);
        return null;
    }
}

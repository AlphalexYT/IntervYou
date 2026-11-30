using System.Collections.Generic;
using Microsoft.Data.Sqlite;

// The interview flow of a questionnaire is a tree:
//   main question -> triggers (keywords) -> each trigger may have ITS OWN follow-up question -> triggers -> ...
// Question.typeQuestion is "Principale" (main) or "Rebond" (follow-up). The student path asks a question
// as a follow-up only when a trigger points to it, so a follow-up always belongs to exactly one trigger.

public class FlowQuestion
{
    public int Id;
    public string Text;
    public bool IsMain;
    public FlowTrigger ParentTrigger;                       // null for a main question
    public List<FlowTrigger> Triggers = new List<FlowTrigger>();
}

public class FlowTrigger
{
    public int Id;
    public string Keyword;
    public int Points;
    public FlowQuestion Owner;                              // question on which the keyword is detected
    public FlowQuestion FollowUp;                           // null when there is no follow-up question
}

public class QuestionFlow
{
    public List<FlowQuestion> MainQuestions = new List<FlowQuestion>();
    public Dictionary<int, FlowQuestion> Questions = new Dictionary<int, FlowQuestion>();
    public Dictionary<int, FlowTrigger> Triggers = new Dictionary<int, FlowTrigger>();
}

// Reads and changes the flow. Every method that changes something returns null when it worked,
// otherwise the message to show.
public class QuestionFlowService
{
    public const string MainType = "Principale";
    public const string FollowUpType = "Rebond";

    public QuestionFlow Load(int questionnaireId)
    {
        QuestionFlow flow = new QuestionFlow();
        using (SqliteConnection db = Db.Open())
        {
            foreach (FlowQuestion q in db.Rows(
                "SELECT idQuestion, texte, COALESCE(typeQuestion,'Principale') FROM Question WHERE idQuestionnaire=@id ORDER BY ordre, idQuestion",
                r => new FlowQuestion { Id = r.Int(0), Text = r.Str(1), IsMain = r.Str(2) != FollowUpType },
                "@id", questionnaireId))
            {
                flow.Questions[q.Id] = q;
                if (q.IsMain)
                    flow.MainQuestions.Add(q);
            }

            db.Rows(@"SELECT d.idDeclencheur, d.motCle, d.points, d.idQuestionSource, COALESCE(d.idQuestionDestination, 0)
                      FROM Declencheur d JOIN Question q ON q.idQuestion = d.idQuestionSource
                      WHERE q.idQuestionnaire=@id ORDER BY d.idDeclencheur",
                r =>
                {
                    FlowTrigger t = new FlowTrigger { Id = r.Int(0), Keyword = r.Str(1), Points = r.Int(2) };
                    if (flow.Questions.TryGetValue(r.Int(3), out t.Owner))
                        t.Owner.Triggers.Add(t);
                    if (flow.Questions.TryGetValue(r.Int(4), out t.FollowUp))
                        t.FollowUp.ParentTrigger = t;
                    flow.Triggers[t.Id] = t;
                    return t;
                }, "@id", questionnaireId);
        }
        return flow;
    }

    // ---- Questions ----

    public string AddMainQuestion(int questionnaireId, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "Enter the question.";
        using (SqliteConnection db = Db.Open())
            InsertQuestion(db, questionnaireId, text, MainType);
        return null;
    }

    public string UpdateQuestionText(int questionId, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "Enter the question.";
        using (SqliteConnection db = Db.Open())
            db.Exec("UPDATE Question SET texte=@text WHERE idQuestion=@id", "@text", text.Trim(), "@id", questionId);
        return null;
    }

    // Moves a main question one place up (-1) or down (+1).
    public void MoveMainQuestion(QuestionFlow flow, FlowQuestion question, int direction)
    {
        List<FlowQuestion> order = flow.MainQuestions;
        int index = order.IndexOf(question);
        int target = index + direction;
        if (target < 0 || target >= order.Count)
            return;
        order[index] = order[target];
        order[target] = question;

        using (SqliteConnection db = Db.Open())
            for (int i = 0; i < order.Count; i++)
                db.Exec("UPDATE Question SET ordre=@order WHERE idQuestion=@id", "@order", i + 1, "@id", order[i].Id);
    }

    // ---- Triggers ----

    public string AddTrigger(int questionId, string keyword, int points)
    {
        string error = CheckTrigger(keyword, points);
        if (error != null)
            return error;
        using (SqliteConnection db = Db.Open())
            db.Exec("INSERT INTO Declencheur(idQuestionSource, motCle, points) VALUES(@source, @keyword, @points)",
                "@source", questionId, "@keyword", keyword.Trim(), "@points", points);
        return null;
    }

    public string UpdateTrigger(int triggerId, string keyword, int points)
    {
        string error = CheckTrigger(keyword, points);
        if (error != null)
            return error;
        using (SqliteConnection db = Db.Open())
            db.Exec("UPDATE Declencheur SET motCle=@keyword, points=@points WHERE idDeclencheur=@id",
                "@keyword", keyword.Trim(), "@points", points, "@id", triggerId);
        return null;
    }

    // Creates the follow-up question of a trigger (a trigger has at most one).
    public string AddFollowUp(int questionnaireId, FlowTrigger trigger, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "Enter the follow-up question.";
        if (trigger.FollowUp != null)
            return "This trigger already has its follow-up question.";
        using (SqliteConnection db = Db.Open())
            db.Transaction(() =>
            {
                int questionId = InsertQuestion(db, questionnaireId, text, FollowUpType);
                db.Exec("UPDATE Declencheur SET idQuestionDestination=@q WHERE idDeclencheur=@id", "@q", questionId, "@id", trigger.Id);
            });
        return null;
    }

    // ---- Deleting ----
    // A question is deleted with everything below it (its triggers and their follow-up questions).
    // Refused when imported student submissions refer to one of those questions (grading history).

    public string DeleteQuestion(FlowQuestion question)
    {
        var questions = new List<FlowQuestion>();
        var triggers = new List<FlowTrigger>();
        CollectBelow(question, questions, triggers);
        return Delete(questions, triggers, question.ParentTrigger);
    }

    public string DeleteTrigger(FlowTrigger trigger)
    {
        var questions = new List<FlowQuestion>();
        var triggers = new List<FlowTrigger> { trigger };
        if (trigger.FollowUp != null)
            CollectBelow(trigger.FollowUp, questions, triggers);
        return Delete(questions, triggers, null);
    }

    private static void CollectBelow(FlowQuestion question, List<FlowQuestion> questions, List<FlowTrigger> triggers)
    {
        questions.Add(question);
        foreach (FlowTrigger t in question.Triggers)
        {
            triggers.Add(t);
            if (t.FollowUp != null)
                CollectBelow(t.FollowUp, questions, triggers);
        }
    }

    // parentTrigger: when a follow-up question is deleted, its trigger stays (without follow-up).
    private static string Delete(List<FlowQuestion> questions, List<FlowTrigger> triggers, FlowTrigger parentTrigger)
    {
        using (SqliteConnection db = Db.Open())
        {
            foreach (FlowQuestion q in questions)
                if (db.Number("SELECT COUNT(*) FROM TriggersDeclenchesEtudiant WHERE idQuestion=@id", "@id", q.Id) > 0)
                    return "Imported student submissions use this question. It can't be deleted, to keep their grading history.";

            db.Transaction(() =>
            {
                if (parentTrigger != null)
                    db.Exec("UPDATE Declencheur SET idQuestionDestination=NULL WHERE idDeclencheur=@id", "@id", parentTrigger.Id);
                foreach (FlowTrigger t in triggers)
                    db.Exec("DELETE FROM Declencheur WHERE idDeclencheur=@id", "@id", t.Id);
                foreach (FlowQuestion q in questions)
                    db.Exec("DELETE FROM Question WHERE idQuestion=@id", "@id", q.Id);
            });
        }
        return null;
    }

    // ---- Helpers ----

    // New question at the end of the questionnaire.
    private static int InsertQuestion(SqliteConnection db, int questionnaireId, string text, string type)
    {
        db.Exec(@"INSERT INTO Question(texte, ordre, idQuestionnaire, typeQuestion)
                  VALUES(@text, (SELECT COALESCE(MAX(ordre), 0) + 1 FROM Question WHERE idQuestionnaire=@q), @q, @type)",
            "@text", text.Trim(), "@q", questionnaireId, "@type", type);
        return db.LastId();
    }

    private static string CheckTrigger(string keyword, int points)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return "Enter the keyword to detect.";
        if (points < 0)
            return "Points cannot be negative.";
        return null;
    }
}

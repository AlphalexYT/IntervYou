using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using UnityEngine;

public sealed class FlowEditResult
{
    public bool Success;
    public string Error;
    public int NewQuestionId;
    public int NewTriggerId;

    public static FlowEditResult Fail(string error) => new FlowEditResult { Success = false, Error = error };
    public static FlowEditResult Ok(int questionId = 0, int triggerId = 0) =>
        new FlowEditResult { Success = true, NewQuestionId = questionId, NewTriggerId = triggerId };
}

/// <summary>What a deletion would remove, or why it is refused. Computed from the database, never guessed.</summary>
public sealed class FlowDeletionPlan
{
    public bool Allowed;
    public string BlockReason;
    public readonly List<int> QuestionIds = new List<int>();
    public readonly List<int> TriggerIds = new List<int>();
    public int DetachedParentTriggerId;     // trigger kept without follow-up when a follow-up question is deleted
    public int LegacyKeywordRows;           // MotDeclencheur rows owned by deleted triggers (configuration, not history)
}

/// <summary>
/// Write operations of the interview-flow workspace. The business rules are enforced here, not only in the UI:
/// - a follow-up question is always created together with (or for) exactly one trigger, never linked to another one;
/// - a trigger's destination can only go from "none" to a brand-new follow-up, so no follow-up is shared or orphaned;
/// - deleting removes the whole sub-tree in one transaction and is refused when historical data (detected keywords of
///   imported submissions, attempt answers) or another branch still references a question of that sub-tree.
/// Every operation is restricted to the authenticated teacher.
/// </summary>
public class QuestionFlowEditService
{
    // Technical input limits (not business data).
    public const int MaxQuestionLength = 1000;
    public const int MaxKeywordLength = 200;

    private readonly string connectionString =
        "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    private const string MainType = QuestionFlowAnalyzer.MainQuestionType;
    private const string FollowUpType = QuestionFlowAnalyzer.FollowUpQuestionType;

    private sealed class OwnedQuestion
    {
        public int Id;
        public int QuestionnaireId;
        public bool IsMain;
    }

    private sealed class Edge
    {
        public int Id;
        public int Source;
        public int? Destination;
        public bool SourceInQuestionnaire;
    }

    // ---------------- Questions ----------------

    public FlowEditResult AddMainQuestion(int questionnaireId, string text)
    {
        string error = ValidateText(text, "question");
        if (error != null)
            return FlowEditResult.Fail(error);

        return Run(tx =>
        {
            if (!QuestionnaireOwned(tx, questionnaireId))
                return FlowEditResult.Fail("This questionnaire is not available in your workspace.");

            int id = InsertQuestion(tx, questionnaireId, text.Trim(), MainType);
            RenumberMainQuestions(tx, questionnaireId);
            return FlowEditResult.Ok(id);
        });
    }

    public FlowEditResult UpdateQuestionText(int questionId, string text)
    {
        string error = ValidateText(text, "question");
        if (error != null)
            return FlowEditResult.Fail(error);

        return Run(tx =>
        {
            OwnedQuestion question = FindQuestion(tx, questionId);
            if (question == null)
                return FlowEditResult.Fail("This question is no longer available.");

            using (SqliteCommand command = Command(tx, "UPDATE Question SET texte=@text WHERE idQuestion=@id;"))
            {
                command.Parameters.AddWithValue("@text", text.Trim());
                command.Parameters.AddWithValue("@id", questionId);
                command.ExecuteNonQuery();
            }
            return FlowEditResult.Ok(questionId);
        });
    }

    /// <summary>Moves a main question one position up (-1) or down (+1) and renumbers the main questions 1..n.</summary>
    public FlowEditResult MoveMainQuestion(int questionId, int direction)
    {
        if (direction != -1 && direction != 1)
            return FlowEditResult.Fail("Invalid move.");

        return Run(tx =>
        {
            OwnedQuestion question = FindQuestion(tx, questionId);
            if (question == null || !question.IsMain)
                return FlowEditResult.Fail("Only main questions can be reordered.");

            List<int> order = MainQuestionOrder(tx, question.QuestionnaireId);
            int index = order.IndexOf(questionId);
            int target = index + direction;
            if (index < 0 || target < 0 || target >= order.Count)
                return FlowEditResult.Fail(direction < 0 ? "This question is already first." : "This question is already last.");

            order[index] = order[target];
            order[target] = questionId;
            WriteMainOrder(tx, order);
            return FlowEditResult.Ok(questionId);
        });
    }

    // ---------------- Triggers ----------------

    /// <summary>Adds a trigger; when followUpText is not empty, its own new follow-up question is created in the same transaction.</summary>
    public FlowEditResult AddTrigger(int sourceQuestionId, string keyword, int points, string followUpText)
    {
        string error = ValidateKeyword(keyword) ?? ValidatePoints(points);
        bool withFollowUp = !string.IsNullOrWhiteSpace(followUpText);
        if (error == null && withFollowUp)
            error = ValidateText(followUpText, "follow-up question");
        if (error != null)
            return FlowEditResult.Fail(error);

        return Run(tx =>
        {
            OwnedQuestion source = FindQuestion(tx, sourceQuestionId);
            if (source == null)
                return FlowEditResult.Fail("The question of this trigger is no longer available.");

            int? destination = null;
            if (withFollowUp)
                destination = InsertQuestion(tx, source.QuestionnaireId, followUpText.Trim(), FollowUpType);

            int triggerId;
            using (SqliteCommand command = Command(tx, @"INSERT INTO Declencheur(idQuestionSource, idQuestionDestination, motCle, points)
                VALUES(@source, @destination, @keyword, @points); SELECT last_insert_rowid();"))
            {
                command.Parameters.AddWithValue("@source", sourceQuestionId);
                command.Parameters.AddWithValue("@destination", (object)destination ?? DBNull.Value);
                command.Parameters.AddWithValue("@keyword", keyword.Trim());
                command.Parameters.AddWithValue("@points", points);
                triggerId = Convert.ToInt32(command.ExecuteScalar());
            }
            return FlowEditResult.Ok(destination ?? 0, triggerId);
        });
    }

    /// <summary>
    /// Updates keyword and points. When the trigger has no follow-up and followUpText is given, a new follow-up
    /// question is created for it. An existing follow-up is never replaced or relinked here.
    /// </summary>
    public FlowEditResult UpdateTrigger(int triggerId, string keyword, int points, string followUpText)
    {
        string error = ValidateKeyword(keyword) ?? ValidatePoints(points);
        bool addFollowUp = !string.IsNullOrWhiteSpace(followUpText);
        if (error == null && addFollowUp)
            error = ValidateText(followUpText, "follow-up question");
        if (error != null)
            return FlowEditResult.Fail(error);

        return Run(tx =>
        {
            Edge trigger = FindTrigger(tx, triggerId, out OwnedQuestion source);
            if (trigger == null)
                return FlowEditResult.Fail("This trigger is no longer available.");
            if (addFollowUp && trigger.Destination.HasValue)
                return FlowEditResult.Fail("This trigger already has its follow-up question.");

            int? destination = trigger.Destination;
            int created = 0;
            if (addFollowUp)
            {
                created = InsertQuestion(tx, source.QuestionnaireId, followUpText.Trim(), FollowUpType);
                destination = created;
            }

            using (SqliteCommand command = Command(tx, @"UPDATE Declencheur
                SET motCle=@keyword, points=@points, idQuestionDestination=@destination WHERE idDeclencheur=@id;"))
            {
                command.Parameters.AddWithValue("@keyword", keyword.Trim());
                command.Parameters.AddWithValue("@points", points);
                command.Parameters.AddWithValue("@destination", (object)destination ?? DBNull.Value);
                command.Parameters.AddWithValue("@id", triggerId);
                command.ExecuteNonQuery();
            }
            return FlowEditResult.Ok(created, triggerId);
        });
    }

    // ---------------- Deletions ----------------

    public FlowDeletionPlan PlanDeleteQuestion(int questionId) => Read(tx => BuildQuestionPlan(tx, questionId));

    public FlowDeletionPlan PlanDeleteTrigger(int triggerId) => Read(tx => BuildTriggerPlan(tx, triggerId));

    /// <summary>Deletes a question and its sub-tree. For a follow-up question, its trigger is kept without follow-up.</summary>
    public FlowEditResult DeleteQuestion(int questionId)
    {
        return Run(tx =>
        {
            FlowDeletionPlan plan = BuildQuestionPlan(tx, questionId);
            if (!plan.Allowed)
                return FlowEditResult.Fail(plan.BlockReason);

            OwnedQuestion root = FindQuestion(tx, questionId);
            Execute(tx, plan);
            if (root.IsMain)
                RenumberMainQuestions(tx, root.QuestionnaireId);
            return FlowEditResult.Ok();
        });
    }

    /// <summary>Deletes a trigger together with its follow-up sub-tree.</summary>
    public FlowEditResult DeleteTrigger(int triggerId)
    {
        return Run(tx =>
        {
            FlowDeletionPlan plan = BuildTriggerPlan(tx, triggerId);
            if (!plan.Allowed)
                return FlowEditResult.Fail(plan.BlockReason);
            Execute(tx, plan);
            return FlowEditResult.Ok();
        });
    }

    private FlowDeletionPlan BuildQuestionPlan(SqliteTransaction tx, int questionId)
    {
        FlowDeletionPlan plan = new FlowDeletionPlan();
        OwnedQuestion root = FindQuestion(tx, questionId);
        if (root == null)
            return Block(plan, "This question is no longer available.");

        List<Edge> edges = LoadEdges(tx, root.QuestionnaireId);
        HashSet<int> subtree = SubTree(tx, root.QuestionnaireId, edges, new[] { questionId });

        // The incoming edge of a follow-up question is its own trigger: it is kept, without follow-up.
        List<Edge> incomingRoot = edges.Where(e => e.Destination == questionId && !subtree.Contains(e.Source)).ToList();
        if (root.IsMain && incomingRoot.Count > 0)
            return Block(plan, "Another trigger points to this main question. Fix that trigger before deleting the question.");
        if (!root.IsMain)
        {
            if (incomingRoot.Count > 1 || incomingRoot.Any(e => !e.SourceInQuestionnaire))
                return Block(plan, "This follow-up question is referenced by more than one trigger. Fix the triggers before deleting it.");
            if (incomingRoot.Count == 1)
                plan.DetachedParentTriggerId = incomingRoot[0].Id;
        }

        return Complete(tx, plan, edges, subtree, new HashSet<int>(), questionId);
    }

    private FlowDeletionPlan BuildTriggerPlan(SqliteTransaction tx, int triggerId)
    {
        FlowDeletionPlan plan = new FlowDeletionPlan();
        Edge trigger = FindTrigger(tx, triggerId, out OwnedQuestion source);
        if (trigger == null)
            return Block(plan, "This trigger is no longer available.");

        List<Edge> edges = LoadEdges(tx, source.QuestionnaireId);
        HashSet<int> roots = new HashSet<int>();
        if (trigger.Destination.HasValue && IsFollowUpOf(tx, trigger.Destination.Value, source.QuestionnaireId))
            roots.Add(trigger.Destination.Value);
        HashSet<int> subtree = SubTree(tx, source.QuestionnaireId, edges, roots);

        return Complete(tx, plan, edges, subtree, new HashSet<int> { triggerId }, 0);
    }

    // Shared checks: no outside reference into the sub-tree, no historical data on its questions.
    private FlowDeletionPlan Complete(SqliteTransaction tx, FlowDeletionPlan plan, List<Edge> edges,
        HashSet<int> subtree, HashSet<int> extraTriggers, int rootQuestionId)
    {
        HashSet<int> triggers = new HashSet<int>(extraTriggers);
        foreach (Edge edge in edges)
            if (edge.SourceInQuestionnaire && subtree.Contains(edge.Source))
                triggers.Add(edge.Id);

        foreach (Edge edge in edges)
        {
            if (!edge.Destination.HasValue || !subtree.Contains(edge.Destination.Value) || edge.Destination.Value == rootQuestionId)
                continue;
            bool insideSubtree = edge.SourceInQuestionnaire && subtree.Contains(edge.Source);
            if (!insideSubtree && !triggers.Contains(edge.Id))
                return Block(plan, "A follow-up question of this branch is also used by another trigger. Fix that trigger before deleting.");
        }

        if (subtree.Count > 0)
        {
            string ids = string.Join(",", subtree);
            long detected = Count(tx, "SELECT COUNT(*) FROM TriggersDeclenchesEtudiant WHERE idQuestion IN (" + ids + ");");
            if (detected > 0)
                return Block(plan, detected + " detected keyword(s) of imported submissions refer to this branch. " +
                                   "Deleting it would erase grading history, so the deletion is blocked.");
            long answers = Count(tx, "SELECT COUNT(*) FROM ReponseTentative WHERE idQuestion IN (" + ids + ");");
            if (answers > 0)
                return Block(plan, answers + " recorded answer(s) refer to this branch. The deletion is blocked to keep that history.");
            long links = Count(tx, "SELECT COUNT(*) FROM QuestionnaireQuestion WHERE idQuestion IN (" + ids + ");");
            if (links > 0)
                return Block(plan, "This branch is still listed in a questionnaire link table. The deletion is blocked.");
        }

        if (triggers.Count > 0)
            plan.LegacyKeywordRows = (int)Count(tx, "SELECT COUNT(*) FROM MotDeclencheur WHERE idDeclencheur IN (" + string.Join(",", triggers) + ");");

        plan.QuestionIds.AddRange(subtree.OrderBy(id => id));
        plan.TriggerIds.AddRange(triggers.OrderBy(id => id));
        plan.Allowed = true;
        return plan;
    }

    private void Execute(SqliteTransaction tx, FlowDeletionPlan plan)
    {
        if (plan.TriggerIds.Count > 0)
        {
            string triggers = string.Join(",", plan.TriggerIds);
            Exec(tx, "DELETE FROM MotDeclencheur WHERE idDeclencheur IN (" + triggers + ");");
            Exec(tx, "DELETE FROM Declencheur WHERE idDeclencheur IN (" + triggers + ");");
        }
        if (plan.DetachedParentTriggerId > 0)
            Exec(tx, "UPDATE Declencheur SET idQuestionDestination=NULL WHERE idDeclencheur=" + plan.DetachedParentTriggerId + ";");
        if (plan.QuestionIds.Count > 0)
        {
            int deleted = Exec(tx, "DELETE FROM Question WHERE idQuestion IN (" + string.Join(",", plan.QuestionIds) + ");");
            if (deleted != plan.QuestionIds.Count)
                throw new InvalidOperationException("Unexpected number of deleted questions.");
        }
    }

    private static FlowDeletionPlan Block(FlowDeletionPlan plan, string reason)
    {
        plan.Allowed = false;
        plan.BlockReason = reason;
        plan.QuestionIds.Clear();
        plan.TriggerIds.Clear();
        plan.DetachedParentTriggerId = 0;
        return plan;
    }

    // Follow-up questions reachable from the roots through triggers of this questionnaire (roots included).
    private HashSet<int> SubTree(SqliteTransaction tx, int questionnaireId, List<Edge> edges, IEnumerable<int> roots)
    {
        Dictionary<int, bool> isFollowUp = QuestionTypes(tx, questionnaireId);
        HashSet<int> result = new HashSet<int>(roots);
        Queue<int> queue = new Queue<int>(result);
        while (queue.Count > 0)
        {
            int current = queue.Dequeue();
            foreach (Edge edge in edges)
            {
                if (!edge.SourceInQuestionnaire || edge.Source != current || !edge.Destination.HasValue)
                    continue;
                int destination = edge.Destination.Value;
                if (isFollowUp.TryGetValue(destination, out bool followUp) && followUp && result.Add(destination))
                    queue.Enqueue(destination);
            }
        }
        return result;
    }

    // ---------------- Data helpers ----------------

    private FlowEditResult Run(Func<SqliteTransaction, FlowEditResult> work)
    {
        if (TeacherSession.CurrentTeacherId <= 0)
            return FlowEditResult.Fail("Your session has expired. Sign in again.");
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction tx = connection.BeginTransaction())
                {
                    FlowEditResult result = work(tx);
                    if (result.Success)
                        tx.Commit();
                    else
                        tx.Rollback();
                    return result;
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[FLOW EDIT] " + exception);
            return FlowEditResult.Fail("The change could not be saved. Your data was not modified.");
        }
    }

    private FlowDeletionPlan Read(Func<SqliteTransaction, FlowDeletionPlan> work)
    {
        if (TeacherSession.CurrentTeacherId <= 0)
            return Block(new FlowDeletionPlan(), "Your session has expired. Sign in again.");
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction tx = connection.BeginTransaction())
                {
                    FlowDeletionPlan plan = work(tx);
                    tx.Rollback();
                    return plan;
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[FLOW EDIT] " + exception);
            return Block(new FlowDeletionPlan(), "The deletion could not be prepared. Nothing was deleted.");
        }
    }

    private static SqliteCommand Command(SqliteTransaction tx, string sql)
    {
        SqliteCommand command = tx.Connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@teacher", TeacherSession.CurrentTeacherId);
        return command;
    }

    private static int Exec(SqliteTransaction tx, string sql)
    {
        using (SqliteCommand command = Command(tx, sql))
            return command.ExecuteNonQuery();
    }

    private static long Count(SqliteTransaction tx, string sql)
    {
        using (SqliteCommand command = Command(tx, sql))
            return Convert.ToInt64(command.ExecuteScalar());
    }

    private static bool QuestionnaireOwned(SqliteTransaction tx, int questionnaireId)
    {
        using (SqliteCommand command = Command(tx, @"SELECT COUNT(*) FROM Questionnaire quiz JOIN Niveau n ON n.idNiveau=quiz.idNiveau
            WHERE quiz.idQuestionnaire=@quiz AND n.idEnseignant=@teacher;"))
        {
            command.Parameters.AddWithValue("@quiz", questionnaireId);
            return Convert.ToInt32(command.ExecuteScalar()) == 1;
        }
    }

    private static OwnedQuestion FindQuestion(SqliteTransaction tx, int questionId)
    {
        using (SqliteCommand command = Command(tx, @"SELECT q.idQuestion, q.idQuestionnaire, COALESCE(q.typeQuestion, @main)
            FROM Question q JOIN Questionnaire quiz ON quiz.idQuestionnaire=q.idQuestionnaire JOIN Niveau n ON n.idNiveau=quiz.idNiveau
            WHERE q.idQuestion=@id AND n.idEnseignant=@teacher;"))
        {
            command.Parameters.AddWithValue("@id", questionId);
            command.Parameters.AddWithValue("@main", MainType);
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                if (!reader.Read())
                    return null;
                string type = reader.GetString(2).Trim();
                return new OwnedQuestion
                {
                    Id = reader.GetInt32(0),
                    QuestionnaireId = reader.GetInt32(1),
                    IsMain = type.Length == 0 || type == MainType
                };
            }
        }
    }

    private static Edge FindTrigger(SqliteTransaction tx, int triggerId, out OwnedQuestion source)
    {
        source = null;
        int sourceId;
        Edge edge;
        using (SqliteCommand command = Command(tx, "SELECT idDeclencheur, idQuestionSource, idQuestionDestination FROM Declencheur WHERE idDeclencheur=@id;"))
        {
            command.Parameters.AddWithValue("@id", triggerId);
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                if (!reader.Read())
                    return null;
                sourceId = reader.GetInt32(1);
                edge = new Edge
                {
                    Id = reader.GetInt32(0),
                    Source = sourceId,
                    Destination = reader.IsDBNull(2) ? (int?)null : reader.GetInt32(2),
                    SourceInQuestionnaire = true
                };
            }
        }
        source = FindQuestion(tx, sourceId);
        return source == null ? null : edge;
    }

    private static bool IsFollowUpOf(SqliteTransaction tx, int questionId, int questionnaireId)
    {
        OwnedQuestion question = FindQuestion(tx, questionId);
        return question != null && !question.IsMain && question.QuestionnaireId == questionnaireId;
    }

    private static Dictionary<int, bool> QuestionTypes(SqliteTransaction tx, int questionnaireId)
    {
        Dictionary<int, bool> result = new Dictionary<int, bool>();
        using (SqliteCommand command = Command(tx, "SELECT idQuestion, COALESCE(typeQuestion, @main) FROM Question WHERE idQuestionnaire=@quiz;"))
        {
            command.Parameters.AddWithValue("@quiz", questionnaireId);
            command.Parameters.AddWithValue("@main", MainType);
            using (SqliteDataReader reader = command.ExecuteReader())
                while (reader.Read())
                    result[reader.GetInt32(0)] = reader.GetString(1).Trim() == FollowUpType;
        }
        return result;
    }

    // Triggers whose source or destination belongs to the questionnaire (sources from elsewhere are flagged).
    private static List<Edge> LoadEdges(SqliteTransaction tx, int questionnaireId)
    {
        List<Edge> edges = new List<Edge>();
        using (SqliteCommand command = Command(tx, @"SELECT d.idDeclencheur, d.idQuestionSource, d.idQuestionDestination,
                   CASE WHEN s.idQuestionnaire=@quiz THEN 1 ELSE 0 END
            FROM Declencheur d
            JOIN Question s ON s.idQuestion=d.idQuestionSource
            LEFT JOIN Question t ON t.idQuestion=d.idQuestionDestination
            WHERE s.idQuestionnaire=@quiz OR t.idQuestionnaire=@quiz;"))
        {
            command.Parameters.AddWithValue("@quiz", questionnaireId);
            using (SqliteDataReader reader = command.ExecuteReader())
                while (reader.Read())
                    edges.Add(new Edge
                    {
                        Id = reader.GetInt32(0),
                        Source = reader.GetInt32(1),
                        Destination = reader.IsDBNull(2) ? (int?)null : reader.GetInt32(2),
                        SourceInQuestionnaire = Convert.ToInt32(reader.GetValue(3)) == 1
                    });
        }
        return edges;
    }

    private static int InsertQuestion(SqliteTransaction tx, int questionnaireId, string text, string type)
    {
        using (SqliteCommand command = Command(tx, @"INSERT INTO Question(texte, ordre, idQuestionnaire, typeQuestion)
            SELECT @text, COALESCE((SELECT MAX(ordre) FROM Question WHERE idQuestionnaire=@quiz), 0) + 1, @quiz, @type;
            SELECT last_insert_rowid();"))
        {
            command.Parameters.AddWithValue("@text", text);
            command.Parameters.AddWithValue("@quiz", questionnaireId);
            command.Parameters.AddWithValue("@type", type);
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    private static List<int> MainQuestionOrder(SqliteTransaction tx, int questionnaireId)
    {
        List<int> order = new List<int>();
        using (SqliteCommand command = Command(tx, @"SELECT idQuestion FROM Question
            WHERE idQuestionnaire=@quiz AND COALESCE(typeQuestion, @main)=@main ORDER BY ordre, idQuestion;"))
        {
            command.Parameters.AddWithValue("@quiz", questionnaireId);
            command.Parameters.AddWithValue("@main", MainType);
            using (SqliteDataReader reader = command.ExecuteReader())
                while (reader.Read())
                    order.Add(reader.GetInt32(0));
        }
        return order;
    }

    // Main questions keep their relative order and get positions 1..n (follow-up positions are irrelevant).
    private static void RenumberMainQuestions(SqliteTransaction tx, int questionnaireId)
    {
        WriteMainOrder(tx, MainQuestionOrder(tx, questionnaireId));
    }

    private static void WriteMainOrder(SqliteTransaction tx, List<int> order)
    {
        for (int i = 0; i < order.Count; i++)
        {
            using (SqliteCommand command = Command(tx, "UPDATE Question SET ordre=@order WHERE idQuestion=@id;"))
            {
                command.Parameters.AddWithValue("@order", i + 1);
                command.Parameters.AddWithValue("@id", order[i]);
                command.ExecuteNonQuery();
            }
        }
    }

    // ---------------- Validation ----------------

    private static string ValidateText(string text, string what)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "Enter the " + what + " text.";
        if (text.Trim().Length > MaxQuestionLength)
            return "The " + what + " text is too long (" + MaxQuestionLength + " characters maximum).";
        return null;
    }

    private static string ValidateKeyword(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return "Enter the keyword to detect.";
        if (keyword.Trim().Length > MaxKeywordLength)
            return "The keyword is too long (" + MaxKeywordLength + " characters maximum).";
        return null;
    }

    private static string ValidatePoints(int points)
    {
        return points < 0 ? "Points cannot be negative." : null;
    }
}

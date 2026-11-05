using System;
using System.Collections.Generic;

// Business rule (teacher decision): the flow is a strict tree.
//   main question -> trigger -> its own follow-up question -> triggers -> other follow-up questions ...
// A follow-up question belongs to exactly one trigger; follow-ups are never shared.
//
// The student journey does not read TypeQuestion: it treats a question as a follow-up only when
// a trigger of the same questionnaire points to it. That is why an unlinked follow-up is an error
// (it would be asked as a main question) and why a main question must never be a trigger destination.

public enum FlowIssueSeverity { Info, Warning, Error }

public enum FlowIssueKind
{
    UnknownQuestionType,
    MainQuestionAsDestination,
    DestinationOutsideQuestionnaire,
    ExternalIncomingTrigger,
    OrphanFollowUp,
    SharedFollowUp,
    CycleDetected,
    UnreachableFollowUp,
    EmptyKeyword,
    DuplicateMainOrder,
    MainWithoutTrigger
}

public sealed class FlowIssue
{
    public FlowIssueKind Kind;
    public FlowIssueSeverity Severity;
    public int? IdQuestion;
    public int? IdTrigger;
    public string Message;
}

public sealed class FlowBranch
{
    public FlowTrigger Trigger;
    public string Path;           // e.g. "2.1" or "2.1.A.1"
    public FlowNode FollowUp;     // null when the trigger has no (valid) follow-up question
}

public sealed class FlowNode
{
    public FlowQuestion Question;
    public string Path;           // e.g. "2", "2.1.A", "2.1.A.1.A"
    public int Depth;             // 0 for main questions
    public FlowBranch Parent;     // null for main questions
    public readonly List<FlowBranch> Branches = new List<FlowBranch>();

    public string Label => "Q" + Path;
    public bool IsMain => Parent == null;
}

public sealed class QuestionFlowTree
{
    public int IdQuestionnaire;
    public readonly List<FlowNode> MainQuestions = new List<FlowNode>();
    public readonly List<FlowIssue> Issues = new List<FlowIssue>();
    public readonly Dictionary<int, FlowNode> NodesByQuestionId = new Dictionary<int, FlowNode>();

    public int MainQuestionCount;
    public int FollowUpCount;
    public int TriggerCount;

    public bool HasErrors
    {
        get
        {
            foreach (FlowIssue issue in Issues)
                if (issue.Severity == FlowIssueSeverity.Error)
                    return true;
            return false;
        }
    }

    public List<FlowIssue> IssuesFor(int idQuestion)
    {
        List<FlowIssue> result = new List<FlowIssue>();
        foreach (FlowIssue issue in Issues)
            if (issue.IdQuestion == idQuestion)
                result.Add(issue);
        return result;
    }
}

/// <summary>
/// Pure, read-only analysis of a questionnaire flow. It builds the display tree with the project's
/// numbering (Q1, Q1.1, Q1.1.A, Q1.1.A.1.A ...) and reports every rule violation without changing data.
/// Sort keys match the exam export: main questions by (ordre, idQuestion), triggers by idDeclencheur.
/// </summary>
public static class QuestionFlowAnalyzer
{
    // Values of the existing Question.typeQuestion data contract.
    public const string MainQuestionType = "Principale";
    public const string FollowUpQuestionType = "Rebond";

    public static QuestionFlowTree Analyze(QuestionFlowData data)
    {
        QuestionFlowTree tree = new QuestionFlowTree();
        if (data == null)
            return tree;
        tree.IdQuestionnaire = data.IdQuestionnaire;

        Dictionary<int, FlowQuestion> questions = new Dictionary<int, FlowQuestion>();
        List<FlowQuestion> mains = new List<FlowQuestion>();
        List<FlowQuestion> followUps = new List<FlowQuestion>();
        foreach (FlowQuestion question in data.Questions)
        {
            if (question == null || questions.ContainsKey(question.IdQuestion))
                continue;
            questions[question.IdQuestion] = question;

            if (IsType(question, MainQuestionType))
                mains.Add(question);
            else if (IsType(question, FollowUpQuestionType))
                followUps.Add(question);
            else
                Add(tree, FlowIssueKind.UnknownQuestionType, FlowIssueSeverity.Error, question.IdQuestion, null,
                    "Question " + Quote(question.Text) + " has an unknown type (" + question.QuestionType + ") and is hidden from the editor.");
        }

        // Triggers grouped by source (internal only) and incoming edges per destination.
        Dictionary<int, List<FlowTrigger>> triggersBySource = new Dictionary<int, List<FlowTrigger>>();
        Dictionary<int, List<FlowTrigger>> incoming = new Dictionary<int, List<FlowTrigger>>();
        foreach (FlowTrigger trigger in data.Triggers)
        {
            if (trigger == null)
                continue;

            if (trigger.IsExternalSource)
            {
                Add(tree, FlowIssueKind.ExternalIncomingTrigger, FlowIssueSeverity.Error, trigger.IdDestinationQuestion, trigger.IdTrigger,
                    "Trigger " + Quote(trigger.Keyword) + " from another questionnaire points to a question of this questionnaire.");
                continue;
            }

            tree.TriggerCount++;
            if (!triggersBySource.TryGetValue(trigger.IdSourceQuestion, out List<FlowTrigger> list))
                triggersBySource[trigger.IdSourceQuestion] = list = new List<FlowTrigger>();
            list.Add(trigger);

            if (string.IsNullOrWhiteSpace(trigger.Keyword))
                Add(tree, FlowIssueKind.EmptyKeyword, FlowIssueSeverity.Warning, trigger.IdSourceQuestion, trigger.IdTrigger,
                    "A trigger has no keyword and can never be detected.");

            if (!trigger.IdDestinationQuestion.HasValue)
                continue;

            int destinationId = trigger.IdDestinationQuestion.Value;
            if (!questions.TryGetValue(destinationId, out FlowQuestion destination))
            {
                Add(tree, FlowIssueKind.DestinationOutsideQuestionnaire, FlowIssueSeverity.Error, trigger.IdSourceQuestion, trigger.IdTrigger,
                    "Trigger " + Quote(trigger.Keyword) + " leads to a question outside this questionnaire.");
                continue;
            }

            if (IsType(destination, MainQuestionType))
                Add(tree, FlowIssueKind.MainQuestionAsDestination, FlowIssueSeverity.Error, destinationId, trigger.IdTrigger,
                    "Main question " + Quote(destination.Text) + " is the destination of trigger " + Quote(trigger.Keyword) +
                    ": students would only hear it as a follow-up.");

            if (!incoming.TryGetValue(destinationId, out List<FlowTrigger> edges))
                incoming[destinationId] = edges = new List<FlowTrigger>();
            edges.Add(trigger);
        }

        foreach (List<FlowTrigger> list in triggersBySource.Values)
            list.Sort((left, right) => left.IdTrigger.CompareTo(right.IdTrigger));

        foreach (FlowQuestion followUp in followUps)
        {
            int count = incoming.TryGetValue(followUp.IdQuestion, out List<FlowTrigger> edges) ? edges.Count : 0;
            if (count == 0)
                Add(tree, FlowIssueKind.OrphanFollowUp, FlowIssueSeverity.Error, followUp.IdQuestion, null,
                    "Follow-up question " + Quote(followUp.Text) + " is not linked to any trigger: students would be asked it as a main question.");
            else if (count > 1)
                Add(tree, FlowIssueKind.SharedFollowUp, FlowIssueSeverity.Error, followUp.IdQuestion, null,
                    "Follow-up question " + Quote(followUp.Text) + " is used by " + count +
                    " triggers. Each trigger must have its own follow-up question.");
        }

        // Main questions in export order.
        mains.Sort((left, right) =>
        {
            int byOrder = left.Order.CompareTo(right.Order);
            return byOrder != 0 ? byOrder : left.IdQuestion.CompareTo(right.IdQuestion);
        });
        for (int i = 1; i < mains.Count; i++)
        {
            if (mains[i].Order == mains[i - 1].Order)
                Add(tree, FlowIssueKind.DuplicateMainOrder, FlowIssueSeverity.Warning, mains[i].IdQuestion, null,
                    "Main questions " + Quote(mains[i - 1].Text) + " and " + Quote(mains[i].Text) + " share the same position.");
        }

        HashSet<int> visited = new HashSet<int>();
        HashSet<int> onPath = new HashSet<int>();
        for (int i = 0; i < mains.Count; i++)
        {
            FlowNode node = BuildNode(tree, mains[i], (i + 1).ToString(), 0, null, questions, triggersBySource, visited, onPath);
            tree.MainQuestions.Add(node);
            if (node.Branches.Count == 0)
                Add(tree, FlowIssueKind.MainWithoutTrigger, FlowIssueSeverity.Info, mains[i].IdQuestion, null,
                    "Main question " + Quote(mains[i].Text) + " has no trigger.");
        }

        foreach (FlowQuestion followUp in followUps)
        {
            bool hasIncoming = incoming.ContainsKey(followUp.IdQuestion);
            if (!visited.Contains(followUp.IdQuestion) && hasIncoming)
                Add(tree, FlowIssueKind.UnreachableFollowUp, FlowIssueSeverity.Error, followUp.IdQuestion, null,
                    "Follow-up question " + Quote(followUp.Text) + " cannot be reached from any main question.");
        }

        tree.MainQuestionCount = mains.Count;
        tree.FollowUpCount = followUps.Count;
        return tree;
    }

    private static FlowNode BuildNode(
        QuestionFlowTree tree,
        FlowQuestion question,
        string path,
        int depth,
        FlowBranch parent,
        Dictionary<int, FlowQuestion> questions,
        Dictionary<int, List<FlowTrigger>> triggersBySource,
        HashSet<int> visited,
        HashSet<int> onPath)
    {
        FlowNode node = new FlowNode { Question = question, Path = path, Depth = depth, Parent = parent };
        visited.Add(question.IdQuestion);
        onPath.Add(question.IdQuestion);
        tree.NodesByQuestionId[question.IdQuestion] = node;

        if (triggersBySource.TryGetValue(question.IdQuestion, out List<FlowTrigger> triggers))
        {
            for (int j = 0; j < triggers.Count; j++)
            {
                FlowTrigger trigger = triggers[j];
                FlowBranch branch = new FlowBranch { Trigger = trigger, Path = path + "." + (j + 1) };
                node.Branches.Add(branch);

                if (!trigger.IdDestinationQuestion.HasValue ||
                    !questions.TryGetValue(trigger.IdDestinationQuestion.Value, out FlowQuestion destination) ||
                    !IsType(destination, FollowUpQuestionType))
                    continue; // no follow-up, or already reported as an error

                if (onPath.Contains(destination.IdQuestion))
                {
                    Add(tree, FlowIssueKind.CycleDetected, FlowIssueSeverity.Error, destination.IdQuestion, trigger.IdTrigger,
                        "Trigger " + Quote(trigger.Keyword) + " loops back to an earlier question of the same branch.");
                    continue;
                }

                if (visited.Contains(destination.IdQuestion))
                    continue; // shared follow-up: attached to its first trigger only, already reported

                branch.FollowUp = BuildNode(tree, destination, branch.Path + ".A", depth + 1, branch,
                    questions, triggersBySource, visited, onPath);
            }
        }

        onPath.Remove(question.IdQuestion);
        return node;
    }

    private static bool IsType(FlowQuestion question, string type)
    {
        string value = string.IsNullOrWhiteSpace(question.QuestionType) ? MainQuestionType : question.QuestionType.Trim();
        return string.Equals(value, type, StringComparison.Ordinal);
    }

    private static string Quote(string text)
    {
        string value = string.IsNullOrWhiteSpace(text) ? "(empty)" : text.Trim();
        if (value.Length > 60)
            value = value.Substring(0, 57) + "...";
        return "\"" + value + "\"";
    }

    private static void Add(QuestionFlowTree tree, FlowIssueKind kind, FlowIssueSeverity severity, int? questionId, int? triggerId, string message)
    {
        tree.Issues.Add(new FlowIssue { Kind = kind, Severity = severity, IdQuestion = questionId, IdTrigger = triggerId, Message = message });
    }
}

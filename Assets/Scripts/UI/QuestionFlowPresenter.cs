using System.Collections.Generic;

// Display model of the interview-flow editor. Pure C# (no UnityEngine): it only flattens the tree built
// by QuestionFlowAnalyzer into ordered rows and attaches the analyzer's issues to them. It never interprets
// relations itself, so loading and relation analysis stay in QuestionFlowService / QuestionFlowAnalyzer.

public enum FlowRowKind { Question, Trigger, Unlinked }

public sealed class FlowRow
{
    public string Key;
    public FlowRowKind Kind;
    public int Depth;
    public string ParentKey;        // question key for a trigger, trigger key for a follow-up, null for roots
    public bool HasChildren;
    public string Label;            // "Q1.1.A" for questions, "1.1" for triggers
    public string Title;            // question text or trigger keyword

    public FlowNode Node;           // Question rows
    public FlowBranch Branch;       // Trigger rows
    public FlowQuestion Question;   // Question and Unlinked rows

    public readonly List<FlowIssue> Issues = new List<FlowIssue>();

    public bool IsMainQuestion => Kind == FlowRowKind.Question && Node != null && Node.IsMain;
    public int TriggerCount => Node != null ? Node.Branches.Count : 0;

    // Highest severity among Warning/Error issues, or null (Info issues are shown in the inspector only).
    public FlowIssueSeverity? AlertSeverity
    {
        get
        {
            FlowIssueSeverity? result = null;
            foreach (FlowIssue issue in Issues)
            {
                if (issue.Severity == FlowIssueSeverity.Error)
                    return FlowIssueSeverity.Error;
                if (issue.Severity == FlowIssueSeverity.Warning)
                    result = FlowIssueSeverity.Warning;
            }
            return result;
        }
    }
}

public sealed class QuestionFlowPresentation
{
    public QuestionFlowTree Tree;
    public readonly List<FlowRow> Rows = new List<FlowRow>();          // tree rows, depth-first, export order
    public readonly List<FlowRow> UnlinkedRows = new List<FlowRow>();  // questions the tree cannot place
    public readonly List<FlowIssue> GeneralIssues = new List<FlowIssue>();
    public readonly Dictionary<string, FlowRow> ByKey = new Dictionary<string, FlowRow>();

    public int ErrorCount;
    public int WarningCount;
    public bool IsEmpty => Rows.Count == 0 && UnlinkedRows.Count == 0;

    public FlowRow Find(string key)
    {
        return key != null && ByKey.TryGetValue(key, out FlowRow row) ? row : null;
    }

    // Keys of every ancestor of a row, closest first.
    public List<string> AncestorKeys(string key)
    {
        List<string> keys = new List<string>();
        FlowRow row = Find(key);
        while (row != null && row.ParentKey != null)
        {
            keys.Add(row.ParentKey);
            row = Find(row.ParentKey);
        }
        return keys;
    }

    // Rows that remain visible when the given rows are collapsed (rows are in depth-first order).
    public List<FlowRow> VisibleRows(ICollection<string> collapsedKeys)
    {
        List<FlowRow> visible = new List<FlowRow>();
        int hiddenBelowDepth = int.MaxValue;
        foreach (FlowRow row in Rows)
        {
            if (row.Depth > hiddenBelowDepth)
                continue;
            hiddenBelowDepth = int.MaxValue;
            visible.Add(row);
            if (row.HasChildren && collapsedKeys != null && collapsedKeys.Contains(row.Key))
                hiddenBelowDepth = row.Depth;
        }
        return visible;
    }
}

public static class QuestionFlowPresenter
{
    public static string QuestionKey(int idQuestion) => "q:" + idQuestion;
    public static string TriggerKey(int idTrigger) => "t:" + idTrigger;

    public static QuestionFlowPresentation Build(QuestionFlowData data, QuestionFlowTree tree)
    {
        QuestionFlowPresentation presentation = new QuestionFlowPresentation { Tree = tree };
        if (tree == null)
            return presentation;

        foreach (FlowNode main in tree.MainQuestions)
            AddQuestion(presentation, main, 0, null);

        // Questions loaded from the database that the analyzer could not place in the tree
        // (unlinked or unreachable follow-ups, unknown types). They are listed so nothing stays invisible.
        if (data != null)
        {
            HashSet<int> seen = new HashSet<int>();
            foreach (FlowQuestion question in data.Questions)
            {
                if (question == null || !seen.Add(question.IdQuestion) || tree.NodesByQuestionId.ContainsKey(question.IdQuestion))
                    continue;
                FlowRow row = new FlowRow
                {
                    Key = QuestionKey(question.IdQuestion),
                    Kind = FlowRowKind.Unlinked,
                    Depth = 0,
                    Label = "Q?",
                    Title = question.Text ?? string.Empty,
                    Question = question
                };
                presentation.UnlinkedRows.Add(row);
                presentation.ByKey[row.Key] = row;
            }
        }

        foreach (FlowIssue issue in tree.Issues)
        {
            if (issue.Severity == FlowIssueSeverity.Error) presentation.ErrorCount++;
            else if (issue.Severity == FlowIssueSeverity.Warning) presentation.WarningCount++;

            bool attached = false;
            if (issue.IdTrigger.HasValue && presentation.ByKey.TryGetValue(TriggerKey(issue.IdTrigger.Value), out FlowRow triggerRow))
            {
                triggerRow.Issues.Add(issue);
                attached = true;
            }

            // Question-level issues, plus the ones that concern the question itself even when raised by a trigger.
            bool questionLevel = !attached || issue.Kind == FlowIssueKind.MainQuestionAsDestination;
            if (questionLevel && issue.IdQuestion.HasValue &&
                presentation.ByKey.TryGetValue(QuestionKey(issue.IdQuestion.Value), out FlowRow questionRow))
            {
                questionRow.Issues.Add(issue);
                attached = true;
            }

            if (!attached)
                presentation.GeneralIssues.Add(issue);
        }

        return presentation;
    }

    private static void AddQuestion(QuestionFlowPresentation presentation, FlowNode node, int depth, string parentKey)
    {
        FlowRow row = new FlowRow
        {
            Key = QuestionKey(node.Question.IdQuestion),
            Kind = FlowRowKind.Question,
            Depth = depth,
            ParentKey = parentKey,
            HasChildren = node.Branches.Count > 0,
            Label = node.Label,
            Title = node.Question.Text ?? string.Empty,
            Node = node,
            Question = node.Question
        };
        presentation.Rows.Add(row);
        presentation.ByKey[row.Key] = row;

        foreach (FlowBranch branch in node.Branches)
        {
            FlowRow triggerRow = new FlowRow
            {
                Key = TriggerKey(branch.Trigger.IdTrigger),
                Kind = FlowRowKind.Trigger,
                Depth = depth + 1,
                ParentKey = row.Key,
                HasChildren = branch.FollowUp != null,
                Label = branch.Path,
                Title = branch.Trigger.Keyword ?? string.Empty,
                Branch = branch
            };
            presentation.Rows.Add(triggerRow);
            presentation.ByKey[triggerRow.Key] = triggerRow;

            if (branch.FollowUp != null)
                AddQuestion(presentation, branch.FollowUp, depth + 2, triggerRow.Key);
        }
    }
}

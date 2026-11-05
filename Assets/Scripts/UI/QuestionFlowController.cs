using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Interview-flow editor, step 2A: read-only tree + inspector for one questionnaire.
/// Data comes from QuestionFlowService, relations from QuestionFlowAnalyzer, rows from QuestionFlowPresenter.
/// Selecting or expanding rows never reloads data; the tree is rebuilt only when a questionnaire is (re)loaded.
/// Plain C# class owned by QuestionnaireController, so no scene component is added.
/// </summary>
public sealed class QuestionFlowController
{
    private const float IndentWidth = 18f;
    private const string SelectedClass = "qf-row--selected";
    private const string NextStepTooltip = "Available in the next development step.";

    private readonly NavigationController navigationController;
    private readonly QuestionFlowService flowService = new QuestionFlowService();
    private readonly Action onBack;
    private readonly Action<S_Niveau, S_Questionnaire> onOpenClassicEditor;

    private readonly VisualElement page;
    private readonly Label titleLabel;
    private readonly Label levelLabel;
    private readonly Label summaryLabel;
    private readonly Label issueBanner;
    private readonly VisualElement treeContainer;
    private readonly ScrollView treeScroll;
    private readonly VisualElement inspector;
    private readonly Button expandAllButton;
    private readonly Button collapseAllButton;

    // Expanded/collapsed state per questionnaire, kept while the teacher navigates during the session.
    private readonly Dictionary<int, HashSet<string>> collapsedByQuestionnaire = new Dictionary<int, HashSet<string>>();
    private readonly Dictionary<string, VisualElement> rowElements = new Dictionary<string, VisualElement>();
    private readonly Dictionary<string, Button> chevrons = new Dictionary<string, Button>();

    private S_Niveau currentLevel;
    private S_Questionnaire currentQuestionnaire;
    private QuestionFlowPresentation presentation;
    private string selectedKey;
    private int loadVersion;

    public QuestionFlowController(
        VisualElement root,
        NavigationController navigationController,
        Action onBack,
        Action<S_Niveau, S_Questionnaire> onOpenClassicEditor)
    {
        this.navigationController = navigationController;
        this.onBack = onBack;
        this.onOpenClassicEditor = onOpenClassicEditor;

        page = root?.Q<VisualElement>("question-flow-page");
        if (page == null)
        {
            Debug.LogError("[FLOW UI] UXML container 'question-flow-page' is missing from MainLayout.");
            return;
        }

        // The page's template container must fill the page so both panels get a bounded height and scroll
        // independently (the flow style sheet is attached inside the template and cannot style its container).
        TemplateContainer template = page.Q<TemplateContainer>();
        if (template != null)
        {
            template.style.flexGrow = 1;
            template.style.flexShrink = 1;
            template.style.minHeight = 0;
        }

        titleLabel = page.Q<Label>("qf-questionnaire-title");
        levelLabel = page.Q<Label>("qf-level-name");
        summaryLabel = page.Q<Label>("qf-summary");
        issueBanner = page.Q<Label>("qf-issue-banner");
        treeContainer = page.Q<VisualElement>("qf-tree");
        treeScroll = page.Q<ScrollView>("qf-tree-scroll");
        inspector = page.Q<VisualElement>("qf-inspector");
        expandAllButton = page.Q<Button>("qf-expand-all");
        collapseAllButton = page.Q<Button>("qf-collapse-all");

        Bind(page.Q<Button>("qf-back-button"), () => this.onBack?.Invoke());
        Bind(page.Q<Button>("qf-classic-button"), OpenClassicEditor);
        Bind(expandAllButton, ExpandAll);
        Bind(collapseAllButton, CollapseAll);

        // Visible but not functional yet: disabled with an explicit tooltip instead of a fake action.
        PrepareNextStepButton(page.Q<Button>("qf-add-main-button"));
        PrepareNextStepButton(page.Q<Button>("qf-preview-button"));
    }

    public void Open(S_Niveau level, S_Questionnaire questionnaire)
    {
        if (page == null || questionnaire == null)
            return;

        bool sameQuestionnaire = currentQuestionnaire != null &&
                                 currentQuestionnaire.IdQuestionnaire == questionnaire.IdQuestionnaire;
        currentLevel = level;
        currentQuestionnaire = questionnaire;
        if (!sameQuestionnaire)
            selectedKey = null;

        string levelName = level != null ? level.Nom : string.Empty;
        navigationController?.ShowQuestionFlow(levelName, questionnaire.Titre);
        if (titleLabel != null)
            titleLabel.text = string.IsNullOrWhiteSpace(questionnaire.Titre) ? "Untitled questionnaire" : questionnaire.Titre;
        if (levelLabel != null)
            levelLabel.text = levelName;

        Reload();
    }

    public void Reload()
    {
        if (page == null || currentQuestionnaire == null)
            return;

        int version = ++loadVersion;
        ShowLoading();
        // Load on the next frame so the loading state is painted first.
        page.schedule.Execute(() =>
        {
            if (version == loadVersion)
                LoadNow();
        });
    }

    // ---------------- Loading ----------------

    private void LoadNow()
    {
        try
        {
            QuestionFlowData data = flowService.LoadQuestionnaireFlow(currentQuestionnaire.IdQuestionnaire);
            QuestionFlowTree tree = QuestionFlowAnalyzer.Analyze(data);
            presentation = QuestionFlowPresenter.Build(data, tree);
        }
        catch (Exception exception)
        {
            Debug.LogError("[FLOW UI] Could not load questionnaire " + currentQuestionnaire.IdQuestionnaire + ":\n" + exception);
            presentation = null;
            ShowError();
            return;
        }

        RenderTree();
        if (presentation.Find(selectedKey) == null)
            selectedKey = presentation.Rows.Count > 0 ? presentation.Rows[0].Key : null;
        Select(selectedKey, false);
    }

    private void ShowLoading()
    {
        rowElements.Clear();
        chevrons.Clear();
        treeContainer?.Clear();
        inspector?.Clear();
        SetSummary(string.Empty);
        SetBanner(null);
        SetTreeToolsEnabled(false);
        treeContainer?.Add(CreateStateLabel("Loading the interview flow…"));
    }

    private void ShowError()
    {
        treeContainer?.Clear();
        inspector?.Clear();
        SetTreeToolsEnabled(false);
        treeContainer?.Add(UIEmptyStateFactory.Create(
            "The interview flow could not be loaded",
            "Your data was not changed. Try again in a moment.",
            "Retry",
            Reload));
    }

    // ---------------- Tree ----------------

    private void RenderTree()
    {
        rowElements.Clear();
        chevrons.Clear();
        treeContainer.Clear();

        QuestionFlowTree tree = presentation.Tree;
        SetSummary(tree.MainQuestionCount + Plural(tree.MainQuestionCount, " main question", " main questions") + "  ·  " +
                   tree.TriggerCount + Plural(tree.TriggerCount, " trigger", " triggers") + "  ·  " +
                   tree.FollowUpCount + Plural(tree.FollowUpCount, " follow-up", " follow-ups"));

        int problems = presentation.ErrorCount + presentation.WarningCount;
        SetBanner(problems == 0 ? null :
            problems + Plural(problems, " problem needs", " problems need") + " attention. Select a marked item for details.",
            presentation.ErrorCount > 0);

        if (presentation.IsEmpty)
        {
            SetTreeToolsEnabled(false);
            treeContainer.Add(UIEmptyStateFactory.Create(
                "No questions yet",
                "This questionnaire has no question. Until editing is available here, add questions with the classic editor.",
                "Open classic editor",
                OpenClassicEditor));
            ShowInspectorPlaceholder("There is nothing to inspect yet.");
            return;
        }

        SetTreeToolsEnabled(presentation.Rows.Count > 0);
        foreach (FlowRow row in presentation.Rows)
        {
            VisualElement element = CreateRow(row);
            rowElements[row.Key] = element;
            treeContainer.Add(element);
        }

        if (presentation.UnlinkedRows.Count > 0)
        {
            Label header = new Label("Not placed in the flow (" + presentation.UnlinkedRows.Count + ")");
            header.AddToClassList("qf-section-label");
            header.AddToClassList("qf-section-label--alert");
            treeContainer.Add(header);
            foreach (FlowRow row in presentation.UnlinkedRows)
            {
                VisualElement element = CreateRow(row);
                rowElements[row.Key] = element;
                treeContainer.Add(element);
            }
        }

        ApplyVisibility();
    }

    private VisualElement CreateRow(FlowRow row)
    {
        VisualElement element = new VisualElement();
        element.AddToClassList("qf-row");
        element.AddToClassList(RowModifier(row));
        element.tooltip = row.Title;

        for (int level = 0; level < row.Depth; level++)
        {
            VisualElement guide = new VisualElement();
            guide.AddToClassList("qf-guide");
            guide.style.width = IndentWidth;
            element.Add(guide);
        }

        if (row.HasChildren)
        {
            Button chevron = new Button { text = "▶", tooltip = "Expand or collapse" };
            chevron.AddToClassList("qf-chevron");
            string key = row.Key;
            chevron.clicked += () => ToggleCollapsed(key);
            chevron.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
            chevrons[row.Key] = chevron;
            element.Add(chevron);
        }
        else
        {
            VisualElement spacer = new VisualElement();
            spacer.AddToClassList("qf-chevron-spacer");
            element.Add(spacer);
        }

        if (row.Kind == FlowRowKind.Trigger)
        {
            VisualElement dot = new VisualElement();
            dot.AddToClassList("qf-trigger-dot");
            element.Add(dot);
        }

        Label badge = new Label(row.Label);
        badge.AddToClassList("qf-badge");
        element.Add(badge);

        Label text = new Label(DisplayTitle(row));
        text.AddToClassList("qf-row-text");
        element.Add(text);

        Label meta = new Label(RowMeta(row));
        meta.AddToClassList("qf-row-meta");
        element.Add(meta);

        FlowIssueSeverity? alert = row.AlertSeverity;
        if (alert.HasValue)
        {
            Label marker = new Label("!");
            marker.AddToClassList("qf-alert");
            marker.AddToClassList(alert.Value == FlowIssueSeverity.Error ? "qf-alert--error" : "qf-alert--warning");
            marker.tooltip = row.Issues.Count > 0 ? row.Issues[0].Message : string.Empty;
            element.Add(marker);
        }

        string rowKey = row.Key;
        element.RegisterCallback<ClickEvent>(evt => Select(rowKey, false));
        return element;
    }

    private static string RowModifier(FlowRow row)
    {
        switch (row.Kind)
        {
            case FlowRowKind.Trigger: return "qf-row--trigger";
            case FlowRowKind.Unlinked: return "qf-row--unlinked";
            default: return row.IsMainQuestion ? "qf-row--main" : "qf-row--followup";
        }
    }

    private static string DisplayTitle(FlowRow row)
    {
        if (row.Kind == FlowRowKind.Trigger)
            return string.IsNullOrWhiteSpace(row.Title) ? "(no keyword)" : "“" + row.Title.Trim() + "”";
        return string.IsNullOrWhiteSpace(row.Title) ? "(empty question)" : row.Title.Trim();
    }

    private static string RowMeta(FlowRow row)
    {
        switch (row.Kind)
        {
            case FlowRowKind.Trigger:
                string points = PointsText(row.Branch.Trigger.Points);
                return row.Branch.FollowUp != null ? points + "  →  " + row.Branch.FollowUp.Label : points + "  ·  no follow-up";
            case FlowRowKind.Unlinked:
                return string.IsNullOrWhiteSpace(row.Question.QuestionType) ? string.Empty : row.Question.QuestionType;
            default:
                return row.TriggerCount == 0 ? "no trigger" : row.TriggerCount + Plural(row.TriggerCount, " trigger", " triggers");
        }
    }

    // ---------------- Expand / collapse ----------------

    private HashSet<string> Collapsed()
    {
        int id = currentQuestionnaire != null ? currentQuestionnaire.IdQuestionnaire : 0;
        if (!collapsedByQuestionnaire.TryGetValue(id, out HashSet<string> set))
            collapsedByQuestionnaire[id] = set = new HashSet<string>();
        return set;
    }

    private void ToggleCollapsed(string key)
    {
        HashSet<string> collapsed = Collapsed();
        if (!collapsed.Remove(key))
            collapsed.Add(key);
        ApplyVisibility();
    }

    private void ExpandAll()
    {
        Collapsed().Clear();
        ApplyVisibility();
    }

    private void CollapseAll()
    {
        if (presentation == null)
            return;
        HashSet<string> collapsed = Collapsed();
        foreach (FlowRow row in presentation.Rows)
            if (row.HasChildren)
                collapsed.Add(row.Key);
        ApplyVisibility();
    }

    private void ApplyVisibility()
    {
        if (presentation == null)
            return;

        HashSet<string> collapsed = Collapsed();
        HashSet<string> visible = new HashSet<string>();
        foreach (FlowRow row in presentation.VisibleRows(collapsed))
            visible.Add(row.Key);

        foreach (FlowRow row in presentation.Rows)
        {
            if (rowElements.TryGetValue(row.Key, out VisualElement element))
                element.style.display = visible.Contains(row.Key) ? DisplayStyle.Flex : DisplayStyle.None;
            if (chevrons.TryGetValue(row.Key, out Button chevron))
                chevron.EnableInClassList("qf-chevron--open", !collapsed.Contains(row.Key));
        }
    }

    // ---------------- Selection ----------------

    private void Select(string key, bool reveal)
    {
        if (presentation == null)
            return;

        if (selectedKey != null && rowElements.TryGetValue(selectedKey, out VisualElement previous))
            previous.RemoveFromClassList(SelectedClass);

        FlowRow row = presentation.Find(key);
        selectedKey = row != null ? row.Key : null;
        if (row == null)
        {
            ShowInspectorPlaceholder("Select a question or a trigger to see its details.");
            return;
        }

        if (reveal)
        {
            HashSet<string> collapsed = Collapsed();
            bool changed = false;
            foreach (string ancestor in presentation.AncestorKeys(row.Key))
                changed |= collapsed.Remove(ancestor);
            if (changed)
                ApplyVisibility();
        }

        if (rowElements.TryGetValue(row.Key, out VisualElement element))
        {
            element.AddToClassList(SelectedClass);
            if (reveal && treeScroll != null)
                treeScroll.schedule.Execute(() => treeScroll.ScrollTo(element));
        }

        RenderInspector(row);
    }

    // ---------------- Inspector ----------------

    private void ShowInspectorPlaceholder(string message)
    {
        if (inspector == null)
            return;
        inspector.Clear();
        inspector.Add(CreateStateLabel(message));
    }

    private void RenderInspector(FlowRow row)
    {
        inspector.Clear();
        switch (row.Kind)
        {
            case FlowRowKind.Trigger: RenderTriggerInspector(row); break;
            case FlowRowKind.Unlinked: RenderUnlinkedInspector(row); break;
            default: RenderQuestionInspector(row); break;
        }
    }

    private void RenderQuestionInspector(FlowRow row)
    {
        AddHeader(row.IsMainQuestion ? "Main question" : "Follow-up question",
                  row.IsMainQuestion ? "qf-kind--main" : "qf-kind--followup", row.Label);
        AddIssues(row.Issues);

        AddSectionTitle("Question text");
        AddTextCard(DisplayTitle(row));

        if (!row.IsMainQuestion)
        {
            FlowRow triggerRow = presentation.Find(row.ParentKey);
            FlowRow sourceRow = triggerRow != null ? presentation.Find(triggerRow.ParentKey) : null;
            AddSectionTitle("Asked when");
            if (triggerRow != null)
            {
                AddNote("The candidate's answer to " + (sourceRow != null ? sourceRow.Label : "the previous question") +
                        " contains the keyword " + DisplayTitle(triggerRow) + ".");
                AddLinkCard(triggerRow);
                if (sourceRow != null)
                    AddLinkCard(sourceRow);
            }
        }

        AddSectionTitle("Triggers (" + row.TriggerCount + ")");
        if (row.TriggerCount == 0)
        {
            AddNote("No trigger on this question. Keywords that lead to follow-up questions will be listed here.");
            return;
        }
        foreach (FlowBranch branch in row.Node.Branches)
        {
            FlowRow triggerRow = presentation.Find(QuestionFlowPresenter.TriggerKey(branch.Trigger.IdTrigger));
            if (triggerRow != null)
                AddLinkCard(triggerRow);
        }
    }

    private void RenderTriggerInspector(FlowRow row)
    {
        FlowTrigger trigger = row.Branch.Trigger;
        AddHeader("Trigger", "qf-kind--trigger", row.Label);
        AddIssues(row.Issues);

        AddSectionTitle("Properties");
        AddProperty("Keyword", DisplayTitle(row));
        AddProperty("Points", PointsText(trigger.Points));
        AddProperty("Leads to", row.Branch.FollowUp != null ? row.Branch.FollowUp.Label : "No follow-up question");
        AddNote("Points appear next to the detected keyword when grading. The rubric score is entered separately.");

        FlowRow sourceRow = presentation.Find(row.ParentKey);
        AddSectionTitle("Detected in the answer to");
        if (sourceRow != null)
            AddLinkCard(sourceRow);

        AddSectionTitle("Follow-up question");
        if (row.Branch.FollowUp != null)
        {
            FlowRow followUpRow = presentation.Find(QuestionFlowPresenter.QuestionKey(row.Branch.FollowUp.Question.IdQuestion));
            if (followUpRow != null)
                AddLinkCard(followUpRow);
        }
        else
        {
            AddNote("No follow-up question is planned. When the candidate says this keyword, it is recorded for grading and the interview continues.");
        }
    }

    private void RenderUnlinkedInspector(FlowRow row)
    {
        AddHeader("Not placed in the flow", "qf-kind--alert", row.Label);
        AddIssues(row.Issues);
        AddSectionTitle("Question text");
        AddTextCard(DisplayTitle(row));
        AddSectionTitle("Stored type");
        AddTextCard(string.IsNullOrWhiteSpace(row.Question.QuestionType) ? "(none)" : row.Question.QuestionType);
    }

    private void AddHeader(string kind, string kindClass, string number)
    {
        VisualElement header = new VisualElement();
        header.AddToClassList("qf-inspector-header");
        Label kindLabel = new Label(kind);
        kindLabel.AddToClassList("qf-kind");
        kindLabel.AddToClassList(kindClass);
        header.Add(kindLabel);
        Label numberLabel = new Label(number);
        numberLabel.AddToClassList("qf-inspector-number");
        header.Add(numberLabel);
        inspector.Add(header);
    }

    private void AddIssues(List<FlowIssue> issues)
    {
        foreach (FlowIssue issue in issues)
        {
            Label label = new Label(issue.Message);
            label.AddToClassList("qf-issue");
            label.AddToClassList(issue.Severity == FlowIssueSeverity.Error ? "qf-issue--error"
                : issue.Severity == FlowIssueSeverity.Warning ? "qf-issue--warning" : "qf-issue--info");
            inspector.Add(label);
        }
    }

    private void AddSectionTitle(string text)
    {
        Label label = new Label(text);
        label.AddToClassList("qf-section-label");
        inspector.Add(label);
    }

    private void AddTextCard(string text)
    {
        Label label = new Label(text);
        label.AddToClassList("qf-text-card");
        inspector.Add(label);
    }

    private void AddProperty(string name, string value)
    {
        VisualElement line = new VisualElement();
        line.AddToClassList("qf-property");
        Label nameLabel = new Label(name);
        nameLabel.AddToClassList("qf-property-name");
        line.Add(nameLabel);
        Label valueLabel = new Label(value);
        valueLabel.AddToClassList("qf-property-value");
        line.Add(valueLabel);
        inspector.Add(line);
    }

    private void AddNote(string text)
    {
        Label label = new Label(text);
        label.AddToClassList("qf-note");
        inspector.Add(label);
    }

    // A clickable summary of another row; selecting it reveals and highlights the row in the tree.
    private void AddLinkCard(FlowRow target)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("qf-link-card");
        card.AddToClassList(RowModifier(target));
        card.tooltip = "Show in the tree";

        Label badge = new Label(target.Label);
        badge.AddToClassList("qf-badge");
        card.Add(badge);

        Label text = new Label(DisplayTitle(target));
        text.AddToClassList("qf-link-text");
        card.Add(text);

        Label meta = new Label(RowMeta(target));
        meta.AddToClassList("qf-row-meta");
        card.Add(meta);

        string key = target.Key;
        card.RegisterCallback<ClickEvent>(evt => Select(key, true));
        inspector.Add(card);
    }

    // ---------------- Helpers ----------------

    private void OpenClassicEditor()
    {
        if (currentQuestionnaire != null)
            onOpenClassicEditor?.Invoke(currentLevel, currentQuestionnaire);
    }

    private void SetSummary(string text)
    {
        if (summaryLabel != null)
            summaryLabel.text = text;
    }

    private void SetBanner(string text, bool isError = false)
    {
        if (issueBanner == null)
            return;
        issueBanner.text = text ?? string.Empty;
        issueBanner.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        issueBanner.EnableInClassList("qf-issue-banner--error", isError);
    }

    private void SetTreeToolsEnabled(bool enabled)
    {
        expandAllButton?.SetEnabled(enabled);
        collapseAllButton?.SetEnabled(enabled);
    }

    private static void PrepareNextStepButton(Button button)
    {
        if (button == null)
            return;
        button.SetEnabled(false);
        button.tooltip = NextStepTooltip;
    }

    private static void Bind(Button button, Action action)
    {
        if (button != null && action != null)
            button.clicked += action;
    }

    private static Label CreateStateLabel(string text)
    {
        Label label = new Label(text);
        label.AddToClassList("qf-state");
        return label;
    }

    private static string PointsText(int points) => points == 1 || points == -1 ? points + " pt" : points + " pts";

    private static string Plural(int count, string singular, string plural) => count == 1 ? singular : plural;
}

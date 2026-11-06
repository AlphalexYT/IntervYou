using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Questionnaire workspace, one screen at a time:
///   Questionnaire (main questions) > Question (its triggers) > Trigger (its follow-up question) > Follow-up question > ...
/// Every screen has the same layout: header (what it is + Edit), one section listing the level below (+ Add),
/// and a discreet delete action confirmed in place. Reads with QuestionFlowService/QuestionFlowAnalyzer and
/// writes only through QuestionFlowEditService (business rules enforced there). Changes are explicit (Save / Cancel);
/// leaving a form with unsaved input asks Save / Discard / Stay. Plain C# class owned by QuestionnaireController.
/// </summary>
public sealed class QuestionFlowController
{
    private enum FrameKind { Questionnaire, Question, Trigger }

    private sealed class Frame
    {
        public FrameKind Kind;
        public int Id;
        public Frame(FrameKind kind, int id) { Kind = kind; Id = id; }
    }

    private const string EditTitle = "title";
    private const string EditNewMain = "new-main";
    private const string EditNewTrigger = "new-trigger";
    private const string EditTrigger = "trigger";
    private const string EditNewFollowUp = "new-followup";

    private readonly NavigationController navigationController;
    private readonly QuestionFlowService flowService = new QuestionFlowService();
    private readonly QuestionFlowEditService editService = new QuestionFlowEditService();
    private readonly Action onBack;

    private readonly VisualElement page;
    private readonly VisualElement crumbs;
    private readonly VisualElement screen;
    private readonly ScrollView scroll;
    private readonly VisualElement dialogLayer;

    private readonly List<Frame> stack = new List<Frame>();
    private S_Niveau currentLevel;
    private S_Questionnaire currentQuestionnaire;
    private QuestionFlowData data;
    private QuestionFlowTree tree;
    private readonly Dictionary<int, FlowBranch> branchesByTrigger = new Dictionary<int, FlowBranch>();
    private readonly Dictionary<int, FlowNode> ownersByTrigger = new Dictionary<int, FlowNode>();

    // Explicit-save editing state (nothing is written before Save).
    private string editMode;
    private TextField textField;
    private IntegerField pointsField;
    private Label formError;
    private string initialText = string.Empty;
    private int initialPoints;
    private bool confirmingDelete;
    private string deleteMessage;
    private FlowDeletionPlan pendingPlan;

    public QuestionFlowController(VisualElement root, NavigationController navigationController, Action onBack)
    {
        this.navigationController = navigationController;
        this.onBack = onBack;

        page = root?.Q<VisualElement>("question-flow-page");
        if (page == null)
        {
            Debug.LogError("[FLOW UI] UXML container 'question-flow-page' is missing from MainLayout.");
            return;
        }

        // The template container must fill the page so the screen scrolls inside the content area.
        TemplateContainer template = page.Q<TemplateContainer>();
        if (template != null)
        {
            template.style.flexGrow = 1;
            template.style.flexShrink = 1;
            template.style.minHeight = 0;
        }

        crumbs = page.Q<VisualElement>("qf-crumbs");
        screen = page.Q<VisualElement>("qf-screen");
        scroll = page.Q<ScrollView>("qf-scroll");
        dialogLayer = page.Q<VisualElement>("qf-dialog-layer");

        if (navigationController != null)
            navigationController.AddLeaveGuard(GuardNavigation);
    }

    // ---------------- Opening / loading ----------------

    public void Open(S_Niveau level, S_Questionnaire questionnaire)
    {
        if (page == null || questionnaire == null)
            return;

        currentLevel = level;
        currentQuestionnaire = questionnaire;
        stack.Clear();
        stack.Add(new Frame(FrameKind.Questionnaire, questionnaire.IdQuestionnaire));
        ResetEditing();
        HideDialog();

        navigationController?.ShowQuestionFlow(currentLevel != null ? currentLevel.Nom : string.Empty, questionnaire.Titre);
        if (Load())
            Render(true);
    }

    private bool Load()
    {
        try
        {
            data = flowService.LoadQuestionnaireFlow(currentQuestionnaire.IdQuestionnaire);
            tree = QuestionFlowAnalyzer.Analyze(data);
        }
        catch (Exception exception)
        {
            Debug.LogError("[FLOW UI] Could not load questionnaire " + currentQuestionnaire.IdQuestionnaire + ":\n" + exception);
            data = null;
            tree = null;
            crumbs?.Clear();
            screen?.Clear();
            screen?.Add(UIEmptyStateFactory.Create(
                "The questions could not be loaded",
                "Your data was not changed. Try again in a moment.",
                "Retry",
                () => { if (Load()) Render(true); }));
            return false;
        }

        branchesByTrigger.Clear();
        ownersByTrigger.Clear();
        foreach (FlowNode node in tree.NodesByQuestionId.Values)
        {
            foreach (FlowBranch branch in node.Branches)
            {
                branchesByTrigger[branch.Trigger.IdTrigger] = branch;
                ownersByTrigger[branch.Trigger.IdTrigger] = node;
            }
        }

        // Drop the screens whose element no longer exists.
        for (int i = 1; i < stack.Count; i++)
        {
            bool exists = stack[i].Kind == FrameKind.Question
                ? tree.NodesByQuestionId.ContainsKey(stack[i].Id)
                : branchesByTrigger.ContainsKey(stack[i].Id);
            if (!exists)
            {
                stack.RemoveRange(i, stack.Count - i);
                break;
            }
        }
        return true;
    }

    private void Reload()
    {
        if (Load())
            Render(false);
    }

    // ---------------- Navigation ----------------

    private Frame Current => stack[stack.Count - 1];

    private void Push(Frame frame)
    {
        stack.Add(frame);
        ResetEditing();
        Render(true);
    }

    private void GoTo(int index)
    {
        if (index < 0 || index >= stack.Count)
            return;
        stack.RemoveRange(index + 1, stack.Count - index - 1);
        ResetEditing();
        Render(true);
    }

    private string FrameLabel(Frame frame)
    {
        switch (frame.Kind)
        {
            case FrameKind.Questionnaire:
                return string.IsNullOrWhiteSpace(currentQuestionnaire.Titre) ? "Untitled questionnaire" : currentQuestionnaire.Titre.Trim();
            case FrameKind.Question:
                FlowNode node = tree.NodesByQuestionId[frame.Id];
                return node.IsMain ? "Question " + (tree.MainQuestions.IndexOf(node) + 1) : "Follow-up question";
            default:
                return "Trigger “" + Short(branchesByTrigger[frame.Id].Trigger.Keyword, 30) + "”";
        }
    }

    // ---------------- Rendering ----------------

    private void Render(bool scrollToTop)
    {
        if (tree == null)
            return;

        RenderCrumbs();
        screen.Clear();
        textField = null;
        pointsField = null;
        formError = null;

        Frame frame = Current;
        if (frame.Kind == FrameKind.Questionnaire)
            RenderQuestionnaire();
        else if (frame.Kind == FrameKind.Question)
            RenderQuestion(tree.NodesByQuestionId[frame.Id]);
        else
            RenderTrigger(branchesByTrigger[frame.Id], ownersByTrigger[frame.Id]);

        if (scrollToTop && scroll != null)
            scroll.scrollOffset = Vector2.zero;
        if (textField != null)
        {
            TextField focusTarget = textField;
            focusTarget.schedule.Execute(() => focusTarget.Focus()).ExecuteLater(30);
        }
    }

    private void RenderCrumbs()
    {
        crumbs.Clear();
        crumbs.Add(Btn("Questionnaires", "qf-crumb-link", "qf-crumb-0", () => RequestLeave(() => onBack?.Invoke())));
        for (int i = 0; i < stack.Count; i++)
        {
            Label separator = new Label("›");
            separator.AddToClassList("qf-crumb-sep");
            crumbs.Add(separator);

            string text = FrameLabel(stack[i]);
            if (i == stack.Count - 1)
            {
                Label current = new Label(text) { name = "qf-crumb-current" };
                current.AddToClassList("qf-crumb-current");
                crumbs.Add(current);
            }
            else
            {
                int target = i;
                crumbs.Add(Btn(text, "qf-crumb-link", "qf-crumb-" + (i + 1), () => RequestLeave(() => GoTo(target))));
            }
        }
    }

    // Questionnaire screen: its main questions, in order.
    private void RenderQuestionnaire()
    {
        screen.Add(Header(KindRow("Questionnaire"), FrameLabel(Current), null));

        screen.Add(Section("Main questions", "+ Add main question", "qf-add-main",
            () => RequestLeave(() => StartEdit(EditNewMain, string.Empty, 0))));
        screen.Add(Hint("Asked to the student in this order."));

        if (editMode == EditNewMain)
            screen.Add(TextForm("Question", "Tell me about yourself.", "Save question"));

        int unlinked = data.Questions.Count - tree.NodesByQuestionId.Count;
        if (unlinked > 0)
        {
            Label alert = new Label(unlinked + (unlinked == 1 ? " question of this questionnaire is" : " questions of this questionnaire are") +
                                    " not linked to the interview flow and cannot be shown here.");
            alert.AddToClassList("qf-alert");
            screen.Add(alert);
        }

        List<FlowNode> mains = tree.MainQuestions;
        if (mains.Count == 0 && editMode != EditNewMain)
            screen.Add(Empty("No main question yet.", null, null, null));

        for (int i = 0; i < mains.Count; i++)
        {
            FlowNode node = mains[i];
            int questionId = node.Question.IdQuestion;
            VisualElement row = Row("qf-row-q-" + questionId, i == mains.Count - 1,
                () => RequestLeave(() => Push(new Frame(FrameKind.Question, questionId))));

            Label number = new Label((i + 1).ToString());
            number.AddToClassList("qf-num");
            row.Add(number);
            row.Add(RowText(node.Question.Text));
            row.Add(Meta(Plural(node.Branches.Count, "trigger")));

            Button up = MoveButton("↑", "Move up", "qf-up-" + questionId, () => RequestLeave(() => Move(questionId, -1)));
            // An arrow that cannot be used is hidden (not greyed out) and keeps its place so the rows stay aligned.
            up.style.visibility = i > 0 ? Visibility.Visible : Visibility.Hidden;
            row.Add(up);
            Button down = MoveButton("↓", "Move down", "qf-down-" + questionId, () => RequestLeave(() => Move(questionId, 1)));
            down.style.visibility = i < mains.Count - 1 ? Visibility.Visible : Visibility.Hidden;
            row.Add(down);
            row.Add(Chevron());
            screen.Add(row);
        }
        screen.Add(Spacer(18));
    }

    // Question screen (main or follow-up): its text and its triggers.
    private void RenderQuestion(FlowNode node)
    {
        VisualElement kind;
        if (node.IsMain)
        {
            kind = KindRow("Main question " + (tree.MainQuestions.IndexOf(node) + 1));
        }
        else
        {
            kind = KindRow("Follow-up question · asked when");
            kind.Add(Chip(node.Parent.Trigger.Keyword, false));
            Label end = new Label("is detected");
            end.AddToClassList("qf-kind");
            kind.Add(end);
        }

        bool editingTitle = editMode == EditTitle;
        string questionText = node.Question.Text;
        screen.Add(Header(kind, editingTitle ? null : QuestionText(questionText),
            editingTitle ? null : (Action)(() => RequestLeave(() => StartEdit(EditTitle, questionText, 0)))));
        if (editingTitle)
        {
            VisualElement form = TextForm("Question", null, "Save");
            form.AddToClassList("qf-form--head");
            screen.Add(form);
        }

        screen.Add(Section("Triggers", "+ Add trigger", "qf-add-trigger",
            () => RequestLeave(() => StartEdit(EditNewTrigger, string.Empty, 1))));
        screen.Add(Hint("Keywords detected in the student’s answer to this question."));

        if (editMode == EditNewTrigger)
            screen.Add(TriggerForm("Save trigger"));

        if (node.Branches.Count == 0 && editMode != EditNewTrigger)
            screen.Add(Empty("No trigger on this question.", null, null, null));

        for (int i = 0; i < node.Branches.Count; i++)
        {
            FlowBranch branch = node.Branches[i];
            int triggerId = branch.Trigger.IdTrigger;
            VisualElement row = Row("qf-row-t-" + triggerId, i == node.Branches.Count - 1,
                () => RequestLeave(() => Push(new Frame(FrameKind.Trigger, triggerId))));
            row.Add(Chip(branch.Trigger.Keyword, false));
            row.Add(Meta(Plural(branch.Trigger.Points, "pt")));
            row.Add(RowSpacer());
            row.Add(Meta(branch.FollowUp != null ? "↳ Follow-up question" : "No follow-up question"));
            row.Add(Chevron());
            screen.Add(row);
        }

        int questionId = node.Question.IdQuestion;
        bool isMain = node.IsMain;
        screen.Add(Footer("Delete this question",
            () => AskDelete(editService.PlanDeleteQuestion(questionId), "this question", !isMain),
            () => AfterDelete(editService.DeleteQuestion(questionId))));
    }

    // Trigger screen: keyword, points and its follow-up question.
    private void RenderTrigger(FlowBranch branch, FlowNode owner)
    {
        FlowTrigger trigger = branch.Trigger;
        bool editing = editMode == EditTrigger;

        VisualElement head = new VisualElement();
        head.AddToClassList("qf-head");
        VisualElement headText = new VisualElement();
        headText.AddToClassList("qf-head-text");
        headText.Add(KindRow("Trigger on “" + Short(owner.Question.Text, 70) + "”"));
        headText.Add(Chip(trigger.Keyword, true));
        head.Add(headText);
        if (!editing)
            head.Add(Btn("Edit", "qf-btn", "qf-edit",
                () => RequestLeave(() => StartEdit(EditTrigger, trigger.Keyword, trigger.Points))));
        screen.Add(head);

        if (editing)
        {
            VisualElement form = TriggerForm("Save");
            form.AddToClassList("qf-form--head");
            screen.Add(form);
        }
        else
        {
            VisualElement props = new VisualElement();
            props.AddToClassList("qf-props");
            VisualElement points = new VisualElement();
            Label label = new Label("Points");
            label.AddToClassList("qf-prop-label");
            Label value = new Label(trigger.Points.ToString()) { name = "qf-points-value" };
            value.AddToClassList("qf-prop-value");
            points.Add(label);
            points.Add(value);
            props.Add(points);
            screen.Add(props);
        }

        screen.Add(Section("Follow-up question", null, null, null));
        screen.Add(Hint("Asked when this keyword is detected."));

        if (branch.FollowUp != null)
        {
            int followUpId = branch.FollowUp.Question.IdQuestion;
            VisualElement row = Row("qf-row-fu", true,
                () => RequestLeave(() => Push(new Frame(FrameKind.Question, followUpId))));
            Label icon = new Label("↳");
            icon.AddToClassList("qf-row-icon");
            row.Add(icon);
            row.Add(RowText(branch.FollowUp.Question.Text));
            row.Add(Meta(Plural(branch.FollowUp.Branches.Count, "trigger")));
            row.Add(Chevron());
            screen.Add(row);
        }
        else if (editMode == EditNewFollowUp)
        {
            screen.Add(TextForm("Follow-up question", "Can you describe a professional challenge?", "Save follow-up question"));
        }
        else
        {
            screen.Add(Empty("No follow-up question for this trigger.", "+ Create follow-up question", "qf-create-followup",
                () => RequestLeave(() => StartEdit(EditNewFollowUp, string.Empty, 0))));
        }

        int triggerId = trigger.IdTrigger;
        screen.Add(Footer("Delete trigger",
            () => AskDelete(editService.PlanDeleteTrigger(triggerId), "this trigger", false),
            () => AfterDelete(editService.DeleteTrigger(triggerId))));
    }

    // ---------------- Editing ----------------

    private void StartEdit(string mode, string text, int points)
    {
        editMode = mode;
        initialText = (text ?? string.Empty).Trim();
        initialPoints = points;
        confirmingDelete = false;
        deleteMessage = null;
        Render(false);
    }

    private void CancelEdit()
    {
        editMode = null;
        Render(false);
    }

    private bool Save()
    {
        if (editMode == null)
            return true;

        Frame frame = Current;
        string text = textField != null ? textField.value ?? string.Empty : string.Empty;
        int points = pointsField != null ? pointsField.value : 0;
        FlowEditResult result;

        switch (editMode)
        {
            case EditNewMain:
                result = editService.AddMainQuestion(currentQuestionnaire.IdQuestionnaire, text);
                break;
            case EditTitle:
                result = editService.UpdateQuestionText(frame.Id, text);
                break;
            case EditNewTrigger:
                result = editService.AddTrigger(frame.Id, text, points, null);
                break;
            case EditTrigger:
                result = editService.UpdateTrigger(frame.Id, text, points, null);
                break;
            case EditNewFollowUp:
            {
                FlowTrigger trigger = branchesByTrigger[frame.Id].Trigger;
                result = string.IsNullOrWhiteSpace(text)
                    ? FlowEditResult.Fail("Enter the follow-up question.")
                    : editService.UpdateTrigger(frame.Id, trigger.Keyword, trigger.Points, text);
                break;
            }
            default:
                return true;
        }

        if (!result.Success)
        {
            if (formError != null)
                formError.text = result.Error;
            return false;
        }

        editMode = null;
        Reload();
        return true;
    }

    private void Move(int questionId, int direction)
    {
        FlowEditResult result = editService.MoveMainQuestion(questionId, direction);
        if (!result.Success)
            Debug.LogWarning("[FLOW UI] " + result.Error);
        Reload();
    }

    private bool IsDirty()
    {
        if (editMode == null || textField == null)
            return false;
        if ((textField.value ?? string.Empty).Trim() != initialText)
            return true;
        return pointsField != null && pointsField.value != initialPoints;
    }

    private void ResetEditing()
    {
        editMode = null;
        confirmingDelete = false;
        deleteMessage = null;
        pendingPlan = null;
    }

    // ---------------- Deleting (confirmed in place) ----------------

    private void AskDelete(FlowDeletionPlan plan, string subject, bool keepsTrigger)
    {
        editMode = null;
        pendingPlan = plan;
        confirmingDelete = true;
        if (!plan.Allowed)
        {
            deleteMessage = plan.BlockReason;
        }
        else
        {
            bool onQuestion = Current.Kind == FrameKind.Question;
            int followUps = Math.Max(0, plan.QuestionIds.Count - (onQuestion ? 1 : 0));
            string below = followUps == 0
                ? string.Empty
                : onQuestion
                    ? " and the " + Plural(followUps, "follow-up question") + " below it"
                    : " and its " + Plural(followUps, "follow-up question");
            deleteMessage = "Delete " + subject + below + "?" +
                            (keepsTrigger ? " Its trigger is kept, without follow-up question." : string.Empty);
        }
        Render(false);
    }

    private void AfterDelete(FlowEditResult result)
    {
        if (!result.Success)
        {
            pendingPlan = new FlowDeletionPlan { Allowed = false, BlockReason = result.Error };
            deleteMessage = result.Error;
            Render(false);
            return;
        }
        ResetEditing();
        if (stack.Count > 1)
            stack.RemoveAt(stack.Count - 1);
        if (Load())
            Render(true);
    }

    private VisualElement Footer(string linkText, Action askDelete, Action delete)
    {
        VisualElement footer = new VisualElement();
        footer.AddToClassList("qf-foot");
        if (!confirmingDelete)
        {
            footer.Add(Btn(linkText, "qf-delete-link", "qf-delete", () => RequestLeave(askDelete)));
            return footer;
        }

        VisualElement box = new VisualElement { name = "qf-confirm" };
        box.AddToClassList("qf-confirm");
        Label message = new Label(deleteMessage);
        message.AddToClassList("qf-confirm-text");
        box.Add(message);
        if (pendingPlan != null && pendingPlan.Allowed)
        {
            box.Add(Btn("Cancel", "qf-btn", "qf-cancel-delete", () => { confirmingDelete = false; Render(false); }));
            box.Add(Btn("Delete", "qf-btn qf-btn--danger", "qf-confirm-delete", delete));
        }
        else
        {
            box.Add(Btn("OK", "qf-btn", "qf-cancel-delete", () => { confirmingDelete = false; Render(false); }));
        }
        footer.Add(box);
        return footer;
    }

    // ---------------- Unsaved changes ----------------

    private bool IsVisible => page != null && page.panel != null && page.resolvedStyle.display == DisplayStyle.Flex;

    // Used by the sidebar (NavigationController) and by every navigation inside the workspace.
    private bool GuardNavigation(Action proceed)
    {
        if (!IsVisible || !IsDirty())
            return false;
        ShowUnsavedDialog(proceed);
        return true;
    }

    private void RequestLeave(Action proceed)
    {
        if (!IsDirty())
        {
            proceed?.Invoke();
            return;
        }
        ShowUnsavedDialog(proceed);
    }

    private void ShowUnsavedDialog(Action proceed)
    {
        if (dialogLayer == null)
            return;
        dialogLayer.Clear();
        VisualElement dialog = new VisualElement { name = "qf-dialog" };
        dialog.AddToClassList("qf-dialog");
        Label title = new Label("Unsaved changes");
        title.AddToClassList("qf-dialog-title");
        dialog.Add(title);
        Label text = new Label("You have changes that are not saved yet.");
        text.AddToClassList("qf-dialog-text");
        dialog.Add(text);
        VisualElement actions = new VisualElement();
        actions.AddToClassList("qf-dialog-actions");
        actions.Add(Btn("Stay", "qf-btn", "qf-dialog-stay", HideDialog));
        actions.Add(Btn("Discard", "qf-btn", "qf-dialog-discard", () =>
        {
            HideDialog();
            editMode = null;
            textField = null;
            proceed?.Invoke();
        }));
        actions.Add(Btn("Save", "qf-btn qf-btn--primary", "qf-dialog-save", () =>
        {
            HideDialog();
            if (Save())
                proceed?.Invoke();
        }));
        dialog.Add(actions);
        dialogLayer.Add(dialog);
        dialogLayer.style.display = DisplayStyle.Flex;
        dialogLayer.BringToFront();
    }

    private void HideDialog()
    {
        if (dialogLayer == null)
            return;
        dialogLayer.Clear();
        dialogLayer.style.display = DisplayStyle.None;
    }

    // ---------------- Building blocks ----------------

    private VisualElement Header(VisualElement kindRow, string title, Action onEdit)
    {
        VisualElement head = new VisualElement();
        head.AddToClassList("qf-head");
        VisualElement text = new VisualElement();
        text.AddToClassList("qf-head-text");
        text.Add(kindRow);
        if (title != null)
        {
            Label titleLabel = new Label(title) { name = "qf-title" };
            titleLabel.AddToClassList("qf-title");
            text.Add(titleLabel);
        }
        head.Add(text);
        if (onEdit != null)
            head.Add(Btn("Edit", "qf-btn", "qf-edit", onEdit));
        return head;
    }

    private static VisualElement KindRow(string text)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("qf-kind-row");
        Label label = new Label(text);
        label.AddToClassList("qf-kind");
        row.Add(label);
        return row;
    }

    private static VisualElement Section(string title, string buttonText, string buttonName, Action onAdd)
    {
        VisualElement section = new VisualElement();
        section.AddToClassList("qf-sec");
        Label label = new Label(title);
        label.AddToClassList("qf-sec-title");
        section.Add(label);
        if (buttonText != null)
            section.Add(Btn(buttonText, "qf-btn qf-btn--primary", buttonName, onAdd));
        return section;
    }

    private static Label Hint(string text)
    {
        Label label = new Label(text);
        label.AddToClassList("qf-hint");
        return label;
    }

    private static VisualElement Row(string name, bool last, Action onClick)
    {
        VisualElement row = new VisualElement { name = name };
        row.AddToClassList("qf-row");
        if (last)
            row.AddToClassList("qf-row--last");
        row.RegisterCallback<ClickEvent>(evt => onClick());
        return row;
    }

    private static Label RowText(string text)
    {
        Label label = new Label(QuestionText(text));
        label.AddToClassList("qf-row-text");
        return label;
    }

    private static VisualElement RowSpacer()
    {
        VisualElement spacer = new VisualElement();
        spacer.AddToClassList("qf-row-spacer");
        return spacer;
    }

    private static Label Meta(string text)
    {
        Label label = new Label(text);
        label.AddToClassList("qf-row-meta");
        return label;
    }

    private static Label Chevron()
    {
        Label label = new Label("›");
        label.AddToClassList("qf-chevron");
        return label;
    }

    private static Label Chip(string keyword, bool large)
    {
        Label chip = new Label(string.IsNullOrWhiteSpace(keyword) ? "(no keyword)" : keyword.Trim());
        chip.AddToClassList("qf-chip");
        if (large)
            chip.AddToClassList("qf-chip--large");
        return chip;
    }

    private static VisualElement Empty(string text, string buttonText, string buttonName, Action onClick)
    {
        VisualElement box = new VisualElement();
        box.AddToClassList("qf-empty");
        Label label = new Label(text);
        label.AddToClassList("qf-empty-text");
        box.Add(label);
        if (buttonText != null)
            box.Add(Btn(buttonText, "qf-btn qf-btn--primary", buttonName, onClick));
        return box;
    }

    private static VisualElement Spacer(float height)
    {
        VisualElement spacer = new VisualElement();
        spacer.style.height = height;
        return spacer;
    }

    private static Button Btn(string text, string classes, string name, Action onClick)
    {
        Button button = new Button(() => onClick?.Invoke()) { text = text };
        if (!string.IsNullOrEmpty(name))
            button.name = name;
        foreach (string cssClass in classes.Split(' '))
            button.AddToClassList(cssClass);
        return button;
    }

    private static Button MoveButton(string text, string tooltip, string name, Action onClick)
    {
        Button button = Btn(text, "qf-move", name, onClick);
        button.tooltip = tooltip;
        // Moving must not also open the row.
        button.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
        return button;
    }

    private VisualElement TextForm(string label, string placeholder, string saveText)
    {
        VisualElement form = new VisualElement { name = "qf-form" };
        form.AddToClassList("qf-form");
        Label caption = new Label(label);
        caption.AddToClassList("qf-label");
        form.Add(caption);
        textField = NewTextField(placeholder, true, QuestionFlowEditService.MaxQuestionLength);
        textField.name = "qf-field-text";
        textField.value = initialText;
        form.Add(textField);
        AddFormFooter(form, saveText);
        return form;
    }

    private VisualElement TriggerForm(string saveText)
    {
        VisualElement form = new VisualElement { name = "qf-form" };
        form.AddToClassList("qf-form");
        VisualElement row = new VisualElement();
        row.AddToClassList("qf-form-row");

        VisualElement keyword = new VisualElement();
        keyword.AddToClassList("qf-field");
        keyword.AddToClassList("qf-field--grow");
        Label keywordLabel = new Label("Keyword");
        keywordLabel.AddToClassList("qf-label");
        keyword.Add(keywordLabel);
        textField = NewTextField("experience", false, QuestionFlowEditService.MaxKeywordLength);
        textField.name = "qf-field-keyword";
        textField.value = initialText;
        keyword.Add(textField);
        row.Add(keyword);

        VisualElement points = new VisualElement();
        points.AddToClassList("qf-field");
        points.AddToClassList("qf-field--points");
        Label pointsLabel = new Label("Points");
        pointsLabel.AddToClassList("qf-label");
        points.Add(pointsLabel);
        pointsField = new IntegerField { name = "qf-field-points", value = initialPoints };
        pointsField.AddToClassList("qf-input");
        points.Add(pointsField);
        row.Add(points);

        form.Add(row);
        AddFormFooter(form, saveText);
        return form;
    }

    private void AddFormFooter(VisualElement form, string saveText)
    {
        formError = new Label(string.Empty) { name = "qf-form-error" };
        formError.AddToClassList("qf-error");
        form.Add(formError);
        VisualElement actions = new VisualElement();
        actions.AddToClassList("qf-form-actions");
        actions.Add(Btn("Cancel", "qf-btn", "qf-cancel", CancelEdit));
        actions.Add(Btn(saveText, "qf-btn qf-btn--primary", "qf-save", () => Save()));
        form.Add(actions);
    }

    private static TextField NewTextField(string placeholder, bool multiline, int maxLength)
    {
        TextField field = new TextField { multiline = multiline, maxLength = maxLength };
        field.AddToClassList("qf-input");
        if (multiline)
            field.AddToClassList("qf-input--multiline");
        if (!string.IsNullOrEmpty(placeholder))
        {
            field.textEdition.placeholder = placeholder;
            field.textEdition.hidePlaceholderOnFocus = true;
        }
        return field;
    }

    private static string QuestionText(string text) =>
        string.IsNullOrWhiteSpace(text) ? "(empty question)" : text.Trim();

    private static string Short(string text, int max)
    {
        string value = string.IsNullOrWhiteSpace(text) ? string.Empty : text.Trim();
        return value.Length <= max ? value : value.Substring(0, max - 1).TrimEnd() + "…";
    }

    private static string Plural(int count, string word) => count + " " + word + (count == 1 ? string.Empty : "s");
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Questionnaire editor (QuestionFlowView.uxml), one screen at a time:
//   Questionnaire (main questions) > Question (its triggers) > Trigger (its follow-up question) > Follow-up question > ...
// The breadcrumb at the top goes back to any previous screen. All changes go through QuestionFlowService.
public class QuestionFlowController
{
    private readonly NavigationController navigation;
    private readonly QuestionFlowService service = new QuestionFlowService();
    private readonly Action onBack;
    private readonly VisualElement crumbs, screen;
    private readonly ScrollView scroll;

    private S_Niveau level;
    private S_Questionnaire questionnaire;
    private QuestionFlow flow;

    // Screens opened from the questionnaire: a question id (>0) or a trigger id (stored as -id).
    private readonly List<int> path = new List<int>();

    // Form currently open on the screen (only one at a time)
    private string openForm;      // "question", "edit-question", "trigger", "edit-trigger", "follow-up", "delete"
    private TextField textField;
    private IntegerField pointsField;
    private Label formError;

    public QuestionFlowController(VisualElement root, NavigationController navigation, Action onBack)
    {
        this.navigation = navigation;
        this.onBack = onBack;
        VisualElement page = root.Q("question-flow-page");
        page.Q<TemplateContainer>().style.flexGrow = 1; // the screen scrolls inside the page
        crumbs = page.Q("qf-crumbs");
        screen = page.Q("qf-screen");
        scroll = page.Q<ScrollView>("qf-scroll");
    }

    public void Open(S_Niveau level, S_Questionnaire questionnaire)
    {
        this.level = level;
        this.questionnaire = questionnaire;
        path.Clear();
        navigation.ShowQuestionFlow(level.Nom, questionnaire.Titre);
        Reload();
    }

    // Reads the flow again and redraws the current screen.
    private void Reload()
    {
        flow = service.Load(questionnaire.IdQuestionnaire);
        // Forget screens whose question or trigger was deleted
        int stillThere = path.FindIndex(id => id > 0 ? !flow.Questions.ContainsKey(id) : !flow.Triggers.ContainsKey(-id));
        if (stillThere >= 0)
            path.RemoveRange(stillThere, path.Count - stillThere);
        openForm = null;
        Draw();
    }

    private void GoTo(int depth)
    {
        path.RemoveRange(depth, path.Count - depth);
        openForm = null;
        Draw();
        scroll.scrollOffset = Vector2.zero;
    }

    private void OpenScreen(int id)
    {
        path.Add(id);
        openForm = null;
        Draw();
        scroll.scrollOffset = Vector2.zero;
    }

    private void ShowForm(string form)
    {
        openForm = form;
        Draw();
    }

    // ---------------- Drawing ----------------

    private void Draw()
    {
        DrawCrumbs();
        screen.Clear();
        textField = null;
        pointsField = null;
        formError = null;

        if (path.Count == 0)
            DrawQuestionnaire();
        else if (path[path.Count - 1] > 0)
            DrawQuestion(flow.Questions[path[path.Count - 1]]);
        else
            DrawTrigger(flow.Triggers[-path[path.Count - 1]]);

        textField?.schedule.Execute(() => textField?.Focus()).ExecuteLater(30);
    }

    private void DrawCrumbs()
    {
        crumbs.Clear();
        crumbs.Add(UI.Button("Questionnaires", onBack, "qf-crumb-link"));
        for (int i = 0; i <= path.Count; i++)
        {
            crumbs.Add(UI.Label("›", "qf-crumb-sep"));
            string text = i == 0 ? questionnaire.Titre : ScreenName(path[i - 1]);
            int depth = i;
            if (i == path.Count)
                crumbs.Add(UI.Label(text, "qf-crumb-current"));
            else
                crumbs.Add(UI.Button(text, () => GoTo(depth), "qf-crumb-link"));
        }
    }

    private string ScreenName(int id)
    {
        if (id < 0)
            return "Trigger “" + flow.Triggers[-id].Keyword + "”";
        FlowQuestion q = flow.Questions[id];
        return q.IsMain ? "Question " + (flow.MainQuestions.IndexOf(q) + 1) : "Follow-up question";
    }

    // Questionnaire screen: the main questions, in the order they are asked.
    private void DrawQuestionnaire()
    {
        screen.Add(Header("Questionnaire", questionnaire.Titre, null));
        screen.Add(Section("Main questions", "+ Add main question", () => ShowForm("question")));
        screen.Add(UI.Label("Asked to the student in this order.", "qf-hint"));
        if (openForm == "question")
            screen.Add(TextForm("Question", "", "Save question", () => service.AddMainQuestion(questionnaire.IdQuestionnaire, textField.value)));
        if (flow.MainQuestions.Count == 0 && openForm == null)
            screen.Add(Empty("No main question yet."));

        List<FlowQuestion> mains = flow.MainQuestions;
        for (int i = 0; i < mains.Count; i++)
        {
            FlowQuestion question = mains[i];
            VisualElement row = Row(() => OpenScreen(question.Id), i == mains.Count - 1);
            row.Add(UI.Label((i + 1).ToString(), "qf-num"));
            row.Add(UI.Label(question.Text, "qf-row-text"));
            row.Add(UI.Label(UI.Count(question.Triggers.Count, "trigger"), "qf-row-meta"));
            row.Add(MoveButton("↑", i > 0, () => Move(question, -1)));
            row.Add(MoveButton("↓", i < mains.Count - 1, () => Move(question, 1)));
            row.Add(UI.Label("›", "qf-chevron"));
            screen.Add(row);
        }
    }

    // Question screen (main or follow-up): its text and its triggers.
    private void DrawQuestion(FlowQuestion question)
    {
        string kind = question.IsMain
            ? "Main question " + (flow.MainQuestions.IndexOf(question) + 1)
            : "Follow-up question · asked when “" + question.ParentTrigger.Keyword + "” is detected";
        if (openForm == "edit-question")
        {
            screen.Add(Header(kind, null, null));
            screen.Add(TextForm("Question", question.Text, "Save", () => service.UpdateQuestionText(question.Id, textField.value)));
        }
        else
            screen.Add(Header(kind, question.Text, () => ShowForm("edit-question")));

        screen.Add(Section("Triggers", "+ Add trigger", () => ShowForm("trigger")));
        screen.Add(UI.Label("Keywords detected in the student’s answer to this question.", "qf-hint"));
        if (openForm == "trigger")
            screen.Add(TriggerForm("", 1, "Save trigger", () => service.AddTrigger(question.Id, textField.value, pointsField.value)));
        if (question.Triggers.Count == 0 && openForm != "trigger")
            screen.Add(Empty("No trigger on this question."));

        for (int i = 0; i < question.Triggers.Count; i++)
        {
            FlowTrigger trigger = question.Triggers[i];
            VisualElement row = Row(() => OpenScreen(-trigger.Id), i == question.Triggers.Count - 1);
            row.Add(UI.Label(trigger.Keyword, "qf-chip"));
            row.Add(UI.Label(UI.Count(trigger.Points, "pt"), "qf-row-meta"));
            row.Add(UI.Box("qf-row-spacer"));
            row.Add(UI.Label(trigger.FollowUp != null ? "↳ Follow-up question" : "No follow-up question", "qf-row-meta"));
            row.Add(UI.Label("›", "qf-chevron"));
            screen.Add(row);
        }

        screen.Add(DeleteFooter("Delete this question",
            "Delete this question and everything below it?" + (question.IsMain ? "" : " Its trigger is kept."),
            () => service.DeleteQuestion(question)));
    }

    // Trigger screen: keyword, points and its follow-up question.
    private void DrawTrigger(FlowTrigger trigger)
    {
        string kind = "Trigger on “" + trigger.Owner.Text + "”";
        if (openForm == "edit-trigger")
        {
            screen.Add(Header(kind, null, null));
            screen.Add(TriggerForm(trigger.Keyword, trigger.Points, "Save", () => service.UpdateTrigger(trigger.Id, textField.value, pointsField.value)));
        }
        else
        {
            screen.Add(Header(kind, "“" + trigger.Keyword + "”", () => ShowForm("edit-trigger")));
            VisualElement points = UI.Box("qf-props");
            VisualElement column = UI.Box();
            column.Add(UI.Label("Points", "qf-prop-label"));
            column.Add(UI.Label(trigger.Points.ToString(), "qf-prop-value"));
            points.Add(column);
            screen.Add(points);
        }

        screen.Add(Section("Follow-up question", null, null));
        screen.Add(UI.Label("Asked when this keyword is detected.", "qf-hint"));
        if (trigger.FollowUp != null)
        {
            VisualElement row = Row(() => OpenScreen(trigger.FollowUp.Id), true);
            row.Add(UI.Label("↳", "qf-row-icon"));
            row.Add(UI.Label(trigger.FollowUp.Text, "qf-row-text"));
            row.Add(UI.Label(UI.Count(trigger.FollowUp.Triggers.Count, "trigger"), "qf-row-meta"));
            row.Add(UI.Label("›", "qf-chevron"));
            screen.Add(row);
        }
        else if (openForm == "follow-up")
            screen.Add(TextForm("Follow-up question", "", "Save follow-up question", () => service.AddFollowUp(questionnaire.IdQuestionnaire, trigger, textField.value)));
        else
        {
            VisualElement empty = Empty("No follow-up question for this trigger.");
            empty.Add(UI.Button("+ Create follow-up question", () => ShowForm("follow-up"), "qf-btn", "qf-btn--primary"));
            screen.Add(empty);
        }

        screen.Add(DeleteFooter("Delete trigger", "Delete this trigger and its follow-up question?", () => service.DeleteTrigger(trigger)));
    }

    private void Move(FlowQuestion question, int direction)
    {
        service.MoveMainQuestion(flow, question, direction);
        Reload();
    }

    // ---------------- Building blocks ----------------

    private VisualElement Header(string kind, string title, Action onEdit)
    {
        VisualElement head = UI.Box("qf-head");
        VisualElement text = UI.Box("qf-head-text");
        text.Add(UI.Label(kind, "qf-kind"));
        if (title != null)
            text.Add(UI.Label(title, "qf-title"));
        head.Add(text);
        if (onEdit != null && openForm == null)
            head.Add(UI.Button("Edit", onEdit, "qf-btn"));
        return head;
    }

    private VisualElement Section(string title, string buttonText, Action onAdd)
    {
        VisualElement section = UI.Box("qf-sec");
        section.Add(UI.Label(title, "qf-sec-title"));
        if (buttonText != null && openForm == null)
            section.Add(UI.Button(buttonText, onAdd, "qf-btn", "qf-btn--primary"));
        return section;
    }

    private static VisualElement Row(Action onClick, bool last)
    {
        VisualElement row = UI.Box("qf-row");
        row.EnableInClassList("qf-row--last", last);
        row.RegisterCallback<ClickEvent>(e => onClick());
        return row;
    }

    private static Button MoveButton(string arrow, bool usable, Action onClick)
    {
        Button button = UI.Button(arrow, onClick, "qf-move");
        button.RegisterCallback<ClickEvent>(e => e.StopPropagation()); // don't open the row
        button.style.visibility = usable ? Visibility.Visible : Visibility.Hidden; // keeps the rows aligned
        return button;
    }

    private static VisualElement Empty(string text)
    {
        VisualElement box = UI.Box("qf-empty");
        box.Add(UI.Label(text, "qf-empty-text"));
        return box;
    }

    // Form with one text field. save returns null when it worked, otherwise the error to show.
    private VisualElement TextForm(string label, string value, string saveText, Func<string> save)
    {
        VisualElement form = UI.Box("qf-form");
        form.Add(UI.Label(label, "qf-label"));
        textField = new TextField { multiline = true, value = value };
        textField.AddToClassList("qf-input");
        textField.AddToClassList("qf-input--multiline");
        form.Add(textField);
        AddFormButtons(form, saveText, save);
        return form;
    }

    private VisualElement TriggerForm(string keyword, int points, string saveText, Func<string> save)
    {
        VisualElement form = UI.Box("qf-form");
        VisualElement row = UI.Box("qf-form-row");
        VisualElement keywordBox = UI.Box("qf-field", "qf-field--grow");
        keywordBox.Add(UI.Label("Keyword", "qf-label"));
        textField = new TextField { value = keyword };
        textField.AddToClassList("qf-input");
        keywordBox.Add(textField);
        row.Add(keywordBox);

        VisualElement pointsBox = UI.Box("qf-field", "qf-field--points");
        pointsBox.Add(UI.Label("Points", "qf-label"));
        pointsField = new IntegerField { value = points };
        pointsField.AddToClassList("qf-input");
        pointsBox.Add(pointsField);
        row.Add(pointsBox);

        form.Add(row);
        AddFormButtons(form, saveText, save);
        return form;
    }

    private void AddFormButtons(VisualElement form, string saveText, Func<string> save)
    {
        formError = UI.Label("", "qf-error");
        form.Add(formError);
        VisualElement actions = UI.Box("qf-form-actions");
        actions.Add(UI.Button("Cancel", () => ShowForm(null), "qf-btn"));
        actions.Add(UI.Button(saveText, () =>
        {
            string error = save();
            if (error != null)
                formError.text = error;
            else
                Reload();
        }, "qf-btn", "qf-btn--primary"));
        form.Add(actions);
    }

    // "Delete" link, then a confirmation in place.
    private VisualElement DeleteFooter(string linkText, string question, Func<string> delete)
    {
        VisualElement footer = UI.Box("qf-foot");
        if (openForm != "delete")
        {
            footer.Add(UI.Button(linkText, () => ShowForm("delete"), "qf-delete-link"));
            return footer;
        }

        VisualElement box = UI.Box("qf-confirm");
        Label message = UI.Label(question, "qf-confirm-text");
        box.Add(message);
        box.Add(UI.Button("Cancel", () => ShowForm(null), "qf-btn"));
        box.Add(UI.Button("Delete", () =>
        {
            string error = delete();
            if (error != null)
                message.text = error;
            else
            {
                path.RemoveAt(path.Count - 1); // the deleted element's screen closes
                Reload();
            }
        }, "qf-btn", "qf-btn--danger"));
        footer.Add(box);
        return footer;
    }
}

using System;
using UnityEngine.UIElements;

// Window to add, rename and delete the groups of a level, shown over the page ("egr-panel" element).
// Used by two pages: Levels > level (to prepare the groups before exporting the exam)
// and Evaluations > level. The rules (valid name, delete without losing results) are in StudentGroupService.
public class GroupsWindow
{
    private readonly VisualElement panel;
    private readonly Action<string> onChanged;   // after a change that worked, with its message
    private readonly StudentGroupService service = new StudentGroupService();

    private S_Niveau level;
    private string status;
    private bool statusIsError;

    public GroupsWindow(VisualElement panel, Action<string> onChanged)
    {
        this.panel = panel;
        this.onChanged = onChanged;
    }

    public bool IsOpen => panel.style.display == DisplayStyle.Flex;

    public void Open(S_Niveau level)
    {
        this.level = level;
        status = null;
        Draw();
    }

    public void Close()
    {
        panel.Clear();
        UI.Show(panel, false);
    }

    private void Draw()
    {
        panel.Clear();
        UI.Show(panel, true);
        panel.BringToFront();

        VisualElement card = UI.Box("egr-panel-card");
        VisualElement head = UI.Box("egr-panel-head");
        head.Add(UI.Label("Groups of " + level.Nom, "egr-panel-title"));
        head.Add(UI.Button("Done", Close, "egr-btn", "egr-btn--primary"));
        card.Add(head);

        ScrollView list = new ScrollView();
        list.AddToClassList("egr-panel-list");
        list.Add(UI.Label("Students choose their group when they import the exam: export the exam again after adding or renaming a group. "
            + "Deleting a group never deletes results: its students move to “No group”.", "egr-panel-hint"));

        foreach (StudentGroup group in service.GetGroups(level.IdNiveau))
        {
            VisualElement row = UI.Box("egr-group-row");
            TextField name = new TextField { value = group.Name, maxLength = StudentGroupService.MaxNameLength };
            name.AddToClassList("egr-input");
            row.Add(name);
            row.Add(UI.Label(UI.Count(group.MemberCount, "student"), "egr-group-count"));
            row.Add(UI.Button("Rename", () => AfterChange(service.RenameGroup(group, name.value), "Group renamed."), "egr-btn"));
            row.Add(UI.Button("Delete", () =>
            {
                service.DeleteGroup(group.Id);
                AfterChange(null, "Group deleted. Its students now have no group; no result was deleted.");
            }, "egr-btn", "egr-btn--danger"));
            list.Add(row);
        }

        VisualElement add = UI.Box("egr-group-row");
        TextField newName = new TextField { maxLength = StudentGroupService.MaxNameLength };
        newName.AddToClassList("egr-input");
        add.Add(newName);
        add.Add(UI.Button("Add group", () => AfterChange(service.CreateGroup(level.IdNiveau, newName.value, out _), "Group added."),
            "egr-btn", "egr-btn--primary"));
        list.Add(add);

        if (status != null)
        {
            Label message = UI.Label(status, "egr-error");
            message.EnableInClassList("egr-error--ok", !statusIsError);
            list.Add(message);
        }

        card.Add(list);
        panel.Add(card);
    }

    // error: null when the change worked
    private void AfterChange(string error, string successMessage)
    {
        status = error ?? successMessage;
        statusIsError = error != null;
        if (error == null)
            onChanged?.Invoke(successMessage);
        Draw();
    }
}

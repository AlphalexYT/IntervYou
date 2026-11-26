using UnityEngine;
using UnityEngine.UIElements;

// "Glossary" page: list of the teacher's words with their definition, add and delete.
public class GlossaryController : MonoBehaviour
{
    private VisualElement list;
    private TextField wordField, definitionField;
    private Label statusLabel;
    private readonly GlossaryService service = new GlossaryService();

    public void Initialize(VisualElement root)
    {
        list = root.Q("glossary-list-container");
        wordField = root.Q<TextField>("glos-input-word");
        definitionField = root.Q<TextField>("glos-input-def");
        root.Q<Button>("glos-add-button").clicked += AddWord;

        // Result of the last add / delete, shown at the top of the form.
        statusLabel = UI.Label("", "glos-status");
        UI.Show(statusLabel, false);
        root.Q("glossary-form-container").Q(className: "glossary-panel-intro").Add(statusLabel);
    }

    public void RefreshGlossaryList()
    {
        list.Clear();
        var words = service.GetWords();
        if (words.Count == 0)
            list.Add(UI.EmptyState("Your glossary is empty", "Add a word and its definition to start your glossary."));

        foreach (GlossaryWord word in words)
        {
            VisualElement row = UI.Box("glossary-term-row");
            VisualElement content = UI.Box("glossary-term-content");
            content.Add(UI.Label(word.Word, "glossary-term-word"));
            content.Add(UI.Label(word.Definition, "glossary-term-definition"));
            row.Add(content);
            Button delete = UI.Button("✕", () => DeleteWord(word), "glossary-delete-btn");
            delete.tooltip = "Delete this word";
            row.Add(delete);
            list.Add(row);
        }
    }

    private void AddWord()
    {
        string word = wordField.value.Trim();
        string definition = definitionField.value.Trim();
        if (word == "" || definition == "")
        {
            ShowStatus("Enter a word and its definition.", true);
            return;
        }

        service.AddWord(word, definition);
        wordField.value = definitionField.value = "";
        RefreshGlossaryList();
        ShowStatus("“" + word + "” was added to your glossary.", false);
    }

    private void DeleteWord(GlossaryWord word)
    {
        service.DeleteWord(word.Id);
        RefreshGlossaryList();
        ShowStatus("“" + word.Word + "” was removed from your glossary.", false);
    }

    private void ShowStatus(string message, bool isError)
    {
        statusLabel.text = message;
        UI.Show(statusLabel, true);
        statusLabel.EnableInClassList("glos-status--error", isError);
        statusLabel.EnableInClassList("glos-status--ok", !isError);
    }
}

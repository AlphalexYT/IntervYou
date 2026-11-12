using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class GlossaryController : MonoBehaviour
{
    private VisualElement glossaryListContainer;
    private TextField inputWord;
    private TextField inputDef;
    private Button addTermBtn;
    private VisualElement rootVisualElement;
    private GlossaryService glossaryService;
    private bool isAddingTerm;
    private Label statusLabel;   // result of the last add / delete, shown at the top of the form
    private Label formDescription;

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root) return;
        rootVisualElement = root; glossaryService = new GlossaryService();
        glossaryListContainer = root.Q<VisualElement>("glossary-list-container");
        inputWord = root.Q<TextField>("glos-input-word"); inputDef = root.Q<TextField>("glos-input-def"); addTermBtn = root.Q<Button>("glos-add-button");
        if (addTermBtn != null) { addTermBtn.clicked -= HandleAddTerm; addTermBtn.clicked += HandleAddTerm; }
        // The status replaces the form's description line (top of the card), so it never pushes the button out.
        VisualElement formIntro = root.Q<VisualElement>("glossary-form-container")?.Q<VisualElement>(className: "glossary-panel-intro");
        formDescription = formIntro?.Q<Label>(className: "glossary-panel-description");
        if (formIntro != null && statusLabel == null)
        {
            statusLabel = new Label { name = "glos-status" };
            statusLabel.AddToClassList("glos-status");
            statusLabel.style.display = DisplayStyle.None;
            formIntro.Add(statusLabel);
        }
        RefreshGlossaryList();
    }

    public void RefreshGlossaryList()
    {
        if (glossaryListContainer == null || glossaryService == null) return;
        glossaryListContainer.Clear();
        try
        {
            List<S_Glossaire> glossaries = glossaryService.GetGlossaires();
            List<S_MotGlossaire> terms = glossaries.Count == 0 ? new List<S_MotGlossaire>() : glossaryService.GetMotsDuGlossaire(glossaries[0].idGlossaire);
            if (terms.Count == 0)
            {
                glossaryListContainer.Add(UIEmptyStateFactory.Create("Your glossary is ready", "Add a word and definition to start building your glossary.", "Go to word field", () => inputWord?.Focus()));
                return;
            }
            foreach (S_MotGlossaire term in terms)
            {
                VisualElement row = new VisualElement(); row.AddToClassList("glossary-term-row");
                VisualElement content = new VisualElement(); content.AddToClassList("glossary-term-content");
                Label word = new Label(term.mot); word.AddToClassList("glossary-term-word"); content.Add(word);
                Label definition = new Label(term.definition); definition.AddToClassList("glossary-term-definition"); content.Add(definition); row.Add(content);
                Button delete = new Button { tooltip = "Delete term" };
                delete.AddToClassList("glossary-delete-btn");
                VisualElement trashIcon = new VisualElement();
                trashIcon.AddToClassList("glossary-trash-icon");
                VisualElement trashLid = new VisualElement();
                trashLid.AddToClassList("glossary-trash-lid");
                VisualElement trashBody = new VisualElement();
                trashBody.AddToClassList("glossary-trash-body");
                VisualElement trashBarOne = new VisualElement();
                trashBarOne.AddToClassList("glossary-trash-bar");
                VisualElement trashBarTwo = new VisualElement();
                trashBarTwo.AddToClassList("glossary-trash-bar");
                trashBody.Add(trashBarOne);
                trashBody.Add(trashBarTwo);
                trashIcon.Add(trashLid);
                trashIcon.Add(trashBody);
                delete.Add(trashIcon);
                delete.clicked += () => DeleteTerm(term, delete);
                row.Add(delete);
                glossaryListContainer.Add(row);
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("[GLOSSARY] Could not load teacher terms: " + ex.Message);
            glossaryListContainer.Add(UIEmptyStateFactory.Create("The glossary could not be loaded",
                "Nothing was changed. Try again; if it happens again, restart Interv_You.", "Try again", RefreshGlossaryList));
        }
    }

    private void HandleAddTerm()
    {
        if (isAddingTerm || inputWord == null || inputDef == null || glossaryService == null) return;
        string word=inputWord.value?.Trim(), definition=inputDef.value?.Trim();
        if (string.IsNullOrWhiteSpace(word)) { SetStatus("Enter a word or phrase.", true); inputWord.Focus(); return; }
        if (string.IsNullOrWhiteSpace(definition)) { SetStatus("Enter a definition for “" + word + "”.", true); inputDef.Focus(); return; }
        isAddingTerm=true;addTermBtn?.SetEnabled(false);
        try
        {
            if (glossaryService.AddMotGlossaireForCurrentTeacher(word, definition))
            {
                inputWord.value = string.Empty; inputDef.value = string.Empty;
                RefreshGlossaryList();
                SetStatus("“" + word + "” was added to your glossary.", false);
            }
            else
                SetStatus("The word could not be added. Sign in again, then try again.", true);
        }
        catch(Exception ex){Debug.LogError("[GLOSSARY] Could not add term: "+ex.Message); SetStatus("The word could not be saved. Nothing was changed. Try again.", true);}
        finally{isAddingTerm=false;addTermBtn?.SetEnabled(true);}
    }
    private void DeleteTerm(S_MotGlossaire term, Button button)
    {
        if(button==null||glossaryService==null)return;button.SetEnabled(false);
        try
        {
            if (glossaryService.DeleteMotGlossaire(term.idMotGlossaire)) { RefreshGlossaryList(); SetStatus("“" + term.mot + "” was removed from your glossary.", false); }
            else { button.SetEnabled(true); SetStatus("“" + term.mot + "” could not be deleted. Try again.", true); }
        }
        catch(Exception ex){Debug.LogError("[GLOSSARY] Could not delete term: "+ex.Message);button.SetEnabled(true); SetStatus("“" + term.mot + "” could not be deleted. Nothing was changed. Try again.", true);}
    }

    private void SetStatus(string message, bool isError)
    {
        if (statusLabel == null) return;
        statusLabel.text = message ?? string.Empty;
        statusLabel.style.display = string.IsNullOrEmpty(statusLabel.text) ? DisplayStyle.None : DisplayStyle.Flex;
        statusLabel.EnableInClassList("glos-status--error", isError);
        statusLabel.EnableInClassList("glos-status--ok", !isError);
        if (formDescription != null)
            // StyleKeyword.Null gives the stylesheet back control (the line is hidden on short screens).
            formDescription.style.display = string.IsNullOrEmpty(statusLabel.text) ? new StyleEnum<DisplayStyle>(StyleKeyword.Null) : DisplayStyle.None;
    }
}
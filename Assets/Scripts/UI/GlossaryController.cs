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

    public void Initialize(VisualElement root)
    {
        if (root == null || rootVisualElement == root) return;
        rootVisualElement = root; glossaryService = new GlossaryService();
        glossaryListContainer = root.Q<VisualElement>("glossary-list-container");
        inputWord = root.Q<TextField>("glos-input-word"); inputDef = root.Q<TextField>("glos-input-def"); addTermBtn = root.Q<Button>("glos-add-button");
        if (addTermBtn != null) { addTermBtn.clicked -= HandleAddTerm; addTermBtn.clicked += HandleAddTerm; }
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
        catch (Exception ex) { Debug.LogError("[GLOSSARY] Could not load teacher terms: " + ex.Message); glossaryListContainer.Add(new Label("The glossary could not be loaded.")); }
    }

    private void HandleAddTerm()
    {
        if (isAddingTerm || inputWord == null || inputDef == null || glossaryService == null) return;
        string word=inputWord.value?.Trim(), definition=inputDef.value?.Trim(); if(string.IsNullOrWhiteSpace(word)||string.IsNullOrWhiteSpace(definition))return;
        isAddingTerm=true;addTermBtn?.SetEnabled(false);
        try { if(glossaryService.AddMotGlossaireForCurrentTeacher(word,definition)){inputWord.value=string.Empty;inputDef.value=string.Empty;RefreshGlossaryList();} }
        catch(Exception ex){Debug.LogError("[GLOSSARY] Could not add term: "+ex.Message);}
        finally{isAddingTerm=false;addTermBtn?.SetEnabled(true);}
    }
    private void DeleteTerm(S_MotGlossaire term, Button button)
    {
        if(button==null||glossaryService==null)return;button.SetEnabled(false);
        try{if(glossaryService.DeleteMotGlossaire(term.idMotGlossaire))RefreshGlossaryList();else button.SetEnabled(true);}
        catch(Exception ex){Debug.LogError("[GLOSSARY] Could not delete term: "+ex.Message);button.SetEnabled(true);}
    }
}
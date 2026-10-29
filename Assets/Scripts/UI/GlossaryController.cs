using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public class GlossaryController : MonoBehaviour
{
    private VisualElement glossaryListContainer;
    private TextField inputWord;
    private TextField inputDef;
    private Button addTermBtn;

    private GlossaryService glossaryService;
    private int currentGlossaireId = 1; // Par défaut, cible le dictionnaire d'identifiant 1

    public void Initialize(VisualElement root)
    {
        glossaryService = new GlossaryService();

        // Liaison des éléments graphiques
        glossaryListContainer = root.Q<VisualElement>("glossary-list-container");
        inputWord = root.Q<TextField>("glos-input-word");
        inputDef = root.Q<TextField>("glos-input-def");
        addTermBtn = root.Q<Button>("glos-add-button");

        if (addTermBtn != null) addTermBtn.clicked += HandleAddTerm;

        // Assurer l'existence d'au moins une catégorie de glossaire avant de lister
        EnsureDefaultGlossaryExists();
        RefreshGlossaryList();
    }

    public void RefreshGlossaryList()
    {
        if (glossaryListContainer == null) return;
        glossaryListContainer.Clear();

        // Lecture en base de données
        List<S_MotGlossaire> mots = glossaryService.GetMotsDuGlossaire(currentGlossaireId);

        if (mots.Count == 0)
        {
            Label emptyLabel = new Label("Aucun terme dans le glossaire. Ajoutez-en un à droite !");
            emptyLabel.style.color = new StyleColor(new Color(0.6f, 0.65f, 0.7f));
            emptyLabel.style.unityFontStyleAndWeight = FontStyle.Italic;
            emptyLabel.style.paddingTop = 10;
            glossaryListContainer.Add(emptyLabel);
            return;
        }

        // Fabrication graphique de chaque ligne de mot
        foreach (var item in mots)
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.paddingTop = 10;
            row.style.paddingBottom = 10;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = new StyleColor(new Color(0.9f, 0.92f, 0.95f));
           // row.style.justifyContent = JustifyContent.SpaceBetween;
           // row.style.alignItems = AlignItems.Center;

            VisualElement leftTextGroup = new VisualElement();
            leftTextGroup.style.flexDirection = FlexDirection.Column;
            leftTextGroup.style.flexGrow = 1;
            leftTextGroup.style.marginRight = 16;

            Label wordLabel = new Label(item.mot);
            wordLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            wordLabel.style.fontSize = 14;
            wordLabel.style.color = new StyleColor(new Color(0.12f, 0.22f, 0.39f));
            leftTextGroup.Add(wordLabel);

            Label defLabel = new Label(item.definition);
            defLabel.style.color = new StyleColor(new Color(0.4f, 0.45f, 0.5f));
            defLabel.style.fontSize = 12;
            defLabel.style.whiteSpace = WhiteSpace.Normal;
            leftTextGroup.Add(defLabel);

            row.Add(leftTextGroup);

            // Petit bouton de suppression rouge individuel
            Button btnDelete = new Button(() => {
                if (glossaryService.DeleteMotGlossaire(item.idMotGlossaire)) RefreshGlossaryList();
            })
            { text = "✕" };
            btnDelete.style.backgroundColor = new StyleColor(new Color(0.93f, 0.27f, 0.27f));
            btnDelete.style.color = Color.white;
           // btnDelete.style.borderRadius = 4;
           // btnDelete.style.borderWidth = 0;
            btnDelete.style.paddingLeft = 8;
            btnDelete.style.paddingRight = 8;
           // btnDelete.style.cursor = MouseCursor.Link;

            row.Add(btnDelete);
            glossaryListContainer.Add(row);
        }
    }
        
    private void HandleAddTerm()
    {
        string word = inputWord.value?.Trim();
        string def = inputDef.value?.Trim();

        if (string.IsNullOrEmpty(word) || string.IsNullOrEmpty(def)) return;

        if (glossaryService.AddMotGlossaire(word, def, currentGlossaireId))
        {
            inputWord.value = string.Empty;
            inputDef.value = string.Empty;
            RefreshGlossaryList(); // Actualise instantanément la liste à l'écran !
        }
    }

    // Sécurité au cas où aucune graine (Seed) n'a peuplé le glossaire racine
    private void EnsureDefaultGlossaryExists()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            connection.Open();
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = "INSERT OR IGNORE INTO Glossaire (idGlossaire, nom, description) VALUES (1, 'Glossaire Principal', 'Vocabulaire général');";
                cmd.ExecuteNonQuery();
            }
        }
    }
}

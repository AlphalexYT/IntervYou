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
        // Fabrication graphique de chaque ligne de mot de manière robuste et stable
        foreach (var item in mots)
        {
            VisualElement row = new VisualElement();

            // 🌟 FIX IMAGES 1 & 2 : Utilisation du vrai nom de l'énumération 'Justify' et 'Align'
            row.style.flexDirection = new StyleEnum<FlexDirection>(FlexDirection.Row);
            row.style.justifyContent = new StyleEnum<Justify>(Justify.SpaceBetween);
            row.style.alignItems = new StyleEnum<Align>(Align.Center);

            // Espacements et bordures de la ligne
            row.style.paddingTop = new StyleLength(10f);
            row.style.paddingBottom = new StyleLength(10f);
            row.style.borderBottomWidth = new StyleFloat(1f);
            row.style.borderBottomColor = new StyleColor(new Color(0.9f, 0.92f, 0.95f));

            // Section de regroupement des textes à gauche
            VisualElement leftTextGroup = new VisualElement();
            leftTextGroup.style.flexDirection = new StyleEnum<FlexDirection>(FlexDirection.Column);
            leftTextGroup.style.flexGrow = new StyleFloat(1f);
            leftTextGroup.style.marginRight = new StyleLength(16f);

            Label wordLabel = new Label(item.mot);
            wordLabel.style.unityFontStyleAndWeight = new StyleEnum<FontStyle>(FontStyle.Bold);
            // 🌟 FIX IMAGE 3 : Utilisation de StyleLength pour le fontSize
            wordLabel.style.fontSize = new StyleLength(14f);
            wordLabel.style.color = new StyleColor(new Color(0.12f, 0.22f, 0.39f));
            leftTextGroup.Add(wordLabel);

            Label defLabel = new Label(item.definition);
            defLabel.style.color = new StyleColor(new Color(0.4f, 0.45f, 0.5f));
            // 🌟 FIX IMAGE 4 : Utilisation de StyleLength pour le fontSize
            defLabel.style.fontSize = new StyleLength(12f);
            defLabel.style.whiteSpace = new StyleEnum<WhiteSpace>(WhiteSpace.Normal);
            leftTextGroup.Add(defLabel);

            row.Add(leftTextGroup);

            // 🔴 LE BOUTON DE SUPPRESSION (✕) SÉCURISÉ
            Button btnDelete = new Button(() => {
                if (glossaryService.DeleteMotGlossaire(item.idMotGlossaire)) RefreshGlossaryList();
            })
            { text = "✕" };

            // Habillage de couleur rouge
            btnDelete.style.backgroundColor = new StyleColor(new Color(0.93f, 0.27f, 0.27f));
            btnDelete.style.color = new StyleColor(Color.white);

            // Marges intérieures du bouton
            btnDelete.style.paddingLeft = new StyleLength(12f);
            btnDelete.style.paddingRight = new StyleLength(12f);
            btnDelete.style.paddingTop = new StyleLength(4f);
            btnDelete.style.paddingBottom = new StyleLength(4f);

            // Retrait des bordures grises par défaut d'Unity
            btnDelete.style.borderTopWidth = new StyleFloat(0f);
            btnDelete.style.borderBottomWidth = new StyleFloat(0f);
            btnDelete.style.borderLeftWidth = new StyleFloat(0f);
            btnDelete.style.borderRightWidth = new StyleFloat(0f);

            // Arrondis des angles du bouton rouge
            btnDelete.style.borderTopLeftRadius = new StyleLength(6f);
            btnDelete.style.borderTopRightRadius = new StyleLength(6f);
            btnDelete.style.borderBottomLeftRadius = new StyleLength(6f);
            btnDelete.style.borderBottomRightRadius = new StyleLength(6f);

            // 🌟 FIX IMAGE 5 : Suppression de la ligne défectueuse pour la mettre directement dans l'UXML
            // Pour donner le style cliquable, on ajoute simplement une classe
            btnDelete.AddToClassList("glossary-delete-btn");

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

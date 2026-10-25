using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Microsoft.Data.Sqlite;
using SFB;

// À attacher sur le MÊME objet que le UIDocument du tableau de bord.
// NavigationEtudiant appelle Rafraichir() quand on arrive sur cet écran.
public class TableauBordController : MonoBehaviour
{
    private const string PrefixeFichier = "devoir_";

    // Devoir choisi avec le bouton "Commencer" (lu par la salle d'attente)
    public static DevoirImporte DevoirSelectionne;

    // Signal envoyé à NavigationEtudiant pour changer d'écran
    public static event System.Action<DevoirImporte> OnCommencerDevoir;

    private UIDocument document;
    private bool boutonBranche = false;

    private void Awake()
    {
        document = GetComponent<UIDocument>();
    }

    private void Start()
    {
        BrancherBoutonImporter();
    }

    private void BrancherBoutonImporter()
    {
        if (boutonBranche || document == null || document.rootVisualElement == null) return;

        Button boutonImporter = document.rootVisualElement.Q<Button>("BoutonImporter");
        if (boutonImporter != null)
        {
            boutonImporter.clicked += ImporterFichier;
            boutonBranche = true;
        }
        else
        {
            Debug.LogWarning("[IMPORT] BoutonImporter introuvable dans le UXML.");
        }
    }

    public void Rafraichir()
    {
        BrancherBoutonImporter();

        var racine = document.rootVisualElement;

        // 1. Le vrai prénom de l'étudiant connecté
        Label titre = racine.Q<Label>("TitreBonjour");
        if (titre != null)
            titre.text = "Bonjour, " + SessionEtudiant.Prenom;

        // 2. Nombre de tentatives de cet étudiant
        int nbTentatives = CompterTentatives(SessionEtudiant.Id);

        Label statEntrevues = racine.Q<Label>("StatEntrevues");
        if (statEntrevues != null)
            statEntrevues.text = nbTentatives.ToString();

        // Pas encore de calcul de score -> on laisse un tiret
        Label statScore = racine.Q<Label>("StatScore");
        if (statScore != null)
            statScore.text = "—";

        // 3. Liste des travaux importés : une ligne par fichier zip
        VisualElement liste = racine.Q<VisualElement>("ListePratiques");
        if (liste == null) return;

        liste.Clear();

        List<DevoirImporte> devoirs = ChargerDevoirs();

        foreach (DevoirImporte devoir in devoirs)
        {
            string niveau = string.Join(", ", devoir.Catalogues
                .Select(c => c.NomNiveau)
                .Where(n => !string.IsNullOrEmpty(n))
                .Distinct());

            liste.Add(CreerLigne(devoir, niveau, "À faire"));
        }

        if (devoirs.Count == 0)
        {
            Label vide = new Label("Aucun travail pour l'instant. Clique sur « Importer » pour ajouter le fichier de ton enseignant.");
            vide.AddToClassList("cellule");
            liste.Add(vide);
        }
    }

    // --- Bouton "Commencer" d'une ligne ---
    private void Commencer(DevoirImporte devoir)
    {
        DevoirSelectionne = devoir;
        Debug.Log("[TB] Commencer : " + devoir.NomDevoir);

        if (OnCommencerDevoir != null)
            OnCommencerDevoir(devoir);
        else
            Debug.LogWarning("[TB] Personne n'écoute OnCommencerDevoir (NavigationEtudiant pas branché).");
    }

    // --- Import du fichier de l'enseignant (.zip ou .json) ---
    private void ImporterFichier()
    {
        var filtres = new[] { new ExtensionFilter("Fichier de l'enseignant", "zip", "json") };
        string[] chemins = StandaloneFileBrowser.OpenFilePanel("Importer le fichier de l'enseignant", "", filtres, false);

        if (chemins == null || chemins.Length == 0 || string.IsNullOrEmpty(chemins[0]))
            return; // annulé

        string chemin = chemins[0];

        try
        {
            // 1. Le nom du travail = nom du fichier zip (sans .zip)
            DevoirImporte devoir = new DevoirImporte();
            devoir.NomDevoir = Path.GetFileNameWithoutExtension(chemin);

            // 2. Récupérer le texte de chaque JSON
            List<string> contenus = new List<string>();
            if (Path.GetExtension(chemin).ToLower() == ".zip")
                contenus = LireJsonDansZip(chemin);
            else
                contenus.Add(File.ReadAllText(chemin));

            // 3. Garder seulement les JSON valides
            int nbQuestionnaires = 0;
            foreach (string contenu in contenus)
            {
                CatalogueJson catalogue = null;
                try { catalogue = JsonUtility.FromJson<CatalogueJson>(contenu); }
                catch { }

                if (catalogue == null || catalogue.Questionnaires == null || catalogue.Questionnaires.Count == 0)
                    continue;

                devoir.Catalogues.Add(catalogue);
                nbQuestionnaires += catalogue.Questionnaires.Count;
            }

            if (devoir.Catalogues.Count == 0)
            {
                AfficherMessage("Aucun fichier JSON valide trouvé.", true);
                return;
            }

            // 4. Sauvegarder le travail
            string destination = Path.Combine(Application.persistentDataPath,
                PrefixeFichier + NomFichierValide(devoir.NomDevoir) + ".json");
            File.WriteAllText(destination, JsonUtility.ToJson(devoir, true));
            Debug.Log("[IMPORT] Travail sauvegardé : " + destination);

            AfficherMessage("Travail « " + devoir.NomDevoir + " » importé : "
                + nbQuestionnaires + " questionnaire(s).", false);

            Rafraichir();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[IMPORT] Erreur : " + e.Message);
            AfficherMessage("Erreur de lecture du fichier.", true);
        }
    }

    // Ouvre le zip et retourne le texte de tous les .json qu'il contient (même dans des dossiers)
    private List<string> LireJsonDansZip(string cheminZip)
    {
        var contenus = new List<string>();

        using (FileStream flux = File.OpenRead(cheminZip))
        using (ZipArchive zip = new ZipArchive(flux, ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry entree in zip.Entries)
            {
                if (string.IsNullOrEmpty(entree.Name)) continue;          // c'est un dossier
                if (entree.FullName.StartsWith("__MACOSX")) continue;     // fichiers cachés Mac
                if (!entree.Name.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase)) continue;

                using (var lecteur = new StreamReader(entree.Open()))
                    contenus.Add(lecteur.ReadToEnd());

                Debug.Log("[IMPORT] JSON trouvé dans le zip : " + entree.FullName);
            }
        }
        return contenus;
    }

    // Lit tous les travaux importés (utilisable ailleurs, ex. salle d'attente)
    public static List<DevoirImporte> ChargerDevoirs()
    {
        var resultats = new List<DevoirImporte>();

        if (!Directory.Exists(Application.persistentDataPath))
            return resultats;

        foreach (string fichier in Directory.GetFiles(Application.persistentDataPath, PrefixeFichier + "*.json"))
        {
            try
            {
                DevoirImporte d = JsonUtility.FromJson<DevoirImporte>(File.ReadAllText(fichier));
                if (d != null && d.Catalogues != null && d.Catalogues.Count > 0)
                    resultats.Add(d);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[IMPORT] " + fichier + " illisible : " + e.Message);
            }
        }
        return resultats;
    }

    // Enlève les caractères interdits dans un nom de fichier Windows
    private static string NomFichierValide(string nom)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            nom = nom.Replace(c, '_');
        return nom;
    }

    private void AfficherMessage(string texte, bool erreur)
    {
        Label message = document.rootVisualElement.Q<Label>("MessageImport");
        if (message == null) return;

        message.text = texte;
        message.style.color = erreur ? new Color(0.85f, 0.25f, 0.25f) : new Color(0.15f, 0.6f, 0.3f);
    }

    private VisualElement CreerLigne(DevoirImporte devoir, string niveau, string statut)
    {
        var ligne = new VisualElement();
        ligne.style.flexDirection = FlexDirection.Row;
        ligne.style.alignItems = Align.Center;
        ligne.style.paddingTop = 8;
        ligne.style.paddingBottom = 8;
        ligne.style.borderBottomWidth = 1;
        ligne.style.borderBottomColor = new Color(0.9f, 0.91f, 0.93f);

        ligne.Add(Cellule(devoir.NomDevoir, 45));
        ligne.Add(Cellule(niveau, 20));
        ligne.Add(Cellule(statut, 20));

        // 4e colonne : bouton Commencer
        var zoneBouton = new VisualElement();
        zoneBouton.style.width = Length.Percent(15);
        zoneBouton.style.alignItems = Align.FlexStart;

        var bouton = new Button(() => Commencer(devoir)) { text = "Commencer" };
        StyliserBouton(bouton);

        zoneBouton.Add(bouton);
        ligne.Add(zoneBouton);

        return ligne;
    }

    private void StyliserBouton(Button bouton)
    {
        Color bleu = new Color(53f / 255f, 92f / 255f, 140f / 255f);

        bouton.style.backgroundColor = bleu;
        bouton.style.color = Color.white;
        bouton.style.unityFontStyleAndWeight = FontStyle.Bold;
        bouton.style.height = 30;
        bouton.style.paddingLeft = 14;
        bouton.style.paddingRight = 14;

        bouton.style.borderTopWidth = 0;
        bouton.style.borderBottomWidth = 0;
        bouton.style.borderLeftWidth = 0;
        bouton.style.borderRightWidth = 0;

        bouton.style.borderTopLeftRadius = 6;
        bouton.style.borderTopRightRadius = 6;
        bouton.style.borderBottomLeftRadius = 6;
        bouton.style.borderBottomRightRadius = 6;
    }

    private Label Cellule(string texte, float largeurPourcent)
    {
        var cellule = new Label(texte);
        cellule.AddToClassList("cellule");
        cellule.style.width = Length.Percent(largeurPourcent);
        return cellule;
    }

    private int CompterTentatives(int idEtudiant)
    {
        try
        {
            string chemin = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
            using (var connection = new SqliteConnection("Data Source=" + chemin))
            {
                connection.OpenWithForeignKeys();
                var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM Tentative WHERE idEtudiant = @id;";
                command.Parameters.AddWithValue("@id", idEtudiant);
                return (int)(long)command.ExecuteScalar();
            }
        }
        catch
        {
            // Table Tentative pas encore prête -> on affiche 0 sans planter
            return 0;
        }
    }
}

// --- Un travail = un fichier zip importé (peut contenir plusieurs questionnaires) ---
[System.Serializable]
public class DevoirImporte
{
    public string NomDevoir;
    public List<CatalogueJson> Catalogues = new List<CatalogueJson>();
}

// --- Classes qui correspondent au JSON exporté par l'enseignant ---
[System.Serializable]
public class CatalogueJson
{
    public int IdNiveau;
    public string NomNiveau;
    public List<QuestionnaireJson> Questionnaires;
}

[System.Serializable]
public class QuestionnaireJson
{
    public int IdQuestionnaire;
    public string Titre;
    public string Description;
    public List<QuestionJson> Questions;
}

[System.Serializable]
public class QuestionJson
{
    public int IdQuestion;
    public string Texte;
    public List<DeclencheurJson> Declencheurs = new List<DeclencheurJson>();
}

[System.Serializable]
public class DeclencheurJson
{
    public string MotCle;
    public int Points;
    // 0 means no destination (including older JSON exports without this field).
    public int IdQuestionDestination;
}

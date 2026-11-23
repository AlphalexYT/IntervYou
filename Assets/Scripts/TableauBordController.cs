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
            titre.text = "Welcome back, " + SessionEtudiant.Prenom;

        // Courriel dans la carte de bienvenue
        Label courriel = racine.Q<Label>("BienvenueCourriel");
        if (courriel != null)
            courriel.text = SessionEtudiant.Courriel;

        // 2. Nombre de tentatives de cet étudiant
        int nbTentatives = CompterTentatives(SessionEtudiant.Id);

        Label statEntrevues = racine.Q<Label>("StatEntrevues");
        if (statEntrevues != null)
            statEntrevues.text = nbTentatives.ToString();

        // Pas encore de calcul de score -> on laisse un tiret
        Label statScore = racine.Q<Label>("StatScore");
        if (statScore != null)
            statScore.text = "-";

        // Niveau actuel de l'étudiant (vient du dernier devoir importé)
        Label statNiveau = racine.Q<Label>("StatNiveau");
        if (statNiveau != null)
        {
            string niveauActuel = EtudiantAuthService.NomNiveauActuel(SessionEtudiant.Id);
            statNiveau.text = string.IsNullOrEmpty(niveauActuel) ? "-" : niveauActuel;
        }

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

            liste.Add(CreerLigne(devoir, niveau, "To do"));
        }

        if (devoirs.Count == 0)
        {
            Label vide = new Label("No assignments yet. Click \"Import\" to add your teacher's file.");
            vide.AddToClassList("cellule");
            liste.Add(vide);
        }
    }

    // --- Bouton "Commencer" d'une ligne ---
    private void Commencer(DevoirImporte devoir)
    {
        // Pas encore de groupe pour ce devoir : on le demande d'abord, puis on continue
        if (ChoixGroupeEtudiant.GroupesDe(devoir).Count > 0 && ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir) == null)
        {
            ChoixGroupeEtudiant.OuvrirFenetre(document.rootVisualElement, devoir, g => { Rafraichir(); Commencer(devoir); });
            return;
        }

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
        var filtres = new[] { new ExtensionFilter("Teacher file", "zip", "json") };
        string[] chemins = StandaloneFileBrowser.OpenFilePanel("Import teacher file", "", filtres, false);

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
            int nbMots = 0;
            foreach (string contenu in contenus)
            {
                CatalogueJson catalogue = null;
                try { catalogue = JsonUtility.FromJson<CatalogueJson>(contenu); }
                catch { }

                if (catalogue == null || catalogue.Questionnaires == null || catalogue.Questionnaires.Count == 0)
                    continue;

                devoir.Catalogues.Add(catalogue);
                nbQuestionnaires += catalogue.Questionnaires.Count;
                if (catalogue.GlossaireGlobal != null)
                    nbMots += catalogue.GlossaireGlobal.Count;
            }

            if (devoir.Catalogues.Count == 0)
            {
                AfficherMessage("No valid JSON file found.", true);
                return;
            }

            // 4. Sauvegarder le travail (dans le dossier de l'étudiant connecté)
            string dossier = DossierDevoirs();
            Directory.CreateDirectory(dossier);
            string destination = Path.Combine(dossier,
                PrefixeFichier + NomFichierValide(devoir.NomDevoir) + ".json");
            File.WriteAllText(destination, JsonUtility.ToJson(devoir, true));
            Debug.Log("[IMPORT] Travail sauvegardé : " + destination);

            // 5. Le niveau de l'étudiant devient celui du devoir importé
            CatalogueJson premier = devoir.Catalogues[0];
            if (SessionEtudiant.EstConnecte)
                EtudiantAuthService.DefinirNiveauDepuisDevoir(SessionEtudiant.Id, premier.NomNiveau, premier.IdNiveau);

            AfficherMessage("Assignment \"" + devoir.NomDevoir + "\" imported: "
                + nbQuestionnaires + " questionnaire(s), " + nbMots + " glossary word(s).", false);

            Rafraichir();

            // L'étudiant choisit tout de suite son groupe (s'il y en a) : l'enseignant n'aura plus à le placer
            if (SessionEtudiant.EstConnecte && ChoixGroupeEtudiant.GroupesDe(devoir).Count > 0)
                ChoixGroupeEtudiant.OuvrirFenetre(document.rootVisualElement, devoir, g =>
                {
                    Rafraichir();
                    AfficherMessage("Assignment \"" + devoir.NomDevoir + "\" imported. Your group: " + g.Nom + ".", false);
                });
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[IMPORT] Erreur : " + e.Message);
            AfficherMessage("Error reading the file.", true);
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

    // Chaque étudiant a son propre dossier de devoirs : il ne voit que ce qu'il a importé
    // (avant, tous les comptes du même PC voyaient les mêmes devoirs)
    public static string DossierDevoirs()
    {
        return Path.Combine(Application.persistentDataPath, "Devoirs", "etudiant_" + SessionEtudiant.Id);
    }

    // Lit les travaux importés par l'étudiant connecté (utilisable ailleurs, ex. salle d'attente)
    public static List<DevoirImporte> ChargerDevoirs()
    {
        var resultats = new List<DevoirImporte>();

        string dossier = DossierDevoirs();
        if (!SessionEtudiant.EstConnecte || !Directory.Exists(dossier))
            return resultats;

        foreach (string fichier in Directory.GetFiles(dossier, PrefixeFichier + "*.json"))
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

    // Tous les mots du glossaire d'un devoir (tous niveaux confondus, sans doublons)
    public static List<MotGlossaireJson> GlossaireDe(DevoirImporte devoir)
    {
        var mots = new List<MotGlossaireJson>();
        if (devoir == null || devoir.Catalogues == null) return mots;

        foreach (CatalogueJson c in devoir.Catalogues)
        {
            if (c.GlossaireGlobal == null) continue;
            foreach (MotGlossaireJson m in c.GlossaireGlobal)
            {
                if (m == null || string.IsNullOrEmpty(m.Mot)) continue;
                if (!mots.Any(x => x.Mot == m.Mot))
                    mots.Add(m);
            }
        }
        return mots;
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
        ligne.Add(CelluleGroupe(devoir, 20));

        // 4e colonne : bouton Commencer
        var zoneBouton = new VisualElement();
        zoneBouton.style.width = Length.Percent(15);
        zoneBouton.style.alignItems = Align.FlexStart;

        var bouton = new Button(() => Commencer(devoir)) { text = "Start" };
        StyliserBouton(bouton);

        zoneBouton.Add(bouton);
        ligne.Add(zoneBouton);

        return ligne;
    }

    // Colonne "Group" : le groupe choisi (avec "Change") ou un bouton pour le choisir
    private VisualElement CelluleGroupe(DevoirImporte devoir, float largeurPourcent)
    {
        var zone = new VisualElement();
        zone.style.width = Length.Percent(largeurPourcent);
        zone.style.alignItems = Align.FlexStart;

        if (ChoixGroupeEtudiant.GroupesDe(devoir).Count == 0)
        {
            zone.Add(Cellule("No group", 100));
            return zone;
        }

        GroupeJson choisi = ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir);
        if (choisi != null)
        {
            Label nom = Cellule(choisi.Nom, 100);
            nom.style.whiteSpace = WhiteSpace.Normal;
            zone.Add(nom);
        }
        var bouton = new Button(() => ChoixGroupeEtudiant.OuvrirFenetre(document.rootVisualElement, devoir, g => Rafraichir()))
        { text = choisi != null ? "Change" : "Choose my group" };
        bouton.AddToClassList(choisi != null ? "bouton-secondaire" : "bouton");
        bouton.AddToClassList("bouton-petit");
        bouton.style.marginTop = 2;
        zone.Add(bouton);
        return zone;
    }

    private void StyliserBouton(Button bouton)
    {
        // Le style (couleur, coins arrondis...) vient du fichier USS
        bouton.AddToClassList("bouton");
        bouton.style.height = 30;
    }

    private Label Cellule(string texte, float largeurPourcent)
    {
        var cellule = new Label(texte);
        cellule.AddToClassList("cellule");
        cellule.style.width = Length.Percent(largeurPourcent);
        return cellule;
    }

    // public static : MonCompteController s'en sert aussi
    public static int CompterTentatives(int idEtudiant)
    {
        try
        {
            string chemin = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
            using (var connection = new SqliteConnection("Data Source=" + chemin))
            {
                connection.Open();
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
    public List<MotGlossaireJson> GlossaireGlobal;
    public List<GroupeJson> Groupes;   // groupes du niveau créés par l'enseignant (l'étudiant choisit le sien)
}

[System.Serializable]
public class GroupeJson
{
    public int IdGroupe;
    public string Nom;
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
    // Déclencheurs de l'enseignant : si l'étudiant dit le mot-clé, on pose une question de rebond
    public List<DeclencheurJson> Declencheurs = new List<DeclencheurJson>();
}

[System.Serializable]
public class DeclencheurJson
{
    public string MotCle;
    public int Points;
    public int IdQuestionDestination; // 0 = pas de question de rebond
}

[System.Serializable]
public class MotGlossaireJson
{
    public string Mot;
    public string Definition;
}
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using SFB;

// Tableau de bord de l'étudiant : bienvenue, statistiques, devoirs importés (bouton Start), import d'un fichier.
// Sur le même objet que le UIDocument du tableau de bord. NavigationEtudiant appelle Rafraichir().
public class TableauBordController : MonoBehaviour
{
    private const string PrefixeFichier = "devoir_";

    // Devoir choisi avec le bouton "Start" (lu par la salle d'attente, l'entrevue et l'export)
    public static DevoirImporte DevoirSelectionne;

    // Signal envoyé à NavigationEtudiant pour aller à la salle d'attente
    public static event Action<DevoirImporte> OnCommencerDevoir;

    private VisualElement racine;

    private void Start()
    {
        racine = GetComponent<UIDocument>().rootVisualElement;
        racine.Q<Button>("BoutonImporter").clicked += ImporterFichier;
    }

    public void Rafraichir()
    {
        racine = GetComponent<UIDocument>().rootVisualElement;
        racine.Q<Label>("TitreBonjour").text = "Welcome back, " + SessionEtudiant.Prenom;
        racine.Q<Label>("BienvenueCourriel").text = SessionEtudiant.Courriel;
        racine.Q<Label>("StatEntrevues").text = TentativeService.Compter(SessionEtudiant.Id).ToString();
        racine.Q<Label>("StatNiveau").text = EtudiantAuthService.NomNiveauActuel(SessionEtudiant.Id); // niveau du dernier devoir importé

        // Une ligne par devoir importé
        VisualElement liste = racine.Q("ListePratiques");
        liste.Clear();
        List<DevoirImporte> devoirs = ChargerDevoirs();
        foreach (DevoirImporte devoir in devoirs)
            liste.Add(CreerLigne(devoir));

        if (devoirs.Count == 0)
        {
            Label vide = new Label("No assignments yet. Click \"Import\" to add your teacher's file.");
            vide.AddToClassList("cellule");
            liste.Add(vide);
        }
    }

    // --- Bouton "Start" d'une ligne ---
    private void Commencer(DevoirImporte devoir)
    {
        // Pas encore de groupe pour ce devoir : on le demande d'abord, puis on continue
        if (ChoixGroupeEtudiant.GroupesDe(devoir).Count > 0 && ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir) == null)
        {
            ChoixGroupeEtudiant.OuvrirFenetre(racine, devoir, g => { Rafraichir(); Commencer(devoir); });
            return;
        }

        DevoirSelectionne = devoir;
        OnCommencerDevoir?.Invoke(devoir);
    }

    // --- Import du fichier de l'enseignant (.zip ou .json) ---
    private void ImporterFichier()
    {
        string[] chemins = StandaloneFileBrowser.OpenFilePanel("Import teacher file", "",
            new[] { new ExtensionFilter("Teacher file", "zip", "json") }, false);
        if (chemins == null || chemins.Length == 0 || string.IsNullOrEmpty(chemins[0]))
            return; // annulé
        string chemin = chemins[0];

        try
        {
            // Le nom du devoir = nom du fichier ; on garde seulement les JSON valides
            var devoir = new DevoirImporte { NomDevoir = Path.GetFileNameWithoutExtension(chemin) };
            List<string> contenus = Path.GetExtension(chemin).ToLower() == ".zip"
                ? LireJsonDansZip(chemin)
                : new List<string> { File.ReadAllText(chemin) };
            foreach (string contenu in contenus)
            {
                CatalogueJson catalogue = null;
                try { catalogue = JsonUtility.FromJson<CatalogueJson>(contenu); } catch { }
                if (catalogue?.Questionnaires != null && catalogue.Questionnaires.Count > 0)
                    devoir.Catalogues.Add(catalogue);
            }

            if (devoir.Catalogues.Count == 0)
            {
                AfficherMessage("No valid JSON file found.", true);
                return;
            }

            // Sauvegardé dans le dossier de l'étudiant connecté
            Directory.CreateDirectory(DossierDevoirs());
            string nomFichier = string.Join("_", devoir.NomDevoir.Split(Path.GetInvalidFileNameChars()));
            File.WriteAllText(Path.Combine(DossierDevoirs(), PrefixeFichier + nomFichier + ".json"), JsonUtility.ToJson(devoir, true));

            // Le niveau de l'étudiant devient celui du devoir importé
            CatalogueJson premier = devoir.Catalogues[0];
            EtudiantAuthService.DefinirNiveauDepuisDevoir(SessionEtudiant.Id, premier.NomNiveau, premier.IdNiveau);

            int nbQuestionnaires = devoir.Catalogues.Sum(c => c.Questionnaires.Count);
            int nbMots = devoir.Catalogues.Sum(c => c.GlossaireGlobal?.Count ?? 0);
            AfficherMessage("Assignment \"" + devoir.NomDevoir + "\" imported: "
                + nbQuestionnaires + " questionnaire(s), " + nbMots + " glossary word(s).", false);
            Rafraichir();

            // L'étudiant choisit tout de suite son groupe (s'il y en a) : l'enseignant n'aura plus à le placer
            if (ChoixGroupeEtudiant.GroupesDe(devoir).Count > 0)
                ChoixGroupeEtudiant.OuvrirFenetre(racine, devoir, g =>
                {
                    Rafraichir();
                    AfficherMessage("Assignment \"" + devoir.NomDevoir + "\" imported. Your group: " + g.Nom + ".", false);
                });
        }
        catch (Exception e)
        {
            Debug.LogWarning("[IMPORT] Erreur : " + e.Message);
            // AfficherMessage("Error reading the file.", true);
            // Message ajouté pour débuggage (le prochain dev n'aura pas le projet unity)
            AfficherMessage(e.Message, true);
        }
    }

    // Le texte de tous les .json du zip (même dans des dossiers, sans les fichiers cachés Mac)
    private static List<string> LireJsonDansZip(string cheminZip)
    {
        var contenus = new List<string>();
        using (ZipArchive zip = ZipFile.OpenRead(cheminZip))
            foreach (ZipArchiveEntry entree in zip.Entries)
                if (entree.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !entree.FullName.StartsWith("__MACOSX"))
                    using (var lecteur = new StreamReader(entree.Open()))
                        contenus.Add(lecteur.ReadToEnd());
        return contenus;
    }

    // Chaque étudiant a son propre dossier de devoirs : il ne voit que ce qu'il a importé
    public static string DossierDevoirs() =>
        Path.Combine(Application.persistentDataPath, "Devoirs", "etudiant_" + SessionEtudiant.Id);

    // Les devoirs importés par l'étudiant connecté
    public static List<DevoirImporte> ChargerDevoirs()
    {
        var resultats = new List<DevoirImporte>();
        if (!SessionEtudiant.EstConnecte || !Directory.Exists(DossierDevoirs()))
            return resultats;

        foreach (string fichier in Directory.GetFiles(DossierDevoirs(), PrefixeFichier + "*.json"))
        {
            try
            {
                DevoirImporte d = JsonUtility.FromJson<DevoirImporte>(File.ReadAllText(fichier));
                if (d?.Catalogues != null && d.Catalogues.Count > 0)
                    resultats.Add(d);
            }
            catch (Exception e)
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
        if (devoir?.Catalogues == null) return mots;
        foreach (CatalogueJson c in devoir.Catalogues)
            foreach (MotGlossaireJson m in c.GlossaireGlobal ?? new List<MotGlossaireJson>())
                if (m != null && !string.IsNullOrEmpty(m.Mot) && !mots.Any(x => x.Mot == m.Mot))
                    mots.Add(m);
        return mots;
    }

    private void AfficherMessage(string texte, bool erreur)
    {
        Label message = racine.Q<Label>("MessageImport");
        message.text = texte;
        message.style.color = erreur ? new Color(0.85f, 0.25f, 0.25f) : new Color(0.15f, 0.6f, 0.3f);
    }

    // Une ligne : nom du devoir | niveau(x) | groupe | Start
    private VisualElement CreerLigne(DevoirImporte devoir)
    {
        var ligne = new VisualElement();
        ligne.style.flexDirection = FlexDirection.Row;
        ligne.style.alignItems = Align.Center;
        ligne.style.paddingTop = 8;
        ligne.style.paddingBottom = 8;
        ligne.style.borderBottomWidth = 1;
        ligne.style.borderBottomColor = new Color(0.9f, 0.91f, 0.93f);

        string niveaux = string.Join(", ", devoir.Catalogues.Select(c => c.NomNiveau).Where(n => !string.IsNullOrEmpty(n)).Distinct());
        ligne.Add(Cellule(devoir.NomDevoir, 45));
        ligne.Add(Cellule(niveaux, 20));
        ligne.Add(CelluleGroupe(devoir));

        var bouton = new Button(() => Commencer(devoir)) { text = "Start" };
        bouton.AddToClassList("bouton");
        bouton.style.height = 30;
        ligne.Add(Colonne(15, bouton));
        return ligne;
    }

    // Colonne "Group" : le groupe choisi (avec "Change") ou un bouton pour le choisir
    private VisualElement CelluleGroupe(DevoirImporte devoir)
    {
        if (ChoixGroupeEtudiant.GroupesDe(devoir).Count == 0)
            return Colonne(20, Cellule("No group", 100));

        GroupeJson choisi = ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir);
        var bouton = new Button(() => ChoixGroupeEtudiant.OuvrirFenetre(racine, devoir, g => Rafraichir()))
            { text = choisi != null ? "Change" : "Choose my group" };
        bouton.AddToClassList(choisi != null ? "bouton-secondaire" : "bouton");
        bouton.AddToClassList("bouton-petit");
        bouton.style.marginTop = 2;

        if (choisi == null)
            return Colonne(20, bouton);
        Label nom = Cellule(choisi.Nom, 100);
        nom.style.whiteSpace = WhiteSpace.Normal;
        return Colonne(20, nom, bouton);
    }

    private static VisualElement Colonne(float largeurPourcent, params VisualElement[] contenu)
    {
        var zone = new VisualElement();
        zone.style.width = Length.Percent(largeurPourcent);
        zone.style.alignItems = Align.FlexStart;
        foreach (VisualElement e in contenu)
            zone.Add(e);
        return zone;
    }

    private static Label Cellule(string texte, float largeurPourcent)
    {
        var cellule = new Label(texte);
        cellule.AddToClassList("cellule");
        cellule.style.width = Length.Percent(largeurPourcent);
        return cellule;
    }
}

// --- Un devoir = un fichier importé (peut contenir plusieurs questionnaires) ---
[Serializable]
public class DevoirImporte
{
    public string NomDevoir;
    public List<CatalogueJson> Catalogues = new List<CatalogueJson>();
}

// --- Classes qui correspondent au JSON exporté par l'enseignant (exam_catalog.json) ---
[Serializable]
public class CatalogueJson
{
    public int IdNiveau;
    public string NomNiveau;
    public List<QuestionnaireJson> Questionnaires;
    public List<MotGlossaireJson> GlossaireGlobal;
    public List<GroupeJson> Groupes;   // groupes du niveau créés par l'enseignant (l'étudiant choisit le sien)
}

[Serializable]
public class GroupeJson
{
    public int IdGroupe;
    public string Nom;
}

[Serializable]
public class QuestionnaireJson
{
    public int IdQuestionnaire;
    public string Titre;
    public string Description;
    public List<QuestionJson> Questions;
}

[Serializable]
public class QuestionJson
{
    public int IdQuestion;
    public string Texte;
    // Déclencheurs de l'enseignant : si l'étudiant dit le mot-clé, on pose une question de rebond
    public List<DeclencheurJson> Declencheurs = new List<DeclencheurJson>();
}

[Serializable]
public class DeclencheurJson
{
    public string MotCle;
    public int Points;
    public int IdQuestionDestination; // 0 = pas de question de rebond
}

[Serializable]
public class MotGlossaireJson
{
    public string Mot;
    public string Definition;
}

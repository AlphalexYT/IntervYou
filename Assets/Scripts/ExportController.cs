using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using SFB;

// Page "Export" : s'ouvre après "Stop & export" dans l'entrevue.
// Le bouton "Export (.zip)" crée UN seul zip pour l'enseignant :
//   - student_recording.mp4 : la vidéo (écran du jeu + webcam + son)
//   - student_info.json     : infos lues par l'import de l'enseignant (ImportSubmissionsController)
//   - questions.json        : questions posées + réponses reconnues + mots-clés détectés
//   - glossary.json         : glossaire du devoir
//   - summary.txt           : résumé lisible
// À attacher à l'objet EcranExport (avec son UIDocument).
public class ExportController : MonoBehaviour
{
    // Branché par NavigationEtudiant
    public System.Action RetourTableauBord;
    public System.Action ExportReussi;     // le zip est créé : le devoir est terminé

    // ---------------- Contenu des fichiers JSON ----------------

    // Mêmes noms de champs que S_StudentMetadata (EvaluationService) : ne pas les renommer
    [Serializable]
    private class InfoEtudiantJson
    {
        public string Nom;
        public string Prenom;
        public string Courriel;
        public int IdNiveau;
        public string NomNiveau;
        public string NameNiveau;
        public string LevelName;
        public int IdQuestionnaire;
        public string NameQuestionnaire;
        public string DateSession;
        public List<S_TriggerLog> TriggersDetectes = new List<S_TriggerLog>();

        // Ajouts (format 1) : l'import de l'enseignant ignore les champs qu'il ne connaît pas
        public int DureeSecondes;
        public int FormatVersion = 2;

        // Groupe choisi par l'étudiant (l'import de l'enseignant le place directement dans ce groupe)
        public int IdGroupe;
        public string NomGroupe;
        public List<TentativeJson> Tentatives = new List<TentativeJson>();

        // Format 2 : questions posées (moment dans la vidéo, réponse reconnue, répétitions) pour la page de correction
        public List<EntrevueQuestions.QuestionPosee> QuestionsPosees = new List<EntrevueQuestions.QuestionPosee>();
    }

    // Une tentative de pratique pour le même devoir (sans la vidéo)
    [Serializable]
    private class TentativeJson
    {
        public string DateTentative;
        public int DureeSecondes;
        public int NbMotsCles;
        public int PointsMotsCles;
        public bool EstRemise;
    }

    [Serializable]
    private class QuestionsJson
    {
        public string NomDevoir;
        public string Questionnaire;
        public string DateSession;
        public int DureeSecondes;
        public List<EntrevueQuestions.QuestionPosee> QuestionsPosees = new List<EntrevueQuestions.QuestionPosee>();
        public List<S_TriggerLog> MotsClesDetectes = new List<S_TriggerLog>();
    }

    [Serializable]
    private class GlossaireExportJson
    {
        public string NomDevoir;
        public List<MotGlossaireJson> Mots = new List<MotGlossaireJson>();
    }

    // ---------------- État ----------------

    private UIDocument document;
    private bool boutonsBranches;
    private Button boutonExporter;
    private Button boutonRetour;
    private Button boutonDossier;
    private Button boutonSupprimerVideo;      // créé par le code : visible seulement après un export réussi
    private bool confirmationSuppression;     // 1er clic = demande de confirmation, 2e clic = suppression
    private float finConfirmation;
    private Label labelMessage;

    private EntrevueController entrevue;
    private string cheminVideo = "";
    private int dureeSecondes;
    private string dateSession = "";
    private DevoirImporte devoir;
    private CatalogueJson catalogue;
    private QuestionnaireJson questionnaire;
    private readonly List<EntrevueQuestions.QuestionPosee> questionsPosees = new List<EntrevueQuestions.QuestionPosee>();
    private readonly List<S_TriggerLog> motsCles = new List<S_TriggerLog>();
    private List<MotGlossaireJson> glossaire = new List<MotGlossaireJson>();
    private int idTentative;                                               // tentative remise (0 = inconnue)
    private List<TentativeResume> tentatives = new List<TentativeResume>();

    private Task<string> exportEnCours;   // "" = réussi, sinon message d'erreur
    private string cheminZip = "";

    private static readonly Color couleurOk = new Color(0.15f, 0.55f, 0.30f);
    private static readonly Color couleurErreur = new Color(0.75f, 0.22f, 0.17f);
    private static readonly Color couleurInfo = new Color(0.42f, 0.45f, 0.50f);

    private void Start()
    {
        BrancherBoutons();
    }

    // ---------------- Appelée par NavigationEtudiant ----------------

    // Récupère tout ce qu'il faut exporter (la vidéo est déjà sauvegardée à ce moment-là)
    public void Preparer(EntrevueController controleur, EntrevueQuestions questions)
    {
        entrevue = controleur;
        cheminVideo = controleur != null ? controleur.CheminVideo : "";
        dureeSecondes = controleur != null ? Mathf.RoundToInt(controleur.DureeSecondes) : 0;
        dateSession = DateTime.Now.ToString("yyyy-MM-dd HH:mm");   // format attendu par l'import de l'enseignant

        devoir = TableauBordController.DevoirSelectionne;
        questionnaire = questions != null ? questions.QuestionnaireActuel : null;
        if (questionnaire == null)
            questionnaire = PremierQuestionnaire(devoir);
        catalogue = TrouverCatalogue(devoir, questionnaire);

        questionsPosees.Clear();
        motsCles.Clear();
        if (questions != null)
        {
            questionsPosees.AddRange(questions.QuestionsPosees);
            motsCles.AddRange(questions.DeclencheursDetectes);
        }
        glossaire = TableauBordController.GlossaireDe(devoir);

        // Tentatives de pratique pour ce devoir (la tentative de cette entrevue vient d'être enregistrée)
        idTentative = controleur != null ? controleur.IdTentativeActuelle : 0;
        tentatives = SessionEtudiant.EstConnecte && devoir != null
            ? new TentativeService().ListerPourDevoir(SessionEtudiant.Id, devoir.NomDevoir)
            : new List<TentativeResume>();

        cheminZip = "";
        confirmationRetour = false;
        BrancherBoutons();
        if (boutonRetour != null) boutonRetour.text = "Back to dashboard";
        Remplir();
    }

    // ---------------- Interface ----------------

    private void BrancherBoutons()
    {
        if (boutonsBranches) return;

        if (document == null) document = GetComponent<UIDocument>();
        if (document == null || document.rootVisualElement == null) return;

        VisualElement racine = document.rootVisualElement;
        boutonExporter = racine.Q<Button>("BoutonExporter");
        boutonRetour = racine.Q<Button>("BoutonRetourExport");
        boutonDossier = racine.Q<Button>("BoutonDossierExport");
        labelMessage = racine.Q<Label>("MessageExport");

        if (boutonExporter != null) boutonExporter.clicked += Exporter;
        if (boutonRetour != null) boutonRetour.clicked += Retour;
        if (boutonDossier != null) boutonDossier.clicked += () => MontrerDansDossier(cheminZip);

        // Vie privée : après l'export, l'étudiant peut retirer la vidéo de ce PC (le .zip exporté reste)
        if (boutonDossier != null && boutonDossier.parent != null && racine.Q<Button>("BoutonSupprimerVideoExport") == null)
        {
            boutonSupprimerVideo = new Button(SupprimerVideo) { name = "BoutonSupprimerVideoExport", text = "Delete video from this PC" };
            boutonSupprimerVideo.AddToClassList("bouton-secondaire");
            boutonSupprimerVideo.style.marginRight = 8;
            boutonSupprimerVideo.style.display = DisplayStyle.None;
            boutonDossier.parent.Insert(boutonDossier.parent.IndexOf(boutonDossier), boutonSupprimerVideo);
        }

        boutonsBranches = true;
    }

    private void Remplir()
    {
        if (document == null || document.rootVisualElement == null) return;
        VisualElement racine = document.rootVisualElement;

        string nomDevoir = devoir != null ? devoir.NomDevoir : "-";
        Texte(racine, "FilDevoir", nomDevoir);
        Texte(racine, "InfoEtudiant", NomCompletEtudiant() +
            (string.IsNullOrWhiteSpace(SessionEtudiant.Courriel) ? "" : "  (" + SessionEtudiant.Courriel + ")"));
        Texte(racine, "InfoDevoir", nomDevoir);
        Texte(racine, "InfoNiveau", catalogue != null && !string.IsNullOrEmpty(catalogue.NomNiveau) ? catalogue.NomNiveau : "-");
        Texte(racine, "InfoQuestionnaire", questionnaire != null ? questionnaire.Titre : "-");
        Texte(racine, "InfoDuree", (dureeSecondes / 60).ToString("00") + ":" + (dureeSecondes % 60).ToString("00"));
        Texte(racine, "InfoVideo", VideoPrete()
            ? "Ready (" + (new FileInfo(cheminVideo).Length / (1024f * 1024f)).ToString("0.0") + " MB)"
            : "Missing");
        Texte(racine, "InfoQuestions", questionsPosees.Count.ToString());
        Texte(racine, "InfoMotsCles", motsCles.Count.ToString());
        Texte(racine, "InfoGlossaire", glossaire.Count.ToString());

        RemplirQuestions(racine);

        if (boutonDossier != null) boutonDossier.style.display = DisplayStyle.None;
        CacherSuppressionVideo();

        if (!VideoPrete())
        {
            Message("No video was recorded: the export is not possible. Go back to the Waiting Room to try again.", couleurErreur);
            if (boutonExporter != null) boutonExporter.SetEnabled(false);
            return;
        }

        if (boutonExporter != null) boutonExporter.SetEnabled(true);

        if (catalogue == null || catalogue.IdNiveau <= 0 || questionnaire == null || questionnaire.IdQuestionnaire <= 0
            || string.IsNullOrWhiteSpace(SessionEtudiant.Courriel))
            Message("Warning: the level, questionnaire or email is missing. Your teacher may not be able to import this file.", couleurErreur);
        else
            Message("Click \"Export (.zip)\" and choose where to save the file, then send it to your teacher.", couleurInfo);
    }

    private void RemplirQuestions(VisualElement racine)
    {
        VisualElement liste = racine.Q<VisualElement>("ListeQuestionsPosees");
        if (liste == null) return;

        liste.Clear();

        if (questionsPosees.Count == 0)
        {
            liste.Add(Cellule("No question was asked.", false));
            return;
        }

        int numero = 0;
        foreach (EntrevueQuestions.QuestionPosee q in questionsPosees)
        {
            numero++;
            var ligne = new VisualElement();
            ligne.AddToClassList("ligne");
            ligne.style.flexDirection = FlexDirection.Column;

            ligne.Add(Cellule(numero + ". " + (q.EstSuivi ? "[Follow-up] " : "") + q.Texte, true));
            ligne.Add(Cellule("Answer: " + (string.IsNullOrWhiteSpace(q.Reponse) ? "(not recognized)" : q.Reponse), false));
            liste.Add(ligne);
        }
    }

    // ---------------- Export ----------------

    private void Exporter()
    {
        if (exportEnCours != null) return;

        if (!VideoPrete())
        {
            Message("The video file was not found. The export is not possible.", couleurErreur);
            return;
        }

        string depart = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string choix = StandaloneFileBrowser.SaveFilePanel("Export your interview for your teacher", depart, NomFichierZip(), "zip");

        if (string.IsNullOrEmpty(choix))
        {
            Message("Export cancelled.", couleurInfo);
            return;
        }
        if (!choix.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            choix += ".zip";

        // Le texte des fichiers est préparé ici (thread principal : JsonUtility)
        string infoJson = JsonUtility.ToJson(CreerInfoEtudiant(), true);
        string questionsJson = JsonUtility.ToJson(CreerQuestions(), true);
        string glossaireJson = JsonUtility.ToJson(new GlossaireExportJson
        {
            NomDevoir = devoir != null ? devoir.NomDevoir : "",
            Mots = new List<MotGlossaireJson>(glossaire)
        }, true);
        string resume = CreerResume();
        string video = cheminVideo;

        cheminZip = choix;
        if (boutonExporter != null) boutonExporter.SetEnabled(false);
        if (boutonDossier != null) boutonDossier.style.display = DisplayStyle.None;
        CacherSuppressionVideo();
        Message("Exporting... please wait (the video can take a few seconds).", couleurInfo);

        // Le zip (surtout la vidéo) est écrit en arrière-plan pour ne pas figer le jeu
        exportEnCours = Task.Run(() => CreerZip(choix, video, infoJson, questionsJson, glossaireJson, resume));
    }

    private void Update()
    {
        // Pas de 2e clic à temps : le bouton de suppression revient à son texte normal
        if (confirmationSuppression && Time.unscaledTime > finConfirmation)
        {
            confirmationSuppression = false;
            if (boutonSupprimerVideo != null) boutonSupprimerVideo.text = "Delete video from this PC";
        }

        if (exportEnCours == null || !exportEnCours.IsCompleted) return;

        string erreur = exportEnCours.IsFaulted ? exportEnCours.Exception.GetBaseException().Message : exportEnCours.Result;
        exportEnCours = null;
        if (boutonExporter != null) boutonExporter.SetEnabled(true);

        if (string.IsNullOrEmpty(erreur))
        {
            if (entrevue != null) entrevue.MarquerExportee();
            if (idTentative > 0) new TentativeService().MarquerRemise(idTentative);
            if (ExportReussi != null) ExportReussi();
            if (boutonDossier != null) boutonDossier.style.display = DisplayStyle.Flex;
            if (boutonSupprimerVideo != null && VideoPrete()) boutonSupprimerVideo.style.display = DisplayStyle.Flex;
            Message("Export done! Send this file to your teacher (Teams, email...):\n" + cheminZip, couleurOk);
            Debug.Log("[EXPORT] Zip créé : " + cheminZip);
        }
        else
        {
            Message("Export failed: " + erreur + "\nChoose another folder and try again.", couleurErreur);
            Debug.LogWarning("[EXPORT] Erreur : " + erreur);
        }
    }

    // Écrit le zip dans un fichier temporaire, puis le renomme (pas de zip à moitié écrit)
    private static string CreerZip(string cheminZip, string video, string infoJson, string questionsJson,
        string glossaireJson, string resume)
    {
        string temp = cheminZip + ".tmp";
        try
        {
            if (File.Exists(temp)) File.Delete(temp);

            using (FileStream flux = new FileStream(temp, FileMode.Create, FileAccess.Write))
            using (ZipArchive zip = new ZipArchive(flux, ZipArchiveMode.Create))
            {
                // La vidéo est déjà compressée (mp4) : on la copie telle quelle, c'est plus rapide
                zip.CreateEntryFromFile(video, "student_recording.mp4", System.IO.Compression.CompressionLevel.NoCompression);
                AjouterTexte(zip, "student_info.json", infoJson);
                AjouterTexte(zip, "questions.json", questionsJson);
                AjouterTexte(zip, "glossary.json", glossaireJson);
                AjouterTexte(zip, "summary.txt", resume);
            }

            if (File.Exists(cheminZip)) File.Delete(cheminZip);
            File.Move(temp, cheminZip);
            return "";
        }
        catch (Exception e)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            return e.Message;
        }
    }

    private static void AjouterTexte(ZipArchive zip, string nom, string contenu)
    {
        ZipArchiveEntry entree = zip.CreateEntry(nom, System.IO.Compression.CompressionLevel.Optimal);
        using (var ecrivain = new StreamWriter(entree.Open(), new UTF8Encoding(false)))
            ecrivain.Write(contenu ?? "");
    }

    // ---------------- Suppression de la vidéo (après l'export) ----------------

    private void SupprimerVideo()
    {
        if (exportEnCours != null) return;
        if (!VideoPrete())
        {
            CacherSuppressionVideo();
            return;
        }

        // 1er clic : on demande confirmation (6 secondes pour recliquer)
        if (!confirmationSuppression)
        {
            confirmationSuppression = true;
            finConfirmation = Time.unscaledTime + 6f;
            boutonSupprimerVideo.text = "Click again to delete";
            Message("This removes the recording from this PC only. The .zip you exported is kept:\n" + cheminZip, couleurInfo);
            return;
        }

        try
        {
            File.Delete(cheminVideo);
            CacherSuppressionVideo();
            if (boutonExporter != null) boutonExporter.SetEnabled(false);
            if (document != null && document.rootVisualElement != null)
                Texte(document.rootVisualElement, "InfoVideo", "Deleted from this PC");
            Message("The video was deleted from this PC. Your exported file is not affected:\n" + cheminZip, couleurOk);
            Debug.Log("[EXPORT] Vidéo supprimée du PC après l'export : " + cheminVideo);
        }
        catch (Exception e)
        {
            confirmationSuppression = false;
            if (boutonSupprimerVideo != null) boutonSupprimerVideo.text = "Delete video from this PC";
            Message("The video could not be deleted. Close any video player that is using it, then try again.", couleurErreur);
            Debug.LogWarning("[EXPORT] Suppression de la vidéo impossible : " + e.Message);
        }
    }

    private void CacherSuppressionVideo()
    {
        confirmationSuppression = false;
        if (boutonSupprimerVideo == null) return;
        boutonSupprimerVideo.text = "Delete video from this PC";
        boutonSupprimerVideo.style.display = DisplayStyle.None;
    }

    // ---------------- Contenu ----------------

    private InfoEtudiantJson CreerInfoEtudiant()
    {
        string nomNiveau = catalogue != null ? catalogue.NomNiveau : "";
        var info = new InfoEtudiantJson
        {
            Nom = SessionEtudiant.Nom ?? "",
            Prenom = SessionEtudiant.Prenom ?? "",
            Courriel = SessionEtudiant.Courriel ?? "",
            IdNiveau = catalogue != null ? catalogue.IdNiveau : 0,
            NomNiveau = nomNiveau,
            NameNiveau = nomNiveau,
            LevelName = nomNiveau,
            IdQuestionnaire = questionnaire != null ? questionnaire.IdQuestionnaire : 0,
            NameQuestionnaire = questionnaire != null ? questionnaire.Titre : "",
            DateSession = dateSession
        };
        info.TriggersDetectes.AddRange(motsCles);
        info.DureeSecondes = dureeSecondes;
        GroupeJson groupe = ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir);
        if (groupe != null)
        {
            info.IdGroupe = groupe.IdGroupe;
            info.NomGroupe = groupe.Nom;
        }
        info.Tentatives.AddRange(CreerTentatives());
        info.QuestionsPosees.AddRange(questionsPosees);
        return info;
    }

    // Résumé des tentatives du même devoir : seule celle de cette entrevue est "remise"
    private List<TentativeJson> CreerTentatives()
    {
        var liste = new List<TentativeJson>();
        bool remiseTrouvee = false;

        foreach (TentativeResume t in tentatives)
        {
            bool remise = idTentative > 0 && t.Id == idTentative;
            if (remise) remiseTrouvee = true;

            liste.Add(new TentativeJson
            {
                DateTentative = t.DateTentative,
                DureeSecondes = remise ? dureeSecondes : t.DureeSecondes,
                NbMotsCles = remise ? motsCles.Count : t.NbMotsCles,
                PointsMotsCles = remise ? PointsMotsCles() : t.PointsMotsCles,
                EstRemise = remise
            });
        }

        // La tentative remise n'est pas dans la base (ex. pas connecté) : on l'ajoute quand même
        if (!remiseTrouvee)
        {
            liste.Add(new TentativeJson
            {
                DateTentative = dateSession,
                DureeSecondes = dureeSecondes,
                NbMotsCles = motsCles.Count,
                PointsMotsCles = PointsMotsCles(),
                EstRemise = true
            });
        }
        return liste;
    }

    private int PointsMotsCles()
    {
        int total = 0;
        foreach (S_TriggerLog m in motsCles)
            if (m != null) total += m.Points;
        return total;
    }

    private QuestionsJson CreerQuestions()
    {
        var q = new QuestionsJson
        {
            NomDevoir = devoir != null ? devoir.NomDevoir : "",
            Questionnaire = questionnaire != null ? questionnaire.Titre : "",
            DateSession = dateSession,
            DureeSecondes = dureeSecondes
        };
        q.QuestionsPosees.AddRange(questionsPosees);
        q.MotsClesDetectes.AddRange(motsCles);
        return q;
    }

    private string CreerResume()
    {
        var sb = new StringBuilder();
        sb.AppendLine("INTERVIEW SUMMARY");
        sb.AppendLine("=================");
        sb.AppendLine("Student       : " + NomCompletEtudiant() + " <" + (SessionEtudiant.Courriel ?? "") + ">");
        sb.AppendLine("Assignment    : " + (devoir != null ? devoir.NomDevoir : "-"));
        sb.AppendLine("Level         : " + (catalogue != null ? catalogue.NomNiveau : "-"));
        GroupeJson groupeResume = ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir);
        sb.AppendLine("Group         : " + (groupeResume != null ? groupeResume.Nom : "-"));
        sb.AppendLine("Questionnaire : " + (questionnaire != null ? questionnaire.Titre : "-"));
        sb.AppendLine("Date          : " + dateSession);
        sb.AppendLine("Duration      : " + (dureeSecondes / 60).ToString("00") + ":" + (dureeSecondes % 60).ToString("00"));
        sb.AppendLine("Attempts      : " + Mathf.Max(1, CreerTentatives().Count) + " (practice + submitted)");
        sb.AppendLine();

        sb.AppendLine("QUESTIONS ASKED");
        sb.AppendLine("---------------");
        if (questionsPosees.Count == 0)
            sb.AppendLine("(none)");
        int numero = 0;
        foreach (EntrevueQuestions.QuestionPosee q in questionsPosees)
        {
            numero++;
            sb.AppendLine(numero + ". " + (q.EstSuivi ? "[Follow-up] " : "") + q.Texte);
            sb.AppendLine("   Answer: " + (string.IsNullOrWhiteSpace(q.Reponse) ? "(not recognized)" : q.Reponse));
        }
        sb.AppendLine();

        sb.AppendLine("KEYWORDS DETECTED");
        sb.AppendLine("-----------------");
        if (motsCles.Count == 0)
            sb.AppendLine("(none)");
        foreach (S_TriggerLog m in motsCles)
            sb.AppendLine("- \"" + m.MotCle + "\" (question " + m.IdQuestion + ", " + m.Points + " pts)");
        sb.AppendLine();

        sb.AppendLine("GLOSSARY");
        sb.AppendLine("--------");
        if (glossaire.Count == 0)
            sb.AppendLine("(none)");
        foreach (MotGlossaireJson g in glossaire)
            sb.AppendLine("- " + g.Mot + " : " + g.Definition);

        return sb.ToString();
    }

    // ---------------- Outils ----------------

    private bool VideoPrete()
    {
        return !string.IsNullOrEmpty(cheminVideo) && File.Exists(cheminVideo);
    }

    private string NomCompletEtudiant()
    {
        string nom = ((SessionEtudiant.Prenom ?? "") + " " + (SessionEtudiant.Nom ?? "")).Trim();
        return nom == "" ? "-" : nom;
    }

    // Prenom_Nom_Devoir_date.zip (sans caractères interdits)
    private string NomFichierZip()
    {
        string nom = (SessionEtudiant.Prenom ?? "") + "_" + (SessionEtudiant.Nom ?? "") + "_"
            + (devoir != null ? devoir.NomDevoir : "interview") + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm");
        foreach (char c in Path.GetInvalidFileNameChars())
            nom = nom.Replace(c, '_');
        return nom.Replace(' ', '_');
    }

    private static QuestionnaireJson PremierQuestionnaire(DevoirImporte d)
    {
        if (d == null || d.Catalogues == null) return null;
        foreach (CatalogueJson c in d.Catalogues)
            if (c != null && c.Questionnaires != null && c.Questionnaires.Count > 0)
                return c.Questionnaires[0];
        return null;
    }

    private static CatalogueJson TrouverCatalogue(DevoirImporte d, QuestionnaireJson q)
    {
        if (d == null || d.Catalogues == null) return null;
        foreach (CatalogueJson c in d.Catalogues)
        {
            if (c == null || c.Questionnaires == null) continue;
            if (q != null && c.Questionnaires.Contains(q)) return c;
            if (q != null)
                foreach (QuestionnaireJson x in c.Questionnaires)
                    if (x != null && x.IdQuestionnaire == q.IdQuestionnaire) return c;
        }
        return d.Catalogues.Count > 0 ? d.Catalogues[0] : null;
    }

    private bool confirmationRetour;
    private float finConfirmationRetour;

    // Sans export, la vidéo n'est pas gardée sur le PC (vie privée) : on prévient d'abord, 2e clic pour partir
    private void Retour()
    {
        if (exportEnCours != null) return; // on attend la fin de l'export

        bool exportee = !string.IsNullOrEmpty(cheminZip) && File.Exists(cheminZip);
        if (!exportee && VideoPrete())
        {
            if (!confirmationRetour || Time.unscaledTime > finConfirmationRetour)
            {
                confirmationRetour = true;
                finConfirmationRetour = Time.unscaledTime + 6f;
                if (boutonRetour != null) boutonRetour.text = "Leave without sending";
                Message("Your interview has not been sent to your teacher. If you leave now, the video is deleted from this PC (the attempt stays in your History).", couleurErreur);
                return;
            }
            try { File.Delete(cheminVideo); }
            catch (Exception e) { Debug.LogWarning("[EXPORT] Vidéo non envoyée impossible à supprimer : " + e.Message); }
        }

        confirmationRetour = false;
        if (boutonRetour != null) boutonRetour.text = "Back to dashboard";
        if (RetourTableauBord != null) RetourTableauBord();
    }

    private void Texte(VisualElement racine, string nom, string texte)
    {
        Label label = racine.Q<Label>(nom);
        if (label != null) label.text = texte;
    }

    private Label Cellule(string texte, bool gras)
    {
        var label = new Label(texte);
        label.AddToClassList("cellule");
        label.style.whiteSpace = WhiteSpace.Normal;
        if (gras) label.style.unityFontStyleAndWeight = FontStyle.Bold;
        return label;
    }

    private void Message(string texte, Color couleur)
    {
        if (labelMessage == null) return;
        labelMessage.text = texte;
        labelMessage.style.color = couleur;
    }

    private void MontrerDansDossier(string chemin)
    {
        if (string.IsNullOrEmpty(chemin) || !File.Exists(chemin)) return;

        try
        {
            if (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer)
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + chemin.Replace('/', '\\') + "\"");
            else
                Application.OpenURL("file:///" + Path.GetDirectoryName(chemin).Replace('\\', '/'));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[EXPORT] Impossible d'ouvrir le dossier : " + e.Message);
        }
    }
}

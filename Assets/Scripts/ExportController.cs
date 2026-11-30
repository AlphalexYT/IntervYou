using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using SFB;

// Page "Export" : s'ouvre après "Stop & export" dans l'entrevue.
// Le bouton "Export (.zip)" crée UN seul zip pour l'enseignant :
//   - student_recording.mp4 : la vidéo (écran du jeu + webcam + son)
//   - student_info.json     : infos lues par l'import de l'enseignant (S_StudentMetadata, SubmissionFormat.cs)
//   - questions.json        : questions posées + réponses reconnues + mots-clés détectés
//   - glossary.json         : glossaire du devoir
//   - summary.txt           : résumé lisible
// Sur l'objet EcranExport (avec son UIDocument).
public class ExportController : MonoBehaviour
{
    // Branché par NavigationEtudiant
    public Action RetourTableauBord;
    public Action ExportReussi;     // le zip est créé : le devoir est terminé

    [Serializable]
    private class QuestionsJson
    {
        public string NomDevoir;
        public string Questionnaire;
        public string DateSession;
        public int DureeSecondes;
        public List<S_QuestionPosee> QuestionsPosees;
        public List<S_TriggerLog> MotsClesDetectes;
    }

    [Serializable]
    private class GlossaireExportJson
    {
        public string NomDevoir;
        public List<MotGlossaireJson> Mots;
    }

    private const string TexteSupprimer = "Delete video from this PC";
    private static readonly Color CouleurOk = new Color(0.15f, 0.55f, 0.30f);
    private static readonly Color CouleurErreur = new Color(0.75f, 0.22f, 0.17f);
    private static readonly Color CouleurInfo = new Color(0.42f, 0.45f, 0.50f);

    // --- Interface ---
    private VisualElement racine;
    private Button boutonExporter;
    private Button boutonRetour;
    private Button boutonDossier;
    private Button boutonSupprimerVideo;   // visible seulement après un export réussi
    private Label labelMessage;
    // 1er clic = demande de confirmation (6 s pour recliquer), 2e clic = action
    private float finConfirmationSuppression;
    private float finConfirmationRetour;

    // --- Ce qu'on exporte ---
    private EntrevueController entrevue;
    private string cheminVideo = "";
    private int dureeSecondes;
    private string dateSession = "";
    private DevoirImporte devoir;
    private CatalogueJson catalogue;
    private QuestionnaireJson questionnaire;
    private GroupeJson groupe;
    private int idTentative;   // tentative de cette entrevue (0 = inconnue)
    private List<S_QuestionPosee> questionsPosees = new List<S_QuestionPosee>();
    private List<S_TriggerLog> motsCles = new List<S_TriggerLog>();
    private List<MotGlossaireJson> glossaire = new List<MotGlossaireJson>();
    private List<S_TentativeEtudiant> tentatives = new List<S_TentativeEtudiant>();

    private Task<string> exportEnCours;   // "" = réussi, sinon message d'erreur
    private string cheminZip = "";

    // ---------------- Appelée par NavigationEtudiant ----------------

    // Récupère tout ce qu'il faut exporter (la vidéo est déjà sauvegardée à ce moment-là)
    public void Preparer(EntrevueController controleur, EntrevueQuestions questions)
    {
        if (racine == null)
            Initialiser();

        entrevue = controleur;
        cheminVideo = controleur.CheminVideo;
        dureeSecondes = Mathf.RoundToInt(controleur.DureeSecondes);
        dateSession = DateTime.Now.ToString("yyyy-MM-dd HH:mm");   // format attendu par l'import de l'enseignant

        devoir = TableauBordController.DevoirSelectionne;
        questionnaire = questions.QuestionnaireActuel
            ?? devoir?.Catalogues.Where(c => c?.Questionnaires != null).SelectMany(c => c.Questionnaires).FirstOrDefault();
        catalogue = devoir?.Catalogues.FirstOrDefault(c => c?.Questionnaires != null && questionnaire != null
                        && c.Questionnaires.Any(x => x == questionnaire || x?.IdQuestionnaire == questionnaire.IdQuestionnaire))
                    ?? devoir?.Catalogues.FirstOrDefault();
        groupe = ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir);
        questionsPosees = new List<S_QuestionPosee>(questions.QuestionsPosees);
        motsCles = new List<S_TriggerLog>(questions.DeclencheursDetectes);
        glossaire = TableauBordController.GlossaireDe(devoir);
        idTentative = controleur.IdTentativeActuelle;
        tentatives = CreerTentatives();

        cheminZip = "";
        finConfirmationRetour = 0;
        boutonRetour.text = "Back to dashboard";
        Remplir();
    }

    // ---------------- Interface ----------------

    private void Initialiser()
    {
        racine = GetComponent<UIDocument>().rootVisualElement;
        boutonExporter = racine.Q<Button>("BoutonExporter");
        boutonRetour = racine.Q<Button>("BoutonRetourExport");
        boutonDossier = racine.Q<Button>("BoutonDossierExport");
        labelMessage = racine.Q<Label>("MessageExport");

        boutonExporter.clicked += Exporter;
        boutonRetour.clicked += Retour;
        boutonDossier.clicked += MontrerDansDossier;

        // Vie privée : après l'export, l'étudiant peut retirer la vidéo de ce PC (le .zip exporté reste)
        boutonSupprimerVideo = new Button(SupprimerVideo) { name = "BoutonSupprimerVideoExport", text = TexteSupprimer };
        boutonSupprimerVideo.AddToClassList("bouton-secondaire");
        boutonSupprimerVideo.style.marginRight = 8;
        boutonDossier.parent.Insert(boutonDossier.parent.IndexOf(boutonDossier), boutonSupprimerVideo);
    }

    private void Remplir()
    {
        string nomDevoir = devoir != null ? devoir.NomDevoir : "-";
        Texte("FilDevoir", nomDevoir);
        Texte("InfoEtudiant", NomCompletEtudiant() +
            (string.IsNullOrWhiteSpace(SessionEtudiant.Courriel) ? "" : "  (" + SessionEtudiant.Courriel + ")"));
        Texte("InfoDevoir", nomDevoir);
        Texte("InfoNiveau", string.IsNullOrEmpty(catalogue?.NomNiveau) ? "-" : catalogue.NomNiveau);
        Texte("InfoQuestionnaire", questionnaire != null ? questionnaire.Titre : "-");
        Texte("InfoDuree", Duree());
        Texte("InfoVideo", VideoPrete()
            ? "Ready (" + (new FileInfo(cheminVideo).Length / (1024f * 1024f)).ToString("0.0") + " MB)"
            : "Missing");
        Texte("InfoQuestions", questionsPosees.Count.ToString());
        Texte("InfoMotsCles", motsCles.Count.ToString());
        Texte("InfoGlossaire", glossaire.Count.ToString());

        // Questions posées et réponses reconnues
        VisualElement liste = racine.Q("ListeQuestionsPosees");
        liste.Clear();
        if (questionsPosees.Count == 0)
            liste.Add(Cellule("No question was asked.", false));
        for (int i = 0; i < questionsPosees.Count; i++)
        {
            var ligne = new VisualElement();
            ligne.AddToClassList("ligne");
            ligne.style.flexDirection = FlexDirection.Column;
            ligne.Add(Cellule(LigneQuestion(i), true));
            ligne.Add(Cellule(LigneReponse(i), false));
            liste.Add(ligne);
        }

        boutonDossier.style.display = DisplayStyle.None;
        CacherSuppressionVideo();
        boutonExporter.SetEnabled(VideoPrete());

        if (!VideoPrete())
            Message("No video was recorded: the export is not possible. Go back to the Waiting Room to try again.", CouleurErreur);
        else if (catalogue == null || catalogue.IdNiveau <= 0 || questionnaire == null || questionnaire.IdQuestionnaire <= 0
                 || string.IsNullOrWhiteSpace(SessionEtudiant.Courriel))
            Message("Warning: the level, questionnaire or email is missing. Your teacher may not be able to import this file.", CouleurErreur);
        else
            Message("Click \"Export (.zip)\" and choose where to save the file, then send it to your teacher.", CouleurInfo);
    }

    // ---------------- Export ----------------

    private void Exporter()
    {
        if (exportEnCours != null) return;
        if (!VideoPrete())
        {
            Message("The video file was not found. The export is not possible.", CouleurErreur);
            return;
        }

        string choix = StandaloneFileBrowser.SaveFilePanel("Export your interview for your teacher",
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), NomFichierZip(), "zip");
        if (string.IsNullOrEmpty(choix))
        {
            Message("Export cancelled.", CouleurInfo);
            return;
        }
        if (!choix.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            choix += ".zip";

        // Le texte des fichiers est préparé ici (JsonUtility : thread principal seulement)
        var fichiers = new Dictionary<string, string>
        {
            ["student_info.json"] = JsonUtility.ToJson(CreerInfoEtudiant(), true),
            ["questions.json"] = JsonUtility.ToJson(new QuestionsJson
            {
                NomDevoir = devoir != null ? devoir.NomDevoir : "",
                Questionnaire = questionnaire != null ? questionnaire.Titre : "",
                DateSession = dateSession,
                DureeSecondes = dureeSecondes,
                QuestionsPosees = questionsPosees,
                MotsClesDetectes = motsCles
            }, true),
            ["glossary.json"] = JsonUtility.ToJson(new GlossaireExportJson
            {
                NomDevoir = devoir != null ? devoir.NomDevoir : "",
                Mots = glossaire
            }, true),
            ["summary.txt"] = CreerResume()
        };
        string video = cheminVideo;

        cheminZip = choix;
        boutonExporter.SetEnabled(false);
        boutonDossier.style.display = DisplayStyle.None;
        CacherSuppressionVideo();
        Message("Exporting... please wait (the video can take a few seconds).", CouleurInfo);

        // Le zip (surtout la vidéo) est écrit en arrière-plan pour ne pas figer le jeu
        exportEnCours = Task.Run(() => CreerZip(choix, video, fichiers));
    }

    private void Update()
    {
        // Pas de 2e clic à temps : le bouton de suppression revient à son texte normal
        if (boutonSupprimerVideo != null && finConfirmationSuppression > 0 && Time.unscaledTime > finConfirmationSuppression)
        {
            finConfirmationSuppression = 0;
            boutonSupprimerVideo.text = TexteSupprimer;
        }

        if (exportEnCours == null || !exportEnCours.IsCompleted) return;

        string erreur = exportEnCours.IsFaulted ? exportEnCours.Exception.GetBaseException().Message : exportEnCours.Result;
        exportEnCours = null;
        boutonExporter.SetEnabled(true);

        if (erreur == "")
        {
            entrevue.MarquerExportee();
            if (idTentative > 0) new TentativeService().MarquerRemise(idTentative);
            ExportReussi?.Invoke();
            boutonDossier.style.display = DisplayStyle.Flex;
            if (VideoPrete()) boutonSupprimerVideo.style.display = DisplayStyle.Flex;
            Message("Export done! Send this file to your teacher (Teams, email...):\n" + cheminZip, CouleurOk);
        }
        else
        {
            Message("Export failed: " + erreur + "\nChoose another folder and try again.", CouleurErreur);
            Debug.LogWarning("[EXPORT] Erreur : " + erreur);
        }
    }

    // Écrit le zip dans un fichier temporaire, puis le renomme (pas de zip à moitié écrit)
    private static string CreerZip(string cheminZip, string video, Dictionary<string, string> fichiers)
    {
        string temp = cheminZip + ".tmp";
        try
        {
            if (File.Exists(temp)) File.Delete(temp);
            using (ZipArchive zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                // La vidéo est déjà compressée (mp4) : on la copie telle quelle, c'est plus rapide
                zip.CreateEntryFromFile(video, "student_recording.mp4", System.IO.Compression.CompressionLevel.NoCompression);
                foreach (KeyValuePair<string, string> f in fichiers)
                    using (var ecrivain = new StreamWriter(zip.CreateEntry(f.Key, System.IO.Compression.CompressionLevel.Optimal).Open(), new UTF8Encoding(false)))
                        ecrivain.Write(f.Value);
            }
            if (File.Exists(cheminZip)) File.Delete(cheminZip);
            File.Move(temp, cheminZip);
            return "";
        }
        catch (Exception e)
        {
            try { File.Delete(temp); } catch { }
            return e.Message;
        }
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

        if (finConfirmationSuppression == 0)
        {
            finConfirmationSuppression = Time.unscaledTime + 6f;
            boutonSupprimerVideo.text = "Click again to delete";
            Message("This removes the recording from this PC only. The .zip you exported is kept:\n" + cheminZip, CouleurInfo);
            return;
        }

        try
        {
            File.Delete(cheminVideo);
            CacherSuppressionVideo();
            boutonExporter.SetEnabled(false);
            Texte("InfoVideo", "Deleted from this PC");
            Message("The video was deleted from this PC. Your exported file is not affected:\n" + cheminZip, CouleurOk);
        }
        catch (Exception e)
        {
            finConfirmationSuppression = 0;
            boutonSupprimerVideo.text = TexteSupprimer;
            Message("The video could not be deleted. Close any video player that is using it, then try again.", CouleurErreur);
            Debug.LogWarning("[EXPORT] Suppression de la vidéo impossible : " + e.Message);
        }
    }

    private void CacherSuppressionVideo()
    {
        finConfirmationSuppression = 0;
        boutonSupprimerVideo.text = TexteSupprimer;
        boutonSupprimerVideo.style.display = DisplayStyle.None;
    }

    // Sans export, la vidéo n'est pas gardée sur le PC (vie privée) : on prévient d'abord, 2e clic pour partir
    private void Retour()
    {
        if (exportEnCours != null) return; // on attend la fin de l'export

        bool exportee = cheminZip != "" && File.Exists(cheminZip);
        if (!exportee && VideoPrete())
        {
            if (Time.unscaledTime > finConfirmationRetour)
            {
                finConfirmationRetour = Time.unscaledTime + 6f;
                boutonRetour.text = "Leave without sending";
                Message("Your interview has not been sent to your teacher. If you leave now, the video is deleted from this PC (the attempt stays in your History).", CouleurErreur);
                return;
            }
            try { File.Delete(cheminVideo); }
            catch (Exception e) { Debug.LogWarning("[EXPORT] Vidéo non envoyée impossible à supprimer : " + e.Message); }
        }

        finConfirmationRetour = 0;
        boutonRetour.text = "Back to dashboard";
        RetourTableauBord?.Invoke();
    }

    // ---------------- Contenu ----------------

    private S_StudentMetadata CreerInfoEtudiant()
    {
        string nomNiveau = catalogue != null ? catalogue.NomNiveau : "";
        return new S_StudentMetadata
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
            DateSession = dateSession,
            TriggersDetectes = motsCles,
            IdGroupe = groupe != null ? groupe.IdGroupe : 0,
            NomGroupe = groupe != null ? groupe.Nom : null,
            DureeSecondes = dureeSecondes,
            QuestionsPosees = questionsPosees,
            Tentatives = tentatives
        };
    }

    // Tentatives de pratique pour ce devoir (sans les vidéos) : seule celle de cette entrevue est "remise"
    private List<S_TentativeEtudiant> CreerTentatives()
    {
        int points = motsCles.Sum(m => m != null ? m.Points : 0);
        var liste = new List<S_TentativeEtudiant>();
        bool remiseTrouvee = false;

        foreach (TentativeResume t in new TentativeService().ListerPourDevoir(SessionEtudiant.Id, devoir?.NomDevoir))
        {
            bool remise = idTentative > 0 && t.Id == idTentative;
            remiseTrouvee |= remise;
            liste.Add(new S_TentativeEtudiant
            {
                DateTentative = t.DateTentative,
                DureeSecondes = remise ? dureeSecondes : t.DureeSecondes,
                NbMotsCles = remise ? motsCles.Count : t.NbMotsCles,
                PointsMotsCles = remise ? points : t.PointsMotsCles,
                EstRemise = remise
            });
        }

        // La tentative remise n'est pas dans la base : on l'ajoute quand même
        if (!remiseTrouvee)
            liste.Add(new S_TentativeEtudiant
            {
                DateTentative = dateSession, DureeSecondes = dureeSecondes,
                NbMotsCles = motsCles.Count, PointsMotsCles = points, EstRemise = true
            });
        return liste;
    }

    private string CreerResume()
    {
        var sb = new StringBuilder();
        sb.AppendLine("INTERVIEW SUMMARY");
        sb.AppendLine("=================");
        sb.AppendLine("Student       : " + NomCompletEtudiant() + " <" + (SessionEtudiant.Courriel ?? "") + ">");
        sb.AppendLine("Assignment    : " + (devoir != null ? devoir.NomDevoir : "-"));
        sb.AppendLine("Level         : " + (catalogue != null ? catalogue.NomNiveau : "-"));
        sb.AppendLine("Group         : " + (groupe != null ? groupe.Nom : "-"));
        sb.AppendLine("Questionnaire : " + (questionnaire != null ? questionnaire.Titre : "-"));
        sb.AppendLine("Date          : " + dateSession);
        sb.AppendLine("Duration      : " + Duree());
        sb.AppendLine("Attempts      : " + Mathf.Max(1, tentatives.Count) + " (practice + submitted)");
        sb.AppendLine();

        sb.AppendLine("QUESTIONS ASKED");
        sb.AppendLine("---------------");
        if (questionsPosees.Count == 0) sb.AppendLine("(none)");
        for (int i = 0; i < questionsPosees.Count; i++)
        {
            sb.AppendLine(LigneQuestion(i));
            sb.AppendLine("   " + LigneReponse(i));
        }
        sb.AppendLine();

        sb.AppendLine("KEYWORDS DETECTED");
        sb.AppendLine("-----------------");
        if (motsCles.Count == 0) sb.AppendLine("(none)");
        foreach (S_TriggerLog m in motsCles)
            sb.AppendLine("- \"" + m.MotCle + "\" (question " + m.IdQuestion + ", " + m.Points + " pts)");
        sb.AppendLine();

        sb.AppendLine("GLOSSARY");
        sb.AppendLine("--------");
        if (glossaire.Count == 0) sb.AppendLine("(none)");
        foreach (MotGlossaireJson g in glossaire)
            sb.AppendLine("- " + g.Mot + " : " + g.Definition);
        return sb.ToString();
    }

    // ---------------- Outils ----------------

    private string LigneQuestion(int i) => (i + 1) + ". " + (questionsPosees[i].EstSuivi ? "[Follow-up] " : "") + questionsPosees[i].Texte;
    private string LigneReponse(int i) =>
        "Answer: " + (string.IsNullOrWhiteSpace(questionsPosees[i].Reponse) ? "(not recognized)" : questionsPosees[i].Reponse);
    private string Duree() => (dureeSecondes / 60).ToString("00") + ":" + (dureeSecondes % 60).ToString("00");
    private bool VideoPrete() => !string.IsNullOrEmpty(cheminVideo) && File.Exists(cheminVideo);

    private static string NomCompletEtudiant()
    {
        string nom = ((SessionEtudiant.Prenom ?? "") + " " + (SessionEtudiant.Nom ?? "")).Trim();
        return nom == "" ? "-" : nom;
    }

    // Prenom_Nom_Devoir_date.zip (sans caractères interdits ni espaces)
    private string NomFichierZip()
    {
        string nom = (SessionEtudiant.Prenom ?? "") + "_" + (SessionEtudiant.Nom ?? "") + "_"
            + (devoir != null ? devoir.NomDevoir : "interview") + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm");
        return string.Join("_", nom.Split(Path.GetInvalidFileNameChars())).Replace(' ', '_');
    }

    private void MontrerDansDossier()
    {
        if (!File.Exists(cheminZip)) return;
        try
        {
            if (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer)
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + cheminZip.Replace('/', '\\') + "\"");
            else
                Application.OpenURL("file:///" + Path.GetDirectoryName(cheminZip).Replace('\\', '/'));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[EXPORT] Impossible d'ouvrir le dossier : " + e.Message);
        }
    }

    private void Texte(string nom, string texte) => racine.Q<Label>(nom).text = texte;

    private static Label Cellule(string texte, bool gras)
    {
        var label = new Label(texte);
        label.AddToClassList("cellule");
        label.style.whiteSpace = WhiteSpace.Normal;
        if (gras) label.style.unityFontStyleAndWeight = FontStyle.Bold;
        return label;
    }

    private void Message(string texte, Color couleur)
    {
        labelMessage.text = texte;
        labelMessage.style.color = couleur;
    }
}

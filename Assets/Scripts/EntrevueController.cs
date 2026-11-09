using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

// Gère l'ENVIRONNEMENT de l'entrevue (la partie de Salim) :
// - affiche la vraie webcam de l'étudiant
// - fait réagir le niveau micro au vrai volume du son
// - gère le minuteur global de l'entrevue
// - enregistre la vidéo automatiquement dès qu'on clique sur "Start interview"
// - bouton rouge : "Stop & export" : la vidéo est sauvegardée, puis la page Export du jeu s'ouvre (ExportController)
// - fenêtre de confirmation quand on quitte
// À attacher à l'objet EcranEntrevue.
public class EntrevueController : MonoBehaviour
{
    // Qualité de la vidéo (modifiable dans l'inspecteur)
    [SerializeField] private int largeurVideo = 1280;
    [SerializeField] private int hauteurVideo = 720;
    [SerializeField] private int imagesParSeconde = 24;

    // Coche cette case si la partie "écran" de la vidéo est à l'envers
    [SerializeField] private bool inverserImageEcran = false;

    private VisualElement racine;

    // Webcam
    private WebCamTexture webcam;
    private RenderTexture webcamRT;
    private VisualElement zoneWebcam;

    // Micro (un petit tampon de 10 secondes qui tourne en boucle)
    private AudioClip micClip;
    private string micDevice;
    private VisualElement[] barresMicro;

    public AudioClip MicClip => micClip;
    public string MicDevice => micDevice;

    // Minuteur
    private Label labelTimer;
    private float tempsEcoule;
    private bool minuteurEnCours;

    // Enregistrement de la vidéo
    private EnregistreurVideo enregistreur;
    private CaptureAudioJeu audioJeu;
    private Button boutonEnregistrer;
    private string dernierTexteBouton = "";
    private Color dernierCouleurBouton;
    private bool erreurAffichee;
    private bool attenteEnregistrement;          // on attend que la caméra soit prête
    private Coroutine coroutineAuto;
    private bool exportApresSauvegarde;          // l'étudiant a cliqué sur Stop : on propose l'export dès que la vidéo est prête

    private TentativeService tentativeService;
    private bool videoExportee;                  // true quand l'étudiant a exporté sa vidéo

    // Branché par NavigationEtudiant : ouvre la page Export quand la vidéo est prête
    public System.Action DemandeExport;

    // Branché par NavigationEtudiant : bouton "Back to waiting room" de la vérification
    public System.Action RetourSalleAttente;

    // Vérification avant l'entrevue : caméra 3D, intervieweurs, webcam, micro
    [SerializeField] private float delaiVerification = 10f;     // secondes max pour que tout soit prêt
    [SerializeField] private float delaiAvantQuestions = 3f;    // compte à rebours avant la 1re question
    private Coroutine coroutineVerification;
    private VisualElement panneauVerification;
    private Label titreVerification;
    private Label[] lignesVerification;
    private Label messageVerification;
    private VisualElement boutonsVerification;
    private static readonly string[] nomsVerification =
        { "3D interview room", "Interviewers in the room", "Webcam", "Microphone" };

    // Durée de l'entrevue en secondes (lue par la page Export)
    public float DureeSecondes { get { return tempsEcoule; } }

    // Appelée par ExportController quand le zip est créé
    public void MarquerExportee() { videoExportee = true; }

    // Id de la tentative de cette entrevue dans la base (0 = pas encore enregistrée) : lu par la page Export
    public int IdTentativeActuelle { get; private set; }

    // Fenêtre de confirmation
    private VisualElement popup;

    // Couleurs
    private static readonly Color rouge = new Color(0.75f, 0.22f, 0.17f);
    private static readonly Color rougeFonce = new Color(0.45f, 0.10f, 0.10f);
    private static readonly Color vert = new Color(0.15f, 0.55f, 0.30f);
    private static readonly Color gris = new Color(0.45f, 0.48f, 0.52f);
    private static readonly Color marine = new Color(0.12f, 0.23f, 0.40f);

    // Chemin de la dernière vidéo terminée (vide si aucune)
    public string CheminVideo
    {
        get
        {
            if (enregistreur != null && enregistreur.EtatActuel == EnregistreurVideo.Statut.Termine)
                return enregistreur.FichierFinal;
            return "";
        }
    }

    private void OnEnable()
    {
        StartCoroutine(InitialiserQuandPret());
    }

    // Sur certains PC, rootVisualElement est encore null dans OnEnable : on attend
    private IEnumerator InitialiserQuandPret()
    {
        UIDocument document = GetComponent<UIDocument>();
        while (document.rootVisualElement == null)
            yield return null;

        Initialiser();
    }

    private void Initialiser()
    {
        racine = GetComponent<UIDocument>().rootVisualElement;

        barresMicro = new VisualElement[5];
        for (int i = 0; i < 5; i++)
            barresMicro[i] = racine.Q<VisualElement>("Barre" + (i + 1));

        labelTimer = racine.Q<Label>("Timer");

        CreerBoutonEnregistrer();
    }

    // Appelée par NavigationEtudiant quand on entre dans l'entrevue.
    public void Demarrer()
    {
        if (racine == null)
            Initialiser(); // au cas où l'écran n'était pas encore prêt

        enregistreur = null; // nouvelle entrevue = nouvel enregistrement
        erreurAffichee = false;
        exportApresSauvegarde = false;
        videoExportee = false;
        IdTentativeActuelle = 0;

        DemarrerWebcam();
        DemarrerMicro();
        PreparerAudioJeu();

        // Le chrono démarre avec l'enregistrement, après la vérification
        tempsEcoule = 0f;
        minuteurEnCours = false;
        MettreAJourMinuteur();

        if (coroutineAuto != null)
        {
            StopCoroutine(coroutineAuto);
            coroutineAuto = null;
        }

        // On vérifie que tout est prêt AVANT de lancer l'enregistrement et les questions
        if (coroutineVerification != null)
            StopCoroutine(coroutineVerification);
        coroutineVerification = StartCoroutine(VerifierPuisDemarrer());
    }

    // ---------------- Vérification avant l'entrevue ----------------

    // Vérifie caméra 3D + intervieweurs + webcam + micro, puis : enregistrement + chrono,
    // petit délai, et enfin les questions. Si quelque chose manque après delaiVerification : on bloque.
    private IEnumerator VerifierPuisDemarrer()
    {
        attenteEnregistrement = true;
        AfficherVerification();

        bool[] ok = new bool[4];
        float attente = 0f;
        while (true)
        {
            ok[0] = Camera3DPrete();
            ok[1] = IntervieweursVisibles();
            ok[2] = WebcamPrete();
            ok[3] = MicroPret();
            MettreAJourVerification(ok, false);

            if (ok[0] && ok[1] && ok[2] && ok[3])
                break;

            attente += Time.unscaledDeltaTime;
            if (attente >= delaiVerification)
            {
                MettreAJourVerification(ok, true);
                AfficherEchecVerification(ok);
                attenteEnregistrement = false;
                coroutineVerification = null;
                Debug.LogWarning("[VERIF] Entrevue bloquée : 3D=" + ok[0] + " intervieweurs=" + ok[1]
                    + " webcam=" + ok[2] + " micro=" + ok[3]);
                yield break;
            }
            yield return null;
        }

        Debug.Log("[VERIF] Tout est prêt : compte à rebours (sans enregistrement).");

        // Compte à rebours : RIEN n'est enregistré, le chrono reste à 00:00
        tempsEcoule = 0f;
        minuteurEnCours = false;
        MettreAJourMinuteur();
        if (titreVerification != null)
            titreVerification.text = "Everything is ready!";
        float reste = delaiAvantQuestions;
        while (reste > 0f)
        {
            if (messageVerification != null)
                messageVerification.text = "The interview starts in " + Mathf.CeilToInt(reste) + "...";
            reste -= Time.unscaledDeltaTime;
            yield return null;
        }

        // Dernière vérification webcam + micro juste avant de partir
        ok[0] = Camera3DPrete();
        ok[1] = IntervieweursVisibles();
        ok[2] = WebcamPrete();
        ok[3] = MicroPret();
        if (!(ok[0] && ok[1] && ok[2] && ok[3]))
        {
            MettreAJourVerification(ok, true);
            AfficherEchecVerification(ok);
            attenteEnregistrement = false;
            coroutineVerification = null;
            Debug.LogWarning("[VERIF] Perte juste avant le départ : 3D=" + ok[0] + " intervieweurs=" + ok[1]
                + " webcam=" + ok[2] + " micro=" + ok[3]);
            yield break;
        }

        // Le panneau disparaît, puis TOUT démarre en même temps
        CacherVerification();
        coroutineVerification = null;

        Debug.Log("[VERIF] Début de l'enregistrement + chrono + questions.");
        tempsEcoule = 0f;
        minuteurEnCours = true;
        MettreAJourMinuteur();
        attenteEnregistrement = false;
        DemarrerEnregistrementVideo();

        // Les questions : affichées, lues par un intervieweur, puis les déclencheurs
        EntrevueQuestions questions = GetComponent<EntrevueQuestions>();
        if (questions == null)
            questions = gameObject.AddComponent<EntrevueQuestions>();
        questions.Demarrer(TableauBordController.DevoirSelectionne);
    }

    // La caméra 3D de la salle d'entrevue filme bien dans le cadre
    private bool Camera3DPrete()
    {
        IntegrationScene3D scene3D = GetComponent<IntegrationScene3D>();
        if (scene3D == null)
            return true; // pas de vue 3D sur cet écran : rien à vérifier

        Camera cam = scene3D.CameraAffichee;
        return cam != null && cam.isActiveAndEnabled && cam.targetTexture != null;
    }

    // Au moins un intervieweur actif est dans le champ de la caméra affichée
    private bool IntervieweursVisibles()
    {
        IntegrationScene3D scene3D = GetComponent<IntegrationScene3D>();
        Camera cam = scene3D != null ? scene3D.CameraAffichee : null;
        if (cam == null)
            return false;

        Plane[] plans = GeometryUtility.CalculateFrustumPlanes(cam);
        foreach (GameObject intervieweur in IntegrationScene3D.IntervieweursPresents())
        {
            if (!intervieweur.activeInHierarchy) continue;

            foreach (Renderer rendu in intervieweur.GetComponentsInChildren<Renderer>())
            {
                if (rendu.enabled && GeometryUtility.TestPlanesAABB(plans, rendu.bounds))
                    return true;
            }
        }
        return false;
    }

    // La webcam envoie de vraies images
    private bool WebcamPrete()
    {
        return webcam != null && webcam.isPlaying && webcam.width > 16;
    }

    // Le micro enregistre
    private bool MicroPret()
    {
        return micClip != null && !string.IsNullOrEmpty(micDevice) && Microphone.IsRecording(micDevice);
    }

    private void AfficherVerification()
    {
        if (panneauVerification == null)
            CreerVerification();

        titreVerification.text = "Getting ready...";
        messageVerification.text = "Checking that everything is ready before the recording starts.";
        boutonsVerification.Clear();
        boutonsVerification.style.display = DisplayStyle.None;
        panneauVerification.style.display = DisplayStyle.Flex;
        panneauVerification.BringToFront();
    }

    private void CacherVerification()
    {
        if (panneauVerification != null)
            panneauVerification.style.display = DisplayStyle.None;
    }

    // Fenêtre créée par le code (pas besoin de toucher au UXML)
    private void CreerVerification()
    {
        panneauVerification = new VisualElement();
        panneauVerification.name = "PanneauVerification";
        panneauVerification.style.position = Position.Absolute;
        panneauVerification.style.left = 0;
        panneauVerification.style.top = 0;
        panneauVerification.style.right = 0;
        panneauVerification.style.bottom = 0;
        panneauVerification.style.backgroundColor = new Color(0f, 0f, 0f, 0.55f);
        panneauVerification.style.alignItems = Align.Center;
        panneauVerification.style.justifyContent = Justify.Center;

        var carte = new VisualElement();
        carte.style.backgroundColor = Color.white;
        carte.style.width = 460;
        carte.style.maxWidth = Length.Percent(90);
        carte.style.paddingTop = 24;
        carte.style.paddingBottom = 20;
        carte.style.paddingLeft = 24;
        carte.style.paddingRight = 24;
        Arrondir(carte, 14);

        titreVerification = new Label("Getting ready...");
        titreVerification.style.fontSize = 20;
        titreVerification.style.unityFontStyleAndWeight = FontStyle.Bold;
        titreVerification.style.color = marine;
        titreVerification.style.marginBottom = 10;
        carte.Add(titreVerification);

        lignesVerification = new Label[nomsVerification.Length];
        for (int i = 0; i < nomsVerification.Length; i++)
        {
            lignesVerification[i] = new Label(nomsVerification[i]);
            lignesVerification[i].style.fontSize = 15;
            lignesVerification[i].style.marginTop = 6;
            carte.Add(lignesVerification[i]);
        }

        messageVerification = new Label("");
        messageVerification.style.fontSize = 14;
        messageVerification.style.color = new Color(0.25f, 0.25f, 0.30f);
        messageVerification.style.whiteSpace = WhiteSpace.Normal;
        messageVerification.style.marginTop = 14;
        carte.Add(messageVerification);

        boutonsVerification = new VisualElement();
        boutonsVerification.style.flexDirection = FlexDirection.Row;
        boutonsVerification.style.justifyContent = Justify.FlexEnd;
        boutonsVerification.style.flexWrap = Wrap.Wrap;
        boutonsVerification.style.marginTop = 12;
        carte.Add(boutonsVerification);

        panneauVerification.Add(carte);
        racine.Add(panneauVerification);
    }

    private void MettreAJourVerification(bool[] ok, bool termine)
    {
        if (lignesVerification == null) return;

        for (int i = 0; i < lignesVerification.Length && i < ok.Length; i++)
        {
            string etat = ok[i] ? "OK" : (termine ? "FAILED" : "checking...");
            lignesVerification[i].text = "[" + etat + "]  " + nomsVerification[i];
            lignesVerification[i].style.color = ok[i] ? vert : (termine ? rouge : gris);
        }
    }

    private void AfficherEchecVerification(bool[] ok)
    {
        titreVerification.text = "Something is not ready";

        string raisons = "";
        if (!ok[0]) raisons += "- The 3D interview room is not displayed.\n";
        if (!ok[1]) raisons += "- No interviewer is visible in the room.\n";
        if (!ok[2]) raisons += "- The webcam is off, missing, or used by another app (Teams, Zoom, browser).\n";
        if (!ok[3]) raisons += "- No microphone is working.\n";
        messageVerification.text = raisons + "The recording has not started.";

        boutonsVerification.Clear();
        boutonsVerification.style.display = DisplayStyle.Flex;
        AjouterBoutonPopup(boutonsVerification, "Back to waiting room", gris, RetourAttente);
        AjouterBoutonPopup(boutonsVerification, "Retry", vert, Reessayer);
    }

    // Relance ce qui n'est pas prêt, puis refait la vérification
    private void Reessayer()
    {
        if (!WebcamPrete())
            DemarrerWebcam();
        if (!MicroPret())
            DemarrerMicro();

        IntegrationScene3D scene3D = GetComponent<IntegrationScene3D>();
        if (scene3D != null && (!Camera3DPrete() || !IntervieweursVisibles()))
            scene3D.NouveauTirage();   // nouvelle salle + intervieweurs

        if (coroutineVerification != null)
            StopCoroutine(coroutineVerification);
        coroutineVerification = StartCoroutine(VerifierPuisDemarrer());
    }

    private void RetourAttente()
    {
        CacherVerification();
        ArreterMinuteur();
        if (RetourSalleAttente != null)
            RetourSalleAttente();
    }

    // Attend que la caméra soit prête (1-2 secondes parfois), puis lance la vidéo
    private IEnumerator DemarrerEnregistrementAuto()
    {
        attenteEnregistrement = true;

        float attente = 0f;
        while (webcam != null && (!webcam.isPlaying || webcam.width < 64) && attente < 5f)
        {
            attente += Time.unscaledDeltaTime;
            yield return null;
        }

        attenteEnregistrement = false;
        coroutineAuto = null;

        // Pas de caméra, ou l'étudiant a déjà quitté : pas de vidéo
        if (webcam == null || !minuteurEnCours)
            yield break;

        DemarrerEnregistrementVideo();
    }

    // Appelée par NavigationEtudiant quand on quitte l'entrevue.
    public void ArreterMinuteur()
    {
        bool entrevueEtaitEnCours = minuteurEnCours;
        minuteurEnCours = false;

        if (coroutineAuto != null)
        {
            StopCoroutine(coroutineAuto);
            coroutineAuto = null;
        }
        if (coroutineVerification != null)
        {
            StopCoroutine(coroutineVerification);
            coroutineVerification = null;
        }
        CacherVerification();
        attenteEnregistrement = false;

        EntrevueQuestions questions = GetComponent<EntrevueQuestions>();
        if (questions != null)
            questions.Arreter();

        // Si on quitte en plein enregistrement, on sauvegarde quand même la vidéo
        if (enregistreur != null && enregistreur.EtatActuel == EnregistreurVideo.Statut.EnCours)
            enregistreur.Arreter();

        // On garde une trace de cette tentative dans la base (page History)
        if (entrevueEtaitEnCours)
            EnregistrerTentative();

        ArreterCaptures();
        FermerPopup();
    }

    // Appelée quand l'étudiant clique sur "Quit interview".
    // On vérifie d'abord que sa vidéo est exportée, puis on appelle "quitter".
    public void DemanderQuitter(System.Action quitter)
    {
        VisualElement rangee;

        EnregistreurVideo.Statut etat = EnregistreurVideo.Statut.Erreur;
        if (enregistreur != null)
            etat = enregistreur.EtatActuel;

        if (enregistreur != null && etat == EnregistreurVideo.Statut.EnCours)
        {
            rangee = OuvrirPopup("Recording in progress",
                "The video is still being recorded. Stop it and export it before leaving?");
            AjouterBoutonPopup(rangee, "Continue interview", gris, null);
            AjouterBoutonPopup(rangee, "Stop and export", vert, () =>
            {
                exportApresSauvegarde = true;
                enregistreur.Arreter();
            });
        }
        else if (enregistreur != null && etat == EnregistreurVideo.Statut.Sauvegarde)
        {
            rangee = OuvrirPopup("Saving video",
                "Your video is being saved. Please wait a few seconds: the export page will open.");
            AjouterBoutonPopup(rangee, "OK", marine, null);
            exportApresSauvegarde = true;
        }
        else if (enregistreur != null && etat == EnregistreurVideo.Statut.Termine && !videoExportee)
        {
            rangee = OuvrirPopup("Video not exported",
                "You have not exported your video yet. Do you want to export it now?");
            AjouterBoutonPopup(rangee, "Leave without exporting", rouge, quitter);
            AjouterBoutonPopup(rangee, "Go to export", vert, OuvrirPageExport);
        }
        else if (enregistreur != null && etat == EnregistreurVideo.Statut.Termine)
        {
            rangee = OuvrirPopup("Leave the interview?",
                "Your video is exported. Do you want to leave the interview?");
            AjouterBoutonPopup(rangee, "Stay", gris, null);
            AjouterBoutonPopup(rangee, "Leave", vert, quitter);
        }
        else
        {
            rangee = OuvrirPopup("Video not recorded",
                "The video was not recorded. If you leave now, you will not have a video of your interview.");
            AjouterBoutonPopup(rangee, "Stay", gris, null);
            AjouterBoutonPopup(rangee, "Leave without video", rouge, quitter);
        }
    }

    // ---------------- Tentative (historique) ----------------

    // On garde les infos de la tentative (date, heure, durée) pour la page History
    private void EnregistrerTentative()
    {
        if (!SessionEtudiant.EstConnecte) return;

        if (tentativeService == null)
            tentativeService = new TentativeService();

        // Quel questionnaire était affiché dans la salle d'attente ?
        int idQuestionnaire = 1;
        SalleAttenteControler salle = FindFirstObjectByType<SalleAttenteControler>();
        if (salle != null)
            idQuestionnaire = salle.idQuestionnaire;

        // Nom affiché dans History : le nom du fichier du devoir importé
        DevoirImporte devoir = TableauBordController.DevoirSelectionne;
        string nomDevoir = devoir != null ? devoir.NomDevoir : null;

        // Mots-clés détectés pendant cette entrevue (résumé envoyé à l'enseignant, sans la vidéo)
        int nbMotsCles = 0;
        int pointsMotsCles = 0;
        EntrevueQuestions questions = GetComponent<EntrevueQuestions>();
        if (questions != null)
        {
            foreach (S_TriggerLog mot in questions.DeclencheursDetectes)
            {
                if (mot == null) continue;
                nbMotsCles++;
                pointsMotsCles += mot.Points;
            }
        }

        IdTentativeActuelle = tentativeService.Enregistrer(SessionEtudiant.Id, idQuestionnaire, Mathf.RoundToInt(tempsEcoule), "",
            nomDevoir, nbMotsCles, pointsMotsCles);
    }

    // ---------------- Webcam et micro ----------------

    private void DemarrerWebcam()
    {
        zoneWebcam = racine.Q<VisualElement>("ZoneWebcam");
        Label texte = racine.Q<Label>("WebcamTexte");

        if (WebCamTexture.devices.Length == 0)
            return; // aucune caméra

        // On ne crée la webcam qu'UNE SEULE fois, puis on la réutilise.
        // (Recréer une webcam alors que l'ancienne tourne encore fait planter
        //  l'affichage, car une seule peut utiliser la caméra à la fois.)
        if (webcam == null)
        {
            webcam = new WebCamTexture(WebCamTexture.devices[0].name, largeurVideo, hauteurVideo, 30);
            webcamRT = new RenderTexture(320, 240, 0);
        }

        if (!webcam.isPlaying)
            webcam.Play();

        if (zoneWebcam != null)
            zoneWebcam.style.backgroundImage = Background.FromRenderTexture(webcamRT);

        if (texte != null)
            texte.style.display = DisplayStyle.None;
    }

    private void DemarrerMicro()
    {
        if (Microphone.devices.Length == 0)
            return; // aucun micro

        micDevice = Microphone.devices[0];

        // On repart toujours de zéro
        if (Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);

        // Tampon de 10 secondes qui tourne en boucle : sert au niveau micro
        // et à l'enregistrement (EnregistreurVideo le vide en continu).
        micClip = Microphone.Start(micDevice, true, 10, 44100);
    }

    // Met l'écouteur du jeu en mode "copie du son" (pour entendre le recruteur dans la vidéo)
    private void PreparerAudioJeu()
    {
        if (audioJeu != null) return;

        AudioListener ecouteur = FindFirstObjectByType<AudioListener>();
        if (ecouteur == null) return;

        audioJeu = ecouteur.GetComponent<CaptureAudioJeu>();
        if (audioJeu == null)
            audioJeu = ecouteur.gameObject.AddComponent<CaptureAudioJeu>();
    }

    private void ArreterCaptures()
    {
        if (audioJeu != null)
            audioJeu.Arreter();

        if (webcam != null && webcam.isPlaying)
            webcam.Stop();

        if (micDevice != null && Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);
        micClip = null;
    }

    // ---------------- Bouton "Enregistrer la vidéo" ----------------

    // Ajoute le bouton juste au-dessus du bouton Quitter (créé par le code, pas besoin de toucher au UXML)
    private void CreerBoutonEnregistrer()
    {
        Button quitter = racine.Q<Button>("BoutonQuitter");
        if (quitter == null || quitter.parent == null) return;

        boutonEnregistrer = racine.Q<Button>("BoutonEnregistrerVideo");
        if (boutonEnregistrer != null) return; // déjà créé

        boutonEnregistrer = new Button(BoutonEnregistrerClique);
        boutonEnregistrer.name = "BoutonEnregistrerVideo";

        // Même allure que le bouton Quitter
        foreach (string classe in quitter.GetClasses())
            boutonEnregistrer.AddToClassList(classe);

        boutonEnregistrer.text = "Starting recording...";
        boutonEnregistrer.style.marginBottom = 8;
        boutonEnregistrer.style.color = Color.white;
        ColorerBouton(rouge);

        quitter.parent.Insert(quitter.parent.IndexOf(quitter), boutonEnregistrer);
    }

    private void BoutonEnregistrerClique()
    {
        if (enregistreur == null)
            return; // la vidéo démarre toute seule avec l'entrevue

        switch (enregistreur.EtatActuel)
        {
            case EnregistreurVideo.Statut.EnCours:
                exportApresSauvegarde = true;    // "Stop & save video" : l'export sera proposé quand la vidéo sera prête
                enregistreur.Arreter();
                break;
            case EnregistreurVideo.Statut.Termine:
                OuvrirPageExport();              // "Go to export"
                break;
            case EnregistreurVideo.Statut.Erreur:
                DemarrerEnregistrementVideo();   // "Retry recording"
                break;
        }
    }

    // Quand la vidéo est prête après un clic sur "Stop", on ouvre tout de suite la page Export
    private void VerifierExportAuto()
    {
        if (!exportApresSauvegarde || enregistreur == null) return;

        if (enregistreur.EtatActuel == EnregistreurVideo.Statut.Termine)
        {
            exportApresSauvegarde = false;
            OuvrirPageExport();
        }
        else if (enregistreur.EtatActuel == EnregistreurVideo.Statut.Erreur)
        {
            exportApresSauvegarde = false;
        }
    }

    // Ouvre la page Export du jeu (branchée par NavigationEtudiant).
    // Si elle n'existe pas, on garde l'ancienne fenêtre "Enregistrer sous".
    private void OuvrirPageExport()
    {
        FermerPopup();

        if (DemandeExport != null)
            DemandeExport();
        else
            ExporterVideo();
    }

    // Fenêtre "Enregistrer sous" : l'étudiant choisit où mettre sa vidéo (et son nom)
    private void ExporterVideo()
    {
        string chemin = CheminVideo;
        if (chemin == "" || !File.Exists(chemin)) return;

        string depart = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyVideos);
        if (string.IsNullOrEmpty(depart) || !Directory.Exists(depart))
            depart = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);

        string nomParDefaut = Path.GetFileNameWithoutExtension(chemin);
        string choix = SFB.StandaloneFileBrowser.SaveFilePanel("Export your interview video", depart, nomParDefaut, "mp4");

        if (string.IsNullOrEmpty(choix))
            return; // l'étudiant a annulé : il pourra recliquer sur "Export video"

        if (!choix.EndsWith(".mp4", System.StringComparison.OrdinalIgnoreCase))
            choix += ".mp4";

        try
        {
            if (Path.GetFullPath(choix) != Path.GetFullPath(chemin))
                File.Copy(chemin, choix, true);
            videoExportee = true;

            VisualElement rangee = OuvrirPopup("Video exported", "Your video was saved here:\n" + choix);
            AjouterBoutonPopup(rangee, "Show in folder", gris, () => MontrerDansDossier(choix));
            AjouterBoutonPopup(rangee, "OK", vert, null);
        }
        catch (System.Exception e)
        {
            VisualElement rangee = OuvrirPopup("Export failed",
                "The video could not be copied there (" + e.Message + "). Choose another folder.");
            AjouterBoutonPopup(rangee, "Try again", marine, ExporterVideo);
            AjouterBoutonPopup(rangee, "Cancel", gris, null);
        }
    }

    // Ouvre le dossier avec le fichier sélectionné
    private void MontrerDansDossier(string chemin)
    {
        if (!File.Exists(chemin)) return;

        try
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                case RuntimePlatform.WindowsPlayer:
                    System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + chemin.Replace('/', '\\') + "\"");
                    break;
                case RuntimePlatform.OSXEditor:
                case RuntimePlatform.OSXPlayer:
                    System.Diagnostics.Process.Start("open", "-R \"" + chemin + "\"");
                    break;
                default:
                    Application.OpenURL("file:///" + Path.GetDirectoryName(chemin).Replace('\\', '/'));
                    break;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Enregistrement] Impossible d'ouvrir le dossier : " + e.Message);
        }
    }

    private void DemarrerEnregistrementVideo()
    {
        if (webcam == null || !webcam.isPlaying)
        {
            VisualElement rangee = OuvrirPopup("Camera not found",
                "No camera is available: the video cannot be recorded.");
            AjouterBoutonPopup(rangee, "OK", marine, null);
            return;
        }

        // Nom du fichier : Prenom-Nom_date  (pour ne pas confondre les vidéos des étudiants)
        string nomEtudiant = TentativeService.NettoyerNom(SessionEtudiant.Prenom + "-" + SessionEtudiant.Nom).Replace(' ', '_');
        string horodatage = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
        if (nomEtudiant != "" && nomEtudiant != "-")
            horodatage = nomEtudiant + "_" + horodatage;
        string dossier = Path.Combine(Application.persistentDataPath, "Enregistrements");

        bool micOk = micClip != null && micDevice != null && Microphone.IsRecording(micDevice);

        enregistreur = new EnregistreurVideo(webcam, micOk ? micClip : null, micDevice, audioJeu,
            TrouverFFmpeg(), dossier, horodatage, imagesParSeconde, inverserImageEcran);
        erreurAffichee = false;

        // S'il y a un problème, l'état passe à "Erreur" et Update() affiche la fenêtre
        if (enregistreur.Demarrer())
            StartCoroutine(BoucleCaptureEcran(enregistreur));
    }

    // À la fin de chaque image, on demande à l'enregistreur de copier l'écran
    private IEnumerator BoucleCaptureEcran(EnregistreurVideo cet)
    {
        var finDeLImage = new WaitForEndOfFrame();

        while (enregistreur == cet && cet.EtatActuel == EnregistreurVideo.Statut.EnCours)
        {
            yield return finDeLImage;

            if (enregistreur == cet && cet.EtatActuel == EnregistreurVideo.Statut.EnCours)
                cet.CapturerEcran();
        }
    }

    private string TrouverFFmpeg()
    {
        string dossier = Path.Combine(Application.streamingAssetsPath, "ffmpeg");

        switch (Application.platform)
        {
            case RuntimePlatform.WindowsEditor:
            case RuntimePlatform.WindowsPlayer:
                return Path.Combine(dossier, "win", "ffmpeg.exe");
            case RuntimePlatform.OSXEditor:
            case RuntimePlatform.OSXPlayer:
                return Path.Combine(dossier, "mac", "ffmpeg");
            default:
                return Path.Combine(dossier, "linux", "ffmpeg");
        }
    }

    // Change le texte et la couleur du bouton selon l'état de l'enregistrement
    private void MettreAJourBoutonEnregistrer()
    {
        if (boutonEnregistrer == null) return;

        string texte = "Starting recording...";
        Color couleur = gris;
        bool actif = false;

        if (enregistreur == null)
        {
            if (!attenteEnregistrement && webcam == null)
                texte = "No camera: no video";
        }
        else
        {
            switch (enregistreur.EtatActuel)
            {
                case EnregistreurVideo.Statut.EnCours:
                    {
                        int s = Mathf.FloorToInt(enregistreur.Duree);
                        texte = "Stop & export  (" + (s / 60).ToString("00") + ":" + (s % 60).ToString("00") + ")";
                        actif = true;
                        // le bouton clignote pour montrer qu'on enregistre
                        couleur = Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0 ? rouge : rougeFonce;
                        break;
                    }
                case EnregistreurVideo.Statut.Sauvegarde:
                    texte = "Saving video...";
                    couleur = gris;
                    break;
                case EnregistreurVideo.Statut.Termine:
                    texte = "Go to export";
                    couleur = vert;
                    actif = true;
                    break;
                case EnregistreurVideo.Statut.Erreur:
                    texte = "Retry recording";
                    couleur = rouge;
                    actif = true;
                    break;
            }

            // Problème pendant l'enregistrement : on prévient une seule fois
            if (enregistreur.EtatActuel == EnregistreurVideo.Statut.Erreur && !erreurAffichee)
            {
                erreurAffichee = true;
                VisualElement rangee = OuvrirPopup("Video problem", enregistreur.MessageErreur);
                AjouterBoutonPopup(rangee, "OK", marine, null);
            }
        }

        if (texte != dernierTexteBouton)
        {
            boutonEnregistrer.text = texte;
            dernierTexteBouton = texte;
        }
        if (couleur != dernierCouleurBouton)
        {
            ColorerBouton(couleur);
            dernierCouleurBouton = couleur;
        }
        boutonEnregistrer.SetEnabled(actif);
    }

    private void ColorerBouton(Color couleur)
    {
        boutonEnregistrer.style.backgroundColor = couleur;
        boutonEnregistrer.style.borderTopColor = couleur;
        boutonEnregistrer.style.borderBottomColor = couleur;
        boutonEnregistrer.style.borderLeftColor = couleur;
        boutonEnregistrer.style.borderRightColor = couleur;
    }

    // ---------------- Fenêtre de confirmation (pop up) ----------------

    private void CreerPopup()
    {
        popup = new VisualElement();
        popup.name = "PopupEntrevue";
        popup.style.position = Position.Absolute;
        popup.style.left = 0;
        popup.style.top = 0;
        popup.style.right = 0;
        popup.style.bottom = 0;
        popup.style.backgroundColor = new Color(0f, 0f, 0f, 0.6f);
        popup.style.alignItems = Align.Center;
        popup.style.justifyContent = Justify.Center;
        popup.style.display = DisplayStyle.None;
        racine.Add(popup);
    }

    // Ouvre la fenêtre avec un titre et un message. Retourne la rangée où ajouter les boutons.
    private VisualElement OuvrirPopup(string titre, string message)
    {
        if (popup == null)
            CreerPopup();
        popup.Clear();

        var carte = new VisualElement();
        carte.style.backgroundColor = Color.white;
        carte.style.width = 440;
        carte.style.maxWidth = Length.Percent(90);
        carte.style.paddingTop = 24;
        carte.style.paddingBottom = 20;
        carte.style.paddingLeft = 24;
        carte.style.paddingRight = 24;
        Arrondir(carte, 14);

        var labelTitre = new Label(titre);
        labelTitre.style.fontSize = 20;
        labelTitre.style.unityFontStyleAndWeight = FontStyle.Bold;
        labelTitre.style.color = marine;
        labelTitre.style.whiteSpace = WhiteSpace.Normal;
        labelTitre.style.marginBottom = 10;

        var labelMessage = new Label(message);
        labelMessage.style.fontSize = 15;
        labelMessage.style.color = new Color(0.25f, 0.25f, 0.30f);
        labelMessage.style.whiteSpace = WhiteSpace.Normal;
        labelMessage.style.marginBottom = 18;

        var rangee = new VisualElement();
        rangee.style.flexDirection = FlexDirection.Row;
        rangee.style.justifyContent = Justify.FlexEnd;
        rangee.style.flexWrap = Wrap.Wrap;

        carte.Add(labelTitre);
        carte.Add(labelMessage);
        carte.Add(rangee);
        popup.Add(carte);

        popup.style.display = DisplayStyle.Flex;
        popup.BringToFront();
        return rangee;
    }

    private void AjouterBoutonPopup(VisualElement rangee, string texte, Color couleur, System.Action action)
    {
        var bouton = new Button(() =>
        {
            FermerPopup();
            if (action != null)
                action();
        });

        bouton.text = texte;
        bouton.style.backgroundColor = couleur;
        bouton.style.color = Color.white;
        bouton.style.fontSize = 15;
        bouton.style.marginLeft = 8;
        bouton.style.marginTop = 6;
        bouton.style.paddingTop = 10;
        bouton.style.paddingBottom = 10;
        bouton.style.paddingLeft = 16;
        bouton.style.paddingRight = 16;
        bouton.style.borderTopWidth = 0;
        bouton.style.borderBottomWidth = 0;
        bouton.style.borderLeftWidth = 0;
        bouton.style.borderRightWidth = 0;
        Arrondir(bouton, 8);

        rangee.Add(bouton);
    }

    private void FermerPopup()
    {
        if (popup != null)
            popup.style.display = DisplayStyle.None;
    }

    private void Arrondir(VisualElement element, float rayon)
    {
        element.style.borderTopLeftRadius = rayon;
        element.style.borderTopRightRadius = rayon;
        element.style.borderBottomLeftRadius = rayon;
        element.style.borderBottomRightRadius = rayon;
    }

    // ---------------- Mise à jour à chaque image ----------------

    private void Update()
    {
        // Webcam : on copie l'image de la caméra dans la texture affichée
        if (webcam != null && webcam.isPlaying && webcamRT != null)
            Graphics.Blit(webcam, webcamRT);

        // Enregistrement de la vidéo
        if (enregistreur != null)
            enregistreur.MettreAJour();
        MettreAJourBoutonEnregistrer();
        VerifierExportAuto();

        // Micro : on calcule le volume et on allume les barres
        if (micClip != null && barresMicro != null)
        {
            float volume = VolumeMicro();

            for (int i = 0; i < barresMicro.Length; i++)
            {
                if (barresMicro[i] == null) continue;

                float seuil = (i + 1) / 5f;
                float hauteur = volume > seuil ? 20f : 6f;
                barresMicro[i].style.height = hauteur;
            }
        }

        // Minuteur global
        if (minuteurEnCours)
        {
            tempsEcoule += Time.deltaTime;
            MettreAJourMinuteur();
        }
    }

    // La scène 3D peut bloquer la souris au centre de l'écran (contrôleur à la 1re personne).
    // Pendant l'entrevue, on la libère pour que les boutons soient cliquables.
    private void LateUpdate()
    {
        if (!minuteurEnCours && coroutineVerification == null && !VerificationVisible()) return;

        if (UnityEngine.Cursor.lockState != CursorLockMode.None)
            UnityEngine.Cursor.lockState = CursorLockMode.None;
        if (!UnityEngine.Cursor.visible)
            UnityEngine.Cursor.visible = true;
    }

    private bool VerificationVisible()
    {
        return panneauVerification != null && panneauVerification.style.display.value == DisplayStyle.Flex;
    }

    private void MettreAJourMinuteur()
    {
        if (labelTimer == null) return;

        int minutes = Mathf.FloorToInt(tempsEcoule / 60f);
        int secondes = Mathf.FloorToInt(tempsEcoule % 60f);
        labelTimer.text = $"{minutes:00}:{secondes:00}";
    }

    private float VolumeMicro()
    {
        int position = Microphone.GetPosition(micDevice) - 128;
        if (position < 0 || position + 128 > micClip.samples) return 0f;

        float[] echantillons = new float[128];
        micClip.GetData(echantillons, position);

        float somme = 0f;
        foreach (float e in echantillons)
            somme += e * e;

        return Mathf.Sqrt(somme / echantillons.Length) * 10f;
    }

    private void OnDisable()
    {
        ArreterCaptures();
    }
}
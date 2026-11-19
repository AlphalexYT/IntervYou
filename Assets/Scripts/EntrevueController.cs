using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

// Gère l'ENVIRONNEMENT de l'entrevue (la partie de Salim) :
// - affiche la vraie webcam de l'étudiant
// - fait réagir le niveau micro au vrai volume du son
// - gère le minuteur global de l'entrevue
// - enregistre la vidéo automatiquement quand l'entrevue commence (après la scène d'entrée)
// - voyant d'enregistrement ("● Recording 01:23"), cliquable seulement pour relancer après une erreur
// - bouton "End interview" : confirmation, puis carte de fin (envoyer, recommencer, tableau de bord)
// À attacher à l'objet EcranEntrevue.
//
// ===================== GUIDE POUR MODIFIER CE FICHIER =====================
// DÉROULEMENT D'UNE ENTREVUE (ordre réel des appels)
//  1. NavigationEtudiant affiche l'écran d'entrevue et appelle Demarrer().
//  2. Demarrer() : remet tout à zéro, démarre webcam + micro, puis lance VerifierPuisDemarrer().
//  3. VerifierPuisDemarrer() (coroutine) : écran "Preparing your interview" avec 4 vérifications
//     (salle 3D affichée, intervieweurs visibles, webcam, micro). Au bout de delaiVerification
//     secondes sans succès : message d'échec + boutons "Back to waiting room" / "Try again".
//  4. Tout est prêt -> ScenarioEntrevue.Entree() (le candidat entre, rien n'est enregistré).
//  5. Dernière vérification silencieuse, puis EN MÊME TEMPS : chronomètre, enregistrement vidéo
//     (DemarrerEnregistrementVideo) et questions (EntrevueQuestions.Demarrer).
//  6. Fin normale : EntrevueQuestions lit la conclusion, ScenarioEntrevue fait la sortie, puis
//     FinNaturelle() affiche la carte de fin. Fin demandée : bouton "End interview" -> DemanderFin().
//  7. Carte de fin : "Send to my teacher" (page Export), "Try again" (Recommencer : nouvelle salle,
//     même devoir) ou "Back to dashboard". Une vidéo non envoyée est supprimée du PC ; la tentative
//     reste dans l'historique (EnregistrerTentative, appelée par ArreterMinuteur).
//
// QUI APPELLE CE SCRIPT (branchements faits par NavigationEtudiant)
//  - Demarrer(), ArreterMinuteur() ; le bouton "BoutonQuitter" (renommé "End interview") -> DemanderFin.
//  - Les actions RetourTableauBord, DemandeExport, RetourSalleAttente pointent vers la navigation.
//  - ExportController lit CheminVideo, DureeSecondes, IdTentativeActuelle et appelle MarquerExportee().
//  - IntervieweurAnime lit MicClip / MicDevice (écoute active des intervieweurs).
//
// POUR CHANGER LE COMPORTEMENT
//  - Qualité vidéo : largeurVideo, hauteurVideo, imagesParSeconde (inspecteur de EcranEntrevue).
//  - Temps maximal de préparation : delaiVerification (secondes).
//  - Textes affichés à l'étudiant : directement dans les chaînes en anglais de ce fichier.
//  - Toute l'interface ajoutée ici (écran de préparation, carte de fin, fenêtres) est créée par le code :
//    pas besoin de toucher au UXML ; couleurs : rouge, vert, gris, marine en haut de la classe.
//
// PIÈGES
//  - Une seule WebCamTexture est créée et réutilisée : en recréer une pendant que l'autre tourne bloque
//    la caméra (voir DemarrerWebcam).
//  - La vidéo est assemblée par ffmpeg en arrière-plan (EnregistreurVideo) : après "Stop", elle passe
//    par l'état "Sauvegarde" avant "Termine". Ne jamais supprimer ou exporter le fichier avant "Termine".
//  - Les fichiers vidéo sont dans persistentDataPath/Enregistrements (LocalLow sous Windows).
// ==========================================================================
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
        { "Setting up the interview room", "Interviewers taking their seats", "Camera", "Microphone" };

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

    // L'écran d'entrevue devient actif : on prépare l'interface dès que UI Toolkit est prêt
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

    // Retrouve les éléments du UXML (barres du micro "Barre1".."Barre5", minuteur "Timer") et crée le voyant d'enregistrement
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

        // Une vidéo d'une tentative précédente encore en cours d'assemblage doit quand même être supprimée
        if (supprimerVideoQuandPrete && enregistreur != null)
            enregistreurASupprimer = enregistreur;
        supprimerVideoQuandPrete = false;

        enregistreur = null; // nouvelle entrevue = nouvel enregistrement
        erreurAffichee = false;
        exportApresSauvegarde = false;
        videoExportee = false;
        videoSupprimee = false;
        IdTentativeActuelle = 0;
        CacherCarteFin();

        // Après la sortie de la salle (au revoir), la carte de fin s'affiche
        ScenarioEntrevue scenario = GetComponent<ScenarioEntrevue>();
        if (scenario == null)
            scenario = gameObject.AddComponent<ScenarioEntrevue>();
        scenario.ApresSortie = FinNaturelle;

        // Bouton "Quit interview" devient "End interview" (NavigationEtudiant le branche sur DemanderFin)
        Button quitter = racine.Q<Button>("BoutonQuitter");
        if (quitter != null) quitter.text = "End interview";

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
        bool relance3D = false;
        while (true)
        {
            ok[0] = Camera3DPrete();
            ok[1] = IntervieweursVisibles();
            ok[2] = WebcamPrete();
            ok[3] = MicroPret();
            MettreAJourVerification(ok, false);

            if (ok[0] && ok[1] && ok[2] && ok[3])
                break;

            // Si l'étudiant démarre très vite, la salle 3D finit parfois de se charger APRÈS l'affichage
            // de sa caméra (S_Controler éteint alors toutes les caméras) : on réaffiche la salle une fois.
            if (!relance3D && attente > 2f && (!ok[0] || !ok[1]))
            {
                relance3D = true;
                IntegrationScene3D scene3D = GetComponent<IntegrationScene3D>();
                if (scene3D != null)
                {
                    Debug.Log("[VERIF] Salle 3D pas prête après 2 s : on la réaffiche.");
                    scene3D.Demarrer();
                }
            }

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

        // Tout est prêt : on le dit une seconde, puis on entre dans la salle
        MettreAJourVerification(ok, false);
        titreVerification.text = "Everything is ready";
        messageVerification.text = "Entering the interview room...";
        float pause = 0.9f;
        while (pause > 0f) { pause -= Time.unscaledDeltaTime; yield return null; }

        // Entrée du candidat dans la salle (rien n'est enregistré) : il marche jusqu'à sa chaise,
        // les intervieweurs se lèvent, l'accueillent, puis tout le monde s'assoit (ScenarioEntrevue).
        // Plus de liste de vérification après la scène : l'entrevue enchaîne directement.
        CacherVerification();
        ScenarioEntrevue scenario = GetComponent<ScenarioEntrevue>();
        if (scenario == null)
            scenario = gameObject.AddComponent<ScenarioEntrevue>();
        yield return scenario.Entree();

        // Dernière vérification silencieuse (webcam débranchée pendant la scène, par exemple)
        ok[0] = Camera3DPrete();
        ok[1] = IntervieweursVisibles();
        ok[2] = WebcamPrete();
        ok[3] = MicroPret();
        if (!(ok[0] && ok[1] && ok[2] && ok[3]))
        {
            AfficherVerification();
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

    // Affiche l'écran "Preparing your interview" (créé la première fois), sans boutons
    private void AfficherVerification()
    {
        if (panneauVerification == null)
            CreerVerification();

        titreVerification.text = "Preparing your interview";
        messageVerification.text = "This takes a few seconds. Nothing is recorded yet.";
        boutonsVerification.Clear();
        boutonsVerification.style.display = DisplayStyle.None;
        panneauVerification.style.display = DisplayStyle.Flex;
        panneauVerification.BringToFront();
    }

    // Cache l'écran de préparation (la salle 3D devient visible)
    private void CacherVerification()
    {
        if (panneauVerification != null)
            panneauVerification.style.display = DisplayStyle.None;
    }

    // Écran de préparation plein cadre (créé par le code, pas besoin de toucher au UXML) :
    // il couvre tout l'écran d'entrevue, la salle n'apparaît qu'avec la scène d'entrée.
    private VisualElement[] pastillesVerification;   // pastille de couleur de chaque vérification
    private VisualElement barreVerification;         // barre de progression (part des vérifications réussies)

    // Construit l'écran : une carte blanche avec un titre, un message, une ligne par vérification
    // (nomsVerification), une barre de progression et une rangée de boutons (cachée au départ).
    private void CreerVerification()
    {
        panneauVerification = new VisualElement();
        panneauVerification.name = "PanneauVerification";
        panneauVerification.style.position = Position.Absolute;
        panneauVerification.style.left = 0;
        panneauVerification.style.top = 0;
        panneauVerification.style.right = 0;
        panneauVerification.style.bottom = 0;
        panneauVerification.style.backgroundColor = new Color(0.06f, 0.10f, 0.18f, 1f);
        panneauVerification.style.alignItems = Align.Center;
        panneauVerification.style.justifyContent = Justify.Center;

        var carte = new VisualElement();
        carte.style.backgroundColor = Color.white;
        carte.style.width = 520;
        carte.style.maxWidth = Length.Percent(90);
        carte.style.paddingTop = 26;
        carte.style.paddingBottom = 22;
        carte.style.paddingLeft = 28;
        carte.style.paddingRight = 28;
        Arrondir(carte, 16);

        titreVerification = new Label("Preparing your interview");
        titreVerification.style.fontSize = 24;
        titreVerification.style.unityFontStyleAndWeight = FontStyle.Bold;
        titreVerification.style.color = marine;
        carte.Add(titreVerification);

        messageVerification = new Label("");
        messageVerification.style.fontSize = 15;
        messageVerification.style.color = new Color(0.25f, 0.27f, 0.33f);
        messageVerification.style.whiteSpace = WhiteSpace.Normal;
        messageVerification.style.marginTop = 4;
        messageVerification.style.marginBottom = 14;
        carte.Add(messageVerification);

        lignesVerification = new Label[nomsVerification.Length];
        pastillesVerification = new VisualElement[nomsVerification.Length];
        for (int i = 0; i < nomsVerification.Length; i++)
        {
            var ligne = new VisualElement();
            ligne.style.flexDirection = FlexDirection.Row;
            ligne.style.alignItems = Align.Center;
            ligne.style.paddingTop = 9;
            ligne.style.paddingBottom = 9;
            ligne.style.borderTopWidth = 1;
            ligne.style.borderTopColor = new Color(0.88f, 0.91f, 0.94f);

            pastillesVerification[i] = new VisualElement();
            pastillesVerification[i].style.width = 18;
            pastillesVerification[i].style.height = 18;
            pastillesVerification[i].style.marginRight = 12;
            pastillesVerification[i].style.flexShrink = 0;
            Arrondir(pastillesVerification[i], 9);

            lignesVerification[i] = new Label(nomsVerification[i]);
            lignesVerification[i].style.fontSize = 16;
            lignesVerification[i].style.whiteSpace = WhiteSpace.Normal;
            lignesVerification[i].style.flexShrink = 1;

            ligne.Add(pastillesVerification[i]);
            ligne.Add(lignesVerification[i]);
            carte.Add(ligne);
        }

        var fond = new VisualElement();
        fond.style.height = 8;
        fond.style.marginTop = 16;
        fond.style.backgroundColor = new Color(0.90f, 0.92f, 0.95f);
        Arrondir(fond, 4);
        barreVerification = new VisualElement();
        barreVerification.style.height = 8;
        barreVerification.style.width = Length.Percent(0);
        barreVerification.style.backgroundColor = new Color(0.18f, 0.37f, 0.65f);
        Arrondir(barreVerification, 4);
        fond.Add(barreVerification);
        carte.Add(fond);

        boutonsVerification = new VisualElement();
        boutonsVerification.style.flexDirection = FlexDirection.Row;
        boutonsVerification.style.justifyContent = Justify.FlexEnd;
        boutonsVerification.style.flexWrap = Wrap.Wrap;
        boutonsVerification.style.marginTop = 14;
        carte.Add(boutonsVerification);

        panneauVerification.Add(carte);
        racine.Add(panneauVerification);
    }

    // Met à jour chaque ligne : "ready" (vert), "checking..." (pastille qui clignote) ou, si termine = true,
    // "not ready" (rouge). La barre avance selon le nombre de vérifications réussies.
    private void MettreAJourVerification(bool[] ok, bool termine)
    {
        if (lignesVerification == null) return;

        int prets = 0;
        for (int i = 0; i < lignesVerification.Length && i < ok.Length; i++)
        {
            if (ok[i]) prets++;
            string etat = ok[i] ? "ready" : (termine ? "not ready" : "checking...");
            lignesVerification[i].text = nomsVerification[i] + "  -  " + etat;
            lignesVerification[i].style.color = ok[i] ? vert : (termine ? rouge : new Color(0.20f, 0.22f, 0.28f));
            if (pastillesVerification != null && pastillesVerification[i] != null)
                pastillesVerification[i].style.backgroundColor = ok[i] ? vert
                    : termine ? rouge
                    : (Mathf.FloorToInt(Time.unscaledTime * 3f + i) % 2 == 0 ? new Color(0.18f, 0.37f, 0.65f) : new Color(0.78f, 0.82f, 0.88f));
        }
        if (barreVerification != null)
            barreVerification.style.width = Length.Percent(100f * prets / Mathf.Max(1, ok.Length));
    }

    // Échec de la préparation : explique ce qui manque (dans l'ordre des vérifications) et propose
    // "Back to waiting room" ou "Try again". Rien n'a été enregistré à ce stade.
    private void AfficherEchecVerification(bool[] ok)
    {
        titreVerification.text = "Something is not ready";

        string raisons = "";
        if (!ok[0]) raisons += "- The 3D interview room is not displayed.\n";
        if (!ok[1]) raisons += "- No interviewer is visible in the room.\n";
        if (!ok[2]) raisons += "- The webcam is off, missing, or used by another app (Teams, Zoom, browser).\n";
        if (!ok[3]) raisons += "- No microphone is working.\n";
        messageVerification.text = raisons + "Nothing was recorded.";

        boutonsVerification.Clear();
        boutonsVerification.style.display = DisplayStyle.Flex;
        AjouterBoutonPopup(boutonsVerification, "Back to waiting room", gris, RetourAttente);
        AjouterBoutonPopup(boutonsVerification, "Try again", vert, Reessayer);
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

    // Bouton "Back to waiting room" de l'échec : arrête tout et retourne à la salle d'attente
    private void RetourAttente()
    {
        CacherVerification();
        ArreterMinuteur();
        if (RetourSalleAttente != null)
            RetourSalleAttente();
    }

    // Attend que la caméra soit prête (1-2 secondes parfois), puis lance la vidéo.
    // REMARQUE : plus lancée nulle part depuis que l'enregistrement démarre dans VerifierPuisDemarrer()
    // (les vérifications attendent déjà la webcam). Gardée pour référence ; peut être supprimée.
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

        // Caméra, intervieweurs et fondu reviennent à l'état normal
        ScenarioEntrevue scenario = GetComponent<ScenarioEntrevue>();
        if (scenario != null)
            scenario.Reinitialiser();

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

    // ---------------- Fin de l'entrevue (bouton "End interview" et carte de fin) ----------------

    // Branché par NavigationEtudiant : retour au tableau de bord
    public System.Action RetourTableauBord;

    private VisualElement carteFin;
    private Label titreFin, detailFin, noteFin;
    private Button boutonEnvoyer;
    private bool carteFinVisible;
    private bool videoSupprimee;
    private bool supprimerVideoQuandPrete;

    // Bouton "End interview" : confirmation, puis arrêt et carte de fin
    public void DemanderFin()
    {
        if (carteFinVisible) return;

        // Entrevue pas encore commencée (vérification, entrée dans la salle) : on arrête tout de suite
        if (!minuteurEnCours)
        {
            ArreterMinuteur();
            AfficherCarteFin(false);
            return;
        }

        VisualElement rangee = OuvrirPopup("End the interview?",
            "The interview will stop here. You can then send it to your teacher, try again, or go back to the dashboard.");
        AjouterBoutonPopup(rangee, "Continue interview", gris, null);
        AjouterBoutonPopup(rangee, "End now", rouge, () =>
        {
            ArreterMinuteur();
            AfficherCarteFin(false);
        });
    }

    // Fin normale : après la conclusion et la sortie de la salle (ScenarioEntrevue)
    private void FinNaturelle()
    {
        if (carteFinVisible) return;
        ArreterMinuteur();
        AfficherCarteFin(true);
    }

    // Affiche la carte de fin par-dessus la vue 3D. complete = true après la conclusion normale
    // ("Interview complete"), false si l'étudiant a arrêté ("Interview ended").
    private void AfficherCarteFin(bool complete)
    {
        if (carteFin == null) CreerCarteFin();

        EntrevueQuestions questions = GetComponent<EntrevueQuestions>();
        int nbQuestions = questions != null ? questions.QuestionsPosees.Count : 0;
        int s = Mathf.RoundToInt(tempsEcoule);

        titreFin.text = complete ? "Interview complete" : "Interview ended";
        detailFin.text = nbQuestions == 0
            ? "The interview stopped before the first question."
            : "Duration " + (s / 60).ToString("00") + ":" + (s % 60).ToString("00") + "  ·  "
              + nbQuestions + " question" + (nbQuestions > 1 ? "s" : "") + " asked";
        carteFinVisible = true;
        carteFin.style.display = DisplayStyle.Flex;
        carteFin.BringToFront();
        MettreAJourCarteFin();
    }

    // Le bouton "Send to my teacher" attend que la vidéo soit prête
    private void MettreAJourCarteFin()
    {
        if (!carteFinVisible || boutonEnvoyer == null) return;

        EnregistreurVideo.Statut etat = enregistreur != null ? enregistreur.EtatActuel : EnregistreurVideo.Statut.Erreur;
        bool prete = enregistreur != null && etat == EnregistreurVideo.Statut.Termine && !videoSupprimee;
        bool enCours = enregistreur != null && (etat == EnregistreurVideo.Statut.Sauvegarde || etat == EnregistreurVideo.Statut.EnCours);

        boutonEnvoyer.SetEnabled(prete);
        boutonEnvoyer.text = enCours ? "Saving video..." : "Send to my teacher";
        noteFin.text = prete || enCours
            ? "Not sent yet: if you try again or leave, this video is deleted from this PC. The attempt stays in your History."
            : "No video was recorded for this attempt. It stays in your History.";
    }

    // Cache la carte de fin (début d'une nouvelle entrevue, ou départ vers une autre page)
    private void CacherCarteFin()
    {
        carteFinVisible = false;
        if (carteFin != null) carteFin.style.display = DisplayStyle.None;
    }

    // "Try again" : même devoir, nouvelle salle, on repart directement dans l'entrevue
    private void Recommencer()
    {
        SupprimerVideoNonEnvoyee();
        CacherCarteFin();
        IntegrationScene3D scene3D = GetComponent<IntegrationScene3D>();
        if (scene3D != null) scene3D.NouveauTirage();
        Demarrer();
    }

    // Bouton "Back to dashboard" de la carte de fin (la vidéo non envoyée est supprimée)
    private void RetourAuTableauBord()
    {
        SupprimerVideoNonEnvoyee();
        CacherCarteFin();
        if (RetourTableauBord != null) RetourTableauBord();
    }

    // Bouton "Send to my teacher" : ouvre la page Export (création du fichier ZIP à remettre dans Teams)
    private void EnvoyerAuProfesseur()
    {
        CacherCarteFin();
        OuvrirPageExport();
    }

    // La vidéo non envoyée est supprimée (tout de suite, ou dès que son assemblage est fini)
    private void SupprimerVideoNonEnvoyee()
    {
        if (videoExportee || enregistreur == null) return;
        if (enregistreur.EtatActuel == EnregistreurVideo.Statut.Termine)
            SupprimerFichierVideo(enregistreur.FichierFinal);
        else if (enregistreur.EtatActuel == EnregistreurVideo.Statut.Sauvegarde || enregistreur.EtatActuel == EnregistreurVideo.Statut.EnCours)
            supprimerVideoQuandPrete = true;
    }

    // Enregistreur d'une entrevue PRÉCÉDENTE dont la vidéo doit être supprimée dès qu'elle est assemblée
    // ("Try again" cliqué pendant la sauvegarde) ; traité dans Update().
    private EnregistreurVideo enregistreurASupprimer;

    // Supprime le fichier vidéo du PC (une erreur est seulement signalée dans la console)
    private void SupprimerFichierVideo(string chemin)
    {
        try
        {
            if (!string.IsNullOrEmpty(chemin) && File.Exists(chemin))
                File.Delete(chemin);
            videoSupprimee = true;
            Debug.Log("[Entrevue] Vidéo non envoyée supprimée : " + chemin);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Entrevue] Vidéo non envoyée impossible à supprimer : " + e.Message);
        }
    }

    // Carte posée sur la vue 3D (créée par le code, pas besoin de toucher au UXML)
    private void CreerCarteFin()
    {
        VisualElement parent = racine.Q<VisualElement>("Viewport3D") ?? racine;

        carteFin = new VisualElement { name = "CarteFinEntrevue" };
        carteFin.style.position = Position.Absolute;
        carteFin.style.left = 0; carteFin.style.top = 0; carteFin.style.right = 0; carteFin.style.bottom = 0;
        carteFin.style.backgroundColor = new Color(0.06f, 0.10f, 0.18f, 1f);
        carteFin.style.alignItems = Align.Center;
        carteFin.style.justifyContent = Justify.Center;
        carteFin.style.display = DisplayStyle.None;

        var carte = new VisualElement();
        carte.style.backgroundColor = Color.white;
        carte.style.width = 520;
        carte.style.maxWidth = Length.Percent(92);
        carte.style.paddingTop = 26; carte.style.paddingBottom = 22;
        carte.style.paddingLeft = 28; carte.style.paddingRight = 28;
        Arrondir(carte, 14);

        titreFin = new Label();
        titreFin.style.fontSize = 24;
        titreFin.style.unityFontStyleAndWeight = FontStyle.Bold;
        titreFin.style.color = marine;
        titreFin.style.marginBottom = 6;

        detailFin = new Label();
        detailFin.style.fontSize = 16;
        detailFin.style.color = new Color(0.20f, 0.22f, 0.28f);
        detailFin.style.marginBottom = 16;

        boutonEnvoyer = new Button(EnvoyerAuProfesseur) { name = "BoutonEnvoyerFin" };
        StyliserBoutonFin(boutonEnvoyer, vert);

        var rangee = new VisualElement();
        rangee.style.flexDirection = FlexDirection.Row;
        rangee.style.marginTop = 8;
        var essayer = new Button(Recommencer) { name = "BoutonRecommencerFin", text = "Try again" };
        StyliserBoutonFin(essayer, marine);
        essayer.style.flexGrow = 1;
        essayer.style.marginRight = 8;
        var tableau = new Button(RetourAuTableauBord) { name = "BoutonTableauBordFin", text = "Back to dashboard" };
        StyliserBoutonFin(tableau, gris);
        tableau.style.flexGrow = 1;
        rangee.Add(essayer);
        rangee.Add(tableau);

        noteFin = new Label();
        noteFin.style.fontSize = 13;
        noteFin.style.color = new Color(0.25f, 0.27f, 0.33f);
        noteFin.style.whiteSpace = WhiteSpace.Normal;
        noteFin.style.marginTop = 14;

        carte.Add(titreFin);
        carte.Add(detailFin);
        carte.Add(boutonEnvoyer);
        carte.Add(rangee);
        carte.Add(noteFin);
        carteFin.Add(carte);
        parent.Add(carteFin);
    }

    // Style commun des boutons de la carte de fin (couleur de fond, texte blanc, coins arrondis)
    private void StyliserBoutonFin(Button b, Color couleur)
    {
        b.style.backgroundColor = couleur;
        b.style.color = Color.white;
        b.style.fontSize = 16;
        b.style.height = 44;
        b.style.marginLeft = 0;
        b.style.borderTopWidth = 0; b.style.borderBottomWidth = 0;
        b.style.borderLeftWidth = 0; b.style.borderRightWidth = 0;
        Arrondir(b, 8);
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

    // Démarre la première webcam de l'ordinateur et l'affiche dans "ZoneWebcam" (petite vue de soi).
    // L'image passe par webcamRT (320 x 240), copiée à chaque image dans Update().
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

    // Démarre le premier micro de l'ordinateur (44 100 Hz) dans un AudioClip en boucle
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

    // Libère la webcam, le micro et la copie du son du jeu (pour que d'autres applications puissent les utiliser)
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

    // Clic sur le voyant d'enregistrement (il n'est actif qu'après une erreur, voir MettreAJourBoutonEnregistrer)
    private void BoutonEnregistrerClique()
    {
        if (enregistreur == null)
            return; // la vidéo démarre toute seule avec l'entrevue

        // Ce bouton est maintenant un simple voyant d'enregistrement ("Recording 01:23").
        // Il n'est cliquable qu'en cas d'erreur, pour relancer l'enregistrement.
        // On termine l'entrevue avec "End interview" (DemanderFin), qui ouvre la carte de fin.
        if (enregistreur.EtatActuel == EnregistreurVideo.Statut.Erreur && minuteurEnCours)
            DemarrerEnregistrementVideo();   // "Retry recording"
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

    // Crée un EnregistreurVideo (webcam + micro + son du jeu + image de l'écran, assemblés par ffmpeg)
    // et le démarre. Le fichier final s'appelle Prenom-Nom_AAAAMMJJ_HHMMSS dans "Enregistrements".
    // Sans micro qui fonctionne, la vidéo est enregistrée sans la voix de l'étudiant.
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

    // Chemin de ffmpeg livré avec l'application, selon le système (StreamingAssets/ffmpeg/win|mac|linux)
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
                        texte = "● Recording  " + (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
                        // le voyant clignote doucement pour montrer qu'on enregistre (pas cliquable)
                        couleur = Mathf.FloorToInt(Time.unscaledTime * 1f) % 2 == 0 ? rouge : rougeFonce;
                        break;
                    }
                case EnregistreurVideo.Statut.Sauvegarde:
                    texte = "Saving video...";
                    couleur = gris;
                    break;
                case EnregistreurVideo.Statut.Termine:
                    texte = videoSupprimee ? "Video deleted" : "Video saved";
                    couleur = vert;
                    break;
                case EnregistreurVideo.Statut.Erreur:
                    texte = minuteurEnCours ? "Retry recording" : "Video not saved";
                    couleur = rouge;
                    actif = minuteurEnCours;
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

    // Couleur du voyant d'enregistrement (fond et bordures)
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

    // Ajoute un bouton à une rangée de la fenêtre ; action = null : le bouton ferme simplement la fenêtre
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

    // Ferme la fenêtre de confirmation si elle est ouverte
    private void FermerPopup()
    {
        if (popup != null)
            popup.style.display = DisplayStyle.None;
    }

    // Arrondit les 4 coins d'un élément (rayon en pixels)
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
        MettreAJourCarteFin();

        // Vidéos non envoyées à supprimer dès que leur assemblage est fini
        if (supprimerVideoQuandPrete && enregistreur != null && enregistreur.EtatActuel != EnregistreurVideo.Statut.EnCours
            && enregistreur.EtatActuel != EnregistreurVideo.Statut.Sauvegarde)
        {
            supprimerVideoQuandPrete = false;
            if (enregistreur.EtatActuel == EnregistreurVideo.Statut.Termine)
                SupprimerFichierVideo(enregistreur.FichierFinal);
        }
        if (enregistreurASupprimer != null && enregistreurASupprimer.EtatActuel != EnregistreurVideo.Statut.Sauvegarde
            && enregistreurASupprimer.EtatActuel != EnregistreurVideo.Statut.EnCours)
        {
            if (enregistreurASupprimer.EtatActuel == EnregistreurVideo.Statut.Termine)
            {
                bool dejaSupprimee = videoSupprimee;
                SupprimerFichierVideo(enregistreurASupprimer.FichierFinal);
                videoSupprimee = dejaSupprimee;   // l'état concerne l'entrevue en cours, pas l'ancienne
            }
            enregistreurASupprimer = null;
        }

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

    // true si l'écran de préparation est affiché
    private bool VerificationVisible()
    {
        return panneauVerification != null && panneauVerification.style.display.value == DisplayStyle.Flex;
    }

    // Affiche le temps écoulé au format MM:SS dans le label "Timer"
    private void MettreAJourMinuteur()
    {
        if (labelTimer == null) return;

        int minutes = Mathf.FloorToInt(tempsEcoule / 60f);
        int secondes = Mathf.FloorToInt(tempsEcoule % 60f);
        labelTimer.text = $"{minutes:00}:{secondes:00}";
    }

    // Volume actuel du micro (RMS des 128 derniers échantillons × 10) pour les 5 barres du niveau micro :
    // la barre i s'allume quand le volume dépasse i/5.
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

    // Écran désactivé (changement de page, fermeture) : on libère la webcam et le micro
    private void OnDisable()
    {
        ArreterCaptures();
    }
}
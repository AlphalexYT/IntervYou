using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Affiche une caméra de la scène Prototype dans un VisualElement (Viewport3D).
//
// ===================== GUIDE POUR MODIFIER CE FICHIER =====================
// COMMENT LA 3D ARRIVE DANS L'INTERFACE ÉTUDIANT
//  1. La scène "Prototype" (les salles 3D d'Alexandre) est chargée EN PLUS de Parcours_Etudiant
//     (LoadSceneMode.Additive), une seule fois.
//  2. S_Controler (dans Prototype) tire au sort la salle et les intervieweurs (TirerSalle).
//  3. La caméra de cette salle dessine dans une RenderTexture (champ renderTexture) au lieu de l'écran.
//  4. Cette texture est posée comme image de fond du VisualElement "Viewport3D" de l'interface (AfficherCamera).
//  5. Les intervieweurs présents reçoivent IntervieweurAnime, la caméra reçoit CameraVivante.
//
// DEUX INSTANCES DE CE SCRIPT
//  - Sur EcranSalleAttente (mode SalleAttente) : fait un NOUVEAU tirage et montre la caméra d'attente.
//  - Sur EcranEntrevue (mode Entrevue) : garde la même salle et montre la caméra d'entrevue.
//    NouveauTirage() (bouton "Try again" de la carte de fin) force un nouveau tirage en mode Entrevue.
//
// AJOUTER UNE SALLE
//  Tout se fait dans S_Controler.InitRooms() (caméras, positions, nombre maximal d'intervieweurs) :
//  ce script lit les caméras avec S_Controler.CameraSalle, rien à changer ici.
//
// AUTRES PRÉCAUTIONS
//  - Prototype contient son propre EventSystem et ses AudioListener : on les désactive pour ne pas
//    perturber les clics de l'interface ni entendre le son en double.
//  - Une seule caméra de Prototype reste active (celle affichée) pour ne pas calculer d'images inutiles.
// ==========================================================================
public class IntegrationScene3D : MonoBehaviour
{
    // SalleAttente = caméra de la salle d'attente ; Entrevue = caméra face aux intervieweurs
    public enum ModeEcran { SalleAttente, Entrevue }

    [SerializeField] private ModeEcran mode = ModeEcran.Entrevue;
    [SerializeField] private string nomScenePrototype = "Prototype";     // nom de la scène 3D (doit être dans Build Settings)
    [SerializeField] private string nomViewport = "Viewport3D";          // nom du VisualElement qui affiche la 3D
    public RenderTexture renderTexture;                                  // image où la caméra 3D dessine (assignée dans l'inspecteur)

    // Partagé entre les instances : évite de charger Prototype 2 fois
    private static bool chargementEnCours;

    // Caméra actuellement affichée dans le cadre (null tant qu'elle n'est pas prête) : lue par la vérification
    public Camera CameraAffichee { get; private set; }

    // true = on force un nouveau tirage de salle même en mode Entrevue (bouton "Try again")
    private bool forcerTirage;

    // Appelée quand l'écran s'affiche (NavigationEtudiant) : chargement, tirage, affichage
    public void Demarrer()
    {
        CameraAffichee = null;
        StopAllCoroutines();
        StartCoroutine(Sequence());
    }

    // Retire une nouvelle salle + intervieweurs et réaffiche la caméra
    public void NouveauTirage()
    {
        forcerTirage = true;
        Demarrer();
    }

    // Arrête un chargement / affichage en cours (quand on quitte l'écran)
    public void Arreter()
    {
        StopAllCoroutines();
    }

    // Intervieweurs présents selon S_Controler (vide si Prototype n'est pas chargée)
    public static GameObject[] IntervieweursPresents()
    {
        S_Controler controleur = FindAnyObjectByType<S_Controler>();
        return controleur != null ? controleur.IntervieweursPresents() : new GameObject[0];
    }

    // 1. charger Prototype si besoin, 2. tirer la salle si besoin, 3. afficher sa caméra
    private IEnumerator Sequence()
    {
        Scene proto = SceneManager.GetSceneByName(nomScenePrototype);
        if (!proto.isLoaded)
        {
            if (!chargementEnCours)
            {
                chargementEnCours = true;
                SceneManager.LoadScene(nomScenePrototype, LoadSceneMode.Additive);
            }
            while (!(proto = SceneManager.GetSceneByName(nomScenePrototype)).isLoaded)
                yield return null;
            chargementEnCours = false;

            NettoyerPrototype(proto);
            // On laisse les Start() de Prototype s'exécuter (S_Controler prépare ses salles)
            yield return null;
            yield return null;
        }

        S_Controler controleur = FindAnyObjectByType<S_Controler>();
        if (controleur == null)
        {
            Debug.LogWarning("[3D] S_Controler introuvable dans " + nomScenePrototype + ".");
            yield break;
        }

        // Nouvelle salle + nouveaux intervieweurs à chaque arrivée en salle d'attente
        if (mode == ModeEcran.SalleAttente || forcerTirage || controleur.IntervieweursPresents().Length == 0)
            TirerSalle(controleur);
        forcerTirage = false;

        // Camera cam = S_Controler.CameraSalle(controleur.NumSalle, mode == ModeEcran.SalleAttente);
        // Code ajuste avec une variable publique et statique
        Camera cam = S_Controler.CameraSalle(S_Controler.numSalle, mode == ModeEcran.SalleAttente);
        if (cam == null)
        {
            // Debug.LogWarning("[3D] Aucune caméra pour la salle " + controleur.NumSalle + " (" + mode + ").");
            // Code ajuste avec une variable publique et statique
            Debug.LogWarning("[3D] Aucune caméra pour la salle " + S_Controler.numSalle + " (" + mode + ").");
            yield break;
        }
        AfficherCamera(cam);
    }

    // Nouveau tirage par S_Controler, puis S_Controler2 reprend les intervieweurs présents (voix)
    private static void TirerSalle(S_Controler controleur)
    {
        try
        {
            if (controleur.initInterview != null)
                controleur.initInterview();
            else
            {
                // Start() de S_Controler pas encore passé : on appelle les 2 étapes nous-mêmes
                controleur.InitRooms();
                controleur.InitInterviewers();
            }
        }
        catch (System.Exception e)
        {
            // S_Controler peut planter après avoir choisi la salle (ex. 1 seul intervieweur) : on affiche quand même
            Debug.LogWarning("[3D] S_Controler.initInterview a levé une erreur (salle quand même tirée) : " + e.Message);
        }

        FindAnyObjectByType<S_Controler2>()?.InitEntrevue();
    }

    private void AfficherCamera(Camera cam)
    {
        VisualElement viewport = GetComponent<UIDocument>().rootVisualElement.Q(nomViewport);

        // Une seule caméra active dans Prototype : celle qu'on affiche (les autres ne calculent rien)
        foreach (GameObject racine in SceneManager.GetSceneByName(nomScenePrototype).GetRootGameObjects())
            foreach (Camera c in racine.GetComponentsInChildren<Camera>(true))
                if (c != cam)
                {
                    if (c.targetTexture == renderTexture) c.targetTexture = null;
                    c.enabled = false;
                }

        cam.gameObject.SetActive(true);
        cam.enabled = true;   // S_Controler éteint les caméras au démarrage
        if (cam.TryGetComponent(out AudioListener ecouteurCam)) ecouteurCam.enabled = false;
        cam.targetTexture = renderTexture;

        Label attente = viewport.Q<Label>();
        if (attente != null) attente.style.display = DisplayStyle.None;
        // viewport.style.backgroundImage = Background.FromRenderTexture(renderTexture);
        // viewport.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
        // Code ajusté pour retirer l'avertissement de code déprécié
        {
            viewport.style.backgroundImage = Background.FromRenderTexture(renderTexture);
            viewport.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            viewport.style.backgroundPositionX = new BackgroundPosition (BackgroundPositionKeyword.Center, 0);
            viewport.style.backgroundPositionY = new BackgroundPosition (BackgroundPositionKeyword.Center, 0);
        }

        PlacerEcouteurPrincipal(cam);
        CameraAffichee = cam;

        // Les intervieweurs présents regardent le candidat (cette caméra) et s'animent quand ils parlent
        IntervieweurAnime.Installer(IntervieweursPresents(), cam.transform);
        // Caméra "humaine" : léger balancement, se tourne doucement vers celui qui parle
        CameraVivante.Installer(cam);
    }

    // Le EventSystem de Prototype entre en conflit avec celui de l'UI, et un seul AudioListener
    // doit rester : celui de Parcours_Etudiant (Main Camera)
    private static void NettoyerPrototype(Scene scene)
    {
        foreach (GameObject racine in scene.GetRootGameObjects())
        {
            foreach (EventSystem es in racine.GetComponentsInChildren<EventSystem>(true))
                es.gameObject.SetActive(false);
            foreach (AudioListener ecouteur in racine.GetComponentsInChildren<AudioListener>(true))
                ecouteur.enabled = false;
        }
    }

    // Place l'Audio Listener principal à la caméra affichée
    // (les voix des intervieweurs sont entendues comme si on était dans la pièce)
    private void PlacerEcouteurPrincipal(Camera cam)
    {
        // foreach (AudioListener ecouteur in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        // Code ajusté pour retirer l'avertissement de code déprécié
        foreach (AudioListener ecouteur in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude))
        {
            if (!ecouteur.enabled || ecouteur.gameObject.scene.name == nomScenePrototype) continue;
            ecouteur.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            return;
        }
    }
}

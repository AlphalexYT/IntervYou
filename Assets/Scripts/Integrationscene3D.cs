using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

// Affiche une camera de la scene Prototype dans un VisualElement (Viewport3D).
// La SALLE est choisie par S_Controler (seul responsable du tirage et des intervieweurs).
// Ici on recupere seulement la salle tiree et on affiche sa camera :
//  - EcranSalleAttente (mode SalleAttente) : nouvelle salle tiree (S_Controler.InitEntrevue),
//                                           puis camera d'attente de cette salle (Cam_Att...)
//  - EcranEntrevue     (mode Entrevue)     : camera d'entrevue de la MEME salle
// Si S_Controler est absent, on garde l'ancien tirage local (liste "salles").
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
//  Tout se fait dans S_Controler.InitRooms() (tableau salleInt : caméras, positions, nombre maximal
//  d'intervieweurs). Ce script lit les caméras directement dans salleInt : rien à changer ici. La liste
//  "salles" ci-dessous ne sert qu'en secours, si S_Controler est introuvable.
//
// PIÈGE IMPORTANT (dépendance à S_Controler)
//  numSalle, intervs et salleInt sont PRIVÉS dans S_Controler : on les lit par réflexion (par leur nom).
//  Si quelqu'un les renomme dans S_Controler, le code compile toujours mais la 3D ne trouve plus la salle :
//  la console affiche alors "[3D] Champ 'numSalle' introuvable" et le tirage de secours est utilisé.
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

    [System.Serializable]
    public class SalleConfig
    {
        public string Nom;
        public string CameraAttente;
        public string CameraEntrevue;

        public SalleConfig() { }

        public SalleConfig(string nom, string cameraAttente, string cameraEntrevue)
        {
            Nom = nom;
            CameraAttente = cameraAttente;
            CameraEntrevue = cameraEntrevue;
        }
    }

    [SerializeField] private ModeEcran mode = ModeEcran.Entrevue;
    [SerializeField] private string nomScenePrototype = "Prototype";     // nom de la scène 3D (doit être dans Build Settings)
    [SerializeField] private string nomViewport = "Viewport3D";          // nom du VisualElement qui affiche la 3D
    public RenderTexture renderTexture;                                  // image où la caméra 3D dessine (assignée dans l'inspecteur)

    // Secours seulement (si S_Controler est introuvable). Meme ordre que S_Controler.
    [SerializeField]
    private SalleConfig[] salles = new SalleConfig[]
    {
        new SalleConfig("Conference", "Cam_AttConf", "Cam_Conference"),
        new SalleConfig("Bureau",     "Cam_AttBure", "Cam_Bureau"),
        new SalleConfig("Planning",   "Cam_AttPlan", "Cam_Planning")
    };

    // Salle affichee (lue par d'autres ecrans si besoin)
    public static int IndexSalle = -1;
    public static string NomSalle = "";

    // Partage entre les instances : evite de charger Prototype 2 fois
    private static bool chargementEnCours = false;

    // Camera actuellement affichee dans le cadre (null tant qu'elle n'est pas prete) : lue par la verification
    public Camera CameraAffichee { get; private set; }

    // true = on force un nouveau tirage de salle meme en mode Entrevue (bouton "Retry")
    private bool forcerTirage;

    // Appelée quand l'écran s'affiche (NavigationEtudiant) : lance Sequence() (chargement, tirage, affichage)
    public void Demarrer()
    {
        AjouterSalleManquante();

        if (renderTexture == null)
        {
            Debug.LogWarning("[3D] ERREUR : renderTexture n'est pas assignee sur " + name);
            return;
        }

        CameraAffichee = null;
        StopAllCoroutines();
        StartCoroutine(Sequence());
    }

    // Retire une nouvelle salle + intervieweurs et reaffiche la camera (utilise par "Retry")
    public void NouveauTirage()
    {
        forcerTirage = true;
        Demarrer();
    }

    // Intervieweurs presents selon S_Controler (lu par la verification avant l'entrevue)
    public static GameObject[] IntervieweursPresents()
    {
        var presents = new System.Collections.Generic.List<GameObject>();
        S_Controler controleur = FindAnyObjectByType<S_Controler>();
        if (controleur == null || champIntervs == null) return presents.ToArray();

        if (champIntervs.GetValue(controleur) is GameObject[] intervs)
        {
            foreach (GameObject g in intervs)
            {
                if (g != null && !presents.Contains(g))
                    presents.Add(g);
            }
        }
        return presents.ToArray();
    }

    // Arrête un chargement / affichage en cours (quand on quitte l'écran)
    public void Arreter()
    {
        StopAllCoroutines();
    }

    // Coroutine : 1. charger Prototype si besoin, 2. lire (ou tirer) la salle dans S_Controler,
    // 3. trouver sa caméra, 4. l'afficher dans le Viewport3D.
    private IEnumerator Sequence()
    {
        // 1. Charger Prototype si besoin
        Scene proto = SceneManager.GetSceneByName(nomScenePrototype);
        if (!proto.IsValid() || !proto.isLoaded)
        {
            if (!chargementEnCours)
            {
                chargementEnCours = true;
                SceneManager.LoadScene(nomScenePrototype, LoadSceneMode.Additive);
            }

            while (true)
            {
                proto = SceneManager.GetSceneByName(nomScenePrototype);
                if (proto.IsValid() && proto.isLoaded) break;
                yield return null;
            }
            chargementEnCours = false;

            DesactiverEventSystemPrototype(proto);
            DesactiverEcouteursPrototype(proto);

            // On laisse les Start() de Prototype s'executer (S_Controler prepare ses salles)
            yield return null;
            yield return null;
        }

        // 2. La salle vient de S_Controler (une seule source de hasard)
        Camera cam = null;
        S_Controler controleur = FindAnyObjectByType<S_Controler>();

        if (controleur != null)
        {
            // Nouvelle salle + nouveaux intervieweurs a chaque arrivee en salle d'attente
            if (mode == ModeEcran.SalleAttente || forcerTirage || !EntrevuePreparee(controleur))
                TirerSalle(controleur);
            forcerTirage = false;

            int salle = LireNumSalle(controleur);

            // Les cameras viennent directement de S_Controler (salleInt) : toute nouvelle salle marche toute seule
            Camera camSalle = LireCameraSalle(salle, mode == ModeEcran.SalleAttente);
            if (camSalle != null)
            {
                IndexSalle = salle;
                Camera camEntrevue = LireCameraSalle(salle, false);
                NomSalle = camEntrevue != null ? camEntrevue.name.Replace("Cam_", "") : camSalle.name;
                cam = camSalle;
            }
            else if (salles != null && salle >= 0 && salle < salles.Length)
            {
                IndexSalle = salle;
                NomSalle = salles[salle].Nom;
                string nomCamera = mode == ModeEcran.SalleAttente ? salles[salle].CameraAttente : salles[salle].CameraEntrevue;
                GameObject obj = TrouverMemeInactif(nomCamera);
                cam = obj != null ? obj.GetComponent<Camera>() : null;
            }
            else
            {
                Debug.LogWarning("[3D] Salle de S_Controler illisible (" + salle + ") : tirage local.");
                cam = CameraDeSecours();
            }
        }
        else
        {
            Debug.LogWarning("[3D] S_Controler introuvable : tirage local de la salle (les intervieweurs peuvent etre ailleurs).");
            cam = CameraDeSecours();
        }

        if (cam == null)
        {
            Debug.LogWarning("[3D] ERREUR : aucune camera trouvee pour la salle " + IndexSalle + " (" + mode + ").");
            yield break;
        }

        AfficherCamera(cam);
    }

    // ---------------- Lecture de S_Controler (non modifie) ----------------
    // numSalle et intervs sont prives dans S_Controler : on les lit par reflexion.
    private static readonly System.Reflection.FieldInfo champNumSalle = typeof(S_Controler).GetField(
        "numSalle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    private static readonly System.Reflection.FieldInfo champIntervs = typeof(S_Controler).GetField(
        "intervs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    // salleInt est un tableau statique prive de structs SalleInterview (cameraITV, cameraAtt)
    private static readonly System.Reflection.FieldInfo champSalles = typeof(S_Controler).GetField(
        "salleInt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

    // Camera de la salle tiree par S_Controler (attente = Cam_Att..., sinon camera d'entrevue)
    private static Camera LireCameraSalle(int salle, bool attente)
    {
        if (champSalles == null) return null;
        if (!(champSalles.GetValue(null) is System.Array tableau)) return null;
        if (salle < 0 || salle >= tableau.Length) return null;

        object infosSalle = tableau.GetValue(salle);
        if (infosSalle == null) return null;

        System.Reflection.FieldInfo champCam = infosSalle.GetType().GetField(attente ? "cameraAtt" : "cameraITV");
        return champCam != null ? champCam.GetValue(infosSalle) as Camera : null;
    }

    private static int LireNumSalle(S_Controler controleur)
    {
        if (champNumSalle == null)
        {
            Debug.LogError("[3D] Champ 'numSalle' introuvable dans S_Controler (renomme ?).");
            return -1;
        }
        return (int)champNumSalle.GetValue(controleur);
    }

    private static bool EntrevuePreparee(S_Controler controleur)
    {
        if (champIntervs == null) return false;
        return champIntervs.GetValue(controleur) is GameObject[] intervs && intervs.Length > 0;
    }

    // Demande un nouveau tirage a S_Controler, puis synchronise S_Controler2 (voix + intervieweurs visibles)
    private static void TirerSalle(S_Controler controleur)
    {
        try
        {
            // Nouveau tirage : salles + intervieweurs (delegate initInterview d'Alexandre)
            if (controleur.initInterview != null)
                controleur.initInterview();
            else
            {
                // Start() de S_Controler pas encore passe : on appelle les 2 etapes nous-memes
                controleur.InitRooms();
                controleur.InitInterviewers();
            }
        }
        catch (System.Exception e)
        {
            // S_Controler peut planter apres avoir choisi la salle (ex. 1 seul intervieweur) : on affiche quand meme
            Debug.LogWarning("[3D] S_Controler.initInterview a leve une erreur (salle quand meme tiree) : " + e.Message);
        }

        S_Controler2 voix = FindAnyObjectByType<S_Controler2>();
        if (voix != null)
            voix.InitEntrevue();
    }

    // Ancien fonctionnement : tirage local + recherche de la camera par son nom
    private Camera CameraDeSecours()
    {
        if (salles == null || salles.Length == 0) return null;

        if (mode == ModeEcran.SalleAttente || IndexSalle < 0 || IndexSalle >= salles.Length)
            IndexSalle = Random.Range(0, salles.Length);

        NomSalle = salles[IndexSalle].Nom;
        string nomCamera = mode == ModeEcran.SalleAttente ? salles[IndexSalle].CameraAttente : salles[IndexSalle].CameraEntrevue;

        GameObject obj = TrouverMemeInactif(nomCamera);
        return obj != null ? obj.GetComponent<Camera>() : null;
    }

    // S_Controler a 3 salles (Conference, Bureau, Planning). La liste "salles" de l'inspecteur
    // n'en avait que 2 : quand la salle Planning etait tiree, on montrait la camera d'une autre salle
    // (vide) -> les intervieweurs semblaient avoir disparu. On ajoute Planning si elle manque.
    private void AjouterSalleManquante()
    {
        if (salles == null)
            salles = new SalleConfig[0];
        foreach (SalleConfig s in salles)
            if (s != null && s.CameraEntrevue == "Cam_Planning")
                return;

        var liste = new System.Collections.Generic.List<SalleConfig>(salles);
        while (liste.Count < 2)
            liste.Add(liste.Count == 0 ? new SalleConfig("Conference", "Cam_AttConf", "Cam_Conference")
                                       : new SalleConfig("Bureau", "Cam_AttBure", "Cam_Bureau"));
        liste.Insert(2, new SalleConfig("Planning", "Cam_AttPlan", "Cam_Planning"));
        salles = liste.ToArray();
    }

    // ---------------- Affichage ----------------

    private void AfficherCamera(Camera cam)
    {
        VisualElement viewport = ObtenirViewport();
        if (viewport == null) return;

        // Une seule camera active dans Prototype : celle qu'on affiche (les autres ne calculent rien)
        Scene scene = SceneManager.GetSceneByName(nomScenePrototype);
        if (scene.IsValid() && scene.isLoaded)
        {
            foreach (GameObject racine in scene.GetRootGameObjects())
            {
                foreach (Camera c in racine.GetComponentsInChildren<Camera>(true))
                {
                    if (c == cam) continue;
                    if (c.targetTexture == renderTexture) c.targetTexture = null;
                    c.enabled = false;
                }
            }
        }

        if (!cam.gameObject.activeSelf)
            cam.gameObject.SetActive(true);
        cam.enabled = true;   // S_Controler eteint les cameras au demarrage

        AudioListener ecouteurCam = cam.GetComponent<AudioListener>();
        if (ecouteurCam != null) ecouteurCam.enabled = false;

        cam.targetTexture = renderTexture;

        Label attente = viewport.Q<Label>();
        if (attente != null) attente.style.display = DisplayStyle.None;

        viewport.style.backgroundImage = Background.FromRenderTexture(renderTexture);
        viewport.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;

        PlacerEcouteurPrincipal(cam);

        CameraAffichee = cam;

        // Les intervieweurs présents regardent le candidat (cette caméra) et s'animent quand ils parlent
        IntervieweurAnime.Installer(IntervieweursPresents(), cam.transform);
        // Caméra "humaine" : léger balancement, se tourne doucement vers celui qui parle
        CameraVivante.Installer(cam);

        Debug.Log("[3D] " + name + " affiche " + cam.name + " (salle " + NomSalle + ")");
    }

    // ---------------- Nettoyage de Prototype ----------------

    // Le EventSystem de Prototype entre en conflit avec celui de l'UI
    private void DesactiverEventSystemPrototype(Scene scene)
    {
        foreach (GameObject racine in scene.GetRootGameObjects())
        {
            foreach (EventSystem es in racine.GetComponentsInChildren<EventSystem>(true))
            {
                if (es.gameObject.activeSelf)
                {
                    Debug.Log("[3D] EventSystem de Prototype desactive : " + es.name);
                    es.gameObject.SetActive(false);
                }
            }
        }
    }

    // Un seul Audio Listener doit rester : celui de Parcours_Etudiant (Main Camera)
    private void DesactiverEcouteursPrototype(Scene scene)
    {
        foreach (GameObject racine in scene.GetRootGameObjects())
        {
            foreach (AudioListener ecouteur in racine.GetComponentsInChildren<AudioListener>(true))
            {
                if (ecouteur.enabled)
                {
                    ecouteur.enabled = false;
                    Debug.Log("[3D] AudioListener de Prototype desactive : " + ecouteur.name);
                }
            }
        }
    }

    // Place l'Audio Listener principal a la camera affichee
    // (les voix des intervieweurs sont entendues comme si on etait dans la piece)
    private void PlacerEcouteurPrincipal(Camera cam)
    {
        AudioListener[] ecouteurs = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        foreach (AudioListener ecouteur in ecouteurs)
        {
            if (!ecouteur.enabled) continue;
            if (ecouteur.gameObject.scene.name == nomScenePrototype) continue;

            ecouteur.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            return;
        }
    }

    // ---------------- Outils ----------------

    private VisualElement ObtenirViewport()
    {
        UIDocument doc = GetComponent<UIDocument>();
        if (doc == null || doc.rootVisualElement == null) return null;

        VisualElement v = doc.rootVisualElement.Q<VisualElement>(nomViewport);
        if (v == null)
            Debug.LogWarning("[3D] '" + nomViewport + "' introuvable dans " + name);
        return v;
    }

    private GameObject TrouverMemeInactif(string nom)
    {
        Scene scene = SceneManager.GetSceneByName(nomScenePrototype);
        if (!scene.IsValid() || !scene.isLoaded) return null;

        foreach (GameObject racine in scene.GetRootGameObjects())
        {
            Transform trouve = ChercherDansEnfants(racine.transform, nom);
            if (trouve != null) return trouve.gameObject;
        }
        return null;
    }

    private Transform ChercherDansEnfants(Transform parent, string nom)
    {
        if (parent.name == nom) return parent;

        foreach (Transform enfant in parent)
        {
            Transform trouve = ChercherDansEnfants(enfant, nom);
            if (trouve != null) return trouve;
        }
        return null;
    }
}
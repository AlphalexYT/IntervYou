using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

// Affiche une camera de la scene Prototype dans un VisualElement (Viewport3D).
// Une salle est tiree au hasard en arrivant dans la salle d'attente :
//  - EcranSalleAttente (mode SalleAttente) : camera d'attente de la salle (Cam_Att...)
//  - EcranEntrevue     (mode Entrevue)     : camera d'entrevue de la MEME salle
public class IntegrationScene3D : MonoBehaviour
{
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
    [SerializeField] private string nomScenePrototype = "Prototype";
    [SerializeField] private string nomViewport = "Viewport3D";
    public RenderTexture renderTexture;

    // Meme liste (dans le meme ordre) sur les deux ecrans
    [SerializeField] private SalleConfig[] salles = new SalleConfig[]
    {
        new SalleConfig("Conference", "Cam_AttConf", "Cam_Conference"),
        new SalleConfig("Bureau",     "Cam_AttBure", "Cam_Bureau")
    };

    // Salle tiree au hasard, partagee entre les ecrans
    public static int IndexSalle = -1;
    public static string NomSalle = "";

    // Evite de charger Prototype 2 fois
    private static bool chargementEnCours = false;

    public void Demarrer()
    {
        if (renderTexture == null)
        {
            Debug.LogWarning("[3D] ERREUR : renderTexture n'est pas assignee sur " + name);
            return;
        }

        if (salles == null || salles.Length == 0)
        {
            Debug.LogWarning("[3D] ERREUR : aucune salle configuree sur " + name);
            return;
        }

        // Nouvelle salle au hasard a chaque arrivee en salle d'attente
        // (ou si l'entrevue demarre sans salle choisie)
        if (mode == ModeEcran.SalleAttente || IndexSalle < 0 || IndexSalle >= salles.Length)
        {
            IndexSalle = Random.Range(0, salles.Length);
            NomSalle = salles[IndexSalle].Nom;
            Debug.Log("[3D] Salle tiree au hasard : " + NomSalle);
        }

        // Prototype deja charge -> on affiche direct
        Scene proto = SceneManager.GetSceneByName(nomScenePrototype);
        if (proto.IsValid() && proto.isLoaded)
        {
            AfficherSalle();
            return;
        }

        // Sinon on attend la fin du chargement
        SceneManager.sceneLoaded -= OnPrototypeCharge;
        SceneManager.sceneLoaded += OnPrototypeCharge;

        if (!chargementEnCours)
        {
            chargementEnCours = true;
            SceneManager.LoadScene(nomScenePrototype, LoadSceneMode.Additive);
        }
    }

    // Garde pour NavigationEtudiant (plus de sequence a arreter)
    public void Arreter()
    {
        StopAllCoroutines();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnPrototypeCharge;
    }

    private void OnPrototypeCharge(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != nomScenePrototype) return;

        chargementEnCours = false;
        SceneManager.sceneLoaded -= OnPrototypeCharge;

        DesactiverEventSystemPrototype(scene);
        AfficherSalle();
    }

    // Choisit la bonne camera selon l'ecran (attente ou entrevue)
    private void AfficherSalle()
    {
        SalleConfig salle = salles[IndexSalle];
        string nomCamera = mode == ModeEcran.SalleAttente ? salle.CameraAttente : salle.CameraEntrevue;

        AfficherCamera(TrouverMemeInactif(nomCamera), nomCamera);
    }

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

    private void AfficherCamera(GameObject camObj, string nomCamera)
    {
        if (camObj == null)
        {
            Debug.LogWarning("[3D] ERREUR : camera '" + nomCamera + "' introuvable dans " + nomScenePrototype);
            return;
        }

        if (!camObj.activeSelf)
            camObj.SetActive(true);

        Camera cam = camObj.GetComponent<Camera>();
        VisualElement viewport = ObtenirViewport();
        if (cam == null || viewport == null) return;

        // Une seule camera a la fois dans la RenderTexture
        LibererAutresCameras(cam);

        cam.targetTexture = renderTexture;

        Label attente = viewport.Q<Label>();
        if (attente != null) attente.style.display = DisplayStyle.None;

        viewport.style.backgroundImage = Background.FromRenderTexture(renderTexture);
        viewport.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;

        Debug.Log("[3D] " + name + " affiche " + camObj.name + " (salle " + NomSalle + ")");
    }

    private void LibererAutresCameras(Camera garder)
    {
        Scene scene = SceneManager.GetSceneByName(nomScenePrototype);
        if (!scene.IsValid() || !scene.isLoaded) return;

        foreach (GameObject racine in scene.GetRootGameObjects())
        {
            foreach (Camera c in racine.GetComponentsInChildren<Camera>(true))
            {
                if (c != garder && c.targetTexture == renderTexture)
                    c.targetTexture = null;
            }
        }
    }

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
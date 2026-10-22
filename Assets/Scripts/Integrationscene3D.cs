using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;

public class IntegrationScene3D : MonoBehaviour
{
    [SerializeField] private string nomScenePrototype = "Prototype";
    [SerializeField] private string nomCameraDepart = "Cam_Start";
    [SerializeField] private string nomCameraEntrevue = "Cam_Interview";
    [SerializeField] private float dureeCamStart = 6f;
    public RenderTexture renderTexture;

    private VisualElement viewport;
    private bool sceneChargee = false;

    private void OnEnable()
    {
        viewport = GetComponent<UIDocument>().rootVisualElement.Q<VisualElement>("Viewport3D");
    }

    public void Demarrer()
    {
        if (renderTexture == null)
        {
            Debug.LogWarning("[3D] ERREUR : renderTexture n'est pas assignée.");
            return;
        }

        if (sceneChargee)
        {
            StartCoroutine(SequenceCameras());
            return;
        }

        SceneManager.LoadScene(nomScenePrototype, LoadSceneMode.Additive);
        SceneManager.sceneLoaded += OnPrototypeCharge;
    }

    private void OnPrototypeCharge(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != nomScenePrototype) return;

        sceneChargee = true;
        SceneManager.sceneLoaded -= OnPrototypeCharge;
        StartCoroutine(SequenceCameras());
    }

    private IEnumerator SequenceCameras()
    {
        // Étape 1 : Cam_Start
        GameObject depart = TrouverMemeInactif(nomCameraDepart);
        AfficherCamera(depart);

        yield return new WaitForSeconds(dureeCamStart);

        // Étape 2 : Cam_Interview
        GameObject interview = TrouverMemeInactif(nomCameraEntrevue);

        if (depart != null)
        {
            Camera camDepart = depart.GetComponent<Camera>();
            if (camDepart != null) camDepart.targetTexture = null;
            depart.SetActive(false);
        }

        AfficherCamera(interview);
    }

    private void AfficherCamera(GameObject camObj)
    {
        if (camObj == null)
        {
            Debug.LogWarning("[3D] ERREUR : caméra introuvable.");
            return;
        }

        if (!camObj.activeSelf)
            camObj.SetActive(true);

        Camera cam = camObj.GetComponent<Camera>();
        if (cam == null || viewport == null) return;

        cam.targetTexture = renderTexture;

        Label attente = viewport.Q<Label>();
        if (attente != null) attente.style.display = DisplayStyle.None;

        viewport.style.backgroundImage = Background.FromRenderTexture(renderTexture);
        viewport.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop; // <-- AJOUT : évite l'image écrasée
    }

    private GameObject TrouverMemeInactif(string nom)
    {
        Scene scene = SceneManager.GetSceneByName(nomScenePrototype);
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

using UnityEngine;

// Caméra du candidat un peu "humaine" pendant l'entrevue (ajoutée par le code, scène non modifiée) :
//  - léger balancement, comme une personne assise qui respire (quelques millimètres, quelques dixièmes de degré) ;
//  - quand un intervieweur parle, la caméra se tourne doucement vers lui et resserre un peu le cadre ;
//  - quand il a fini, elle revient lentement au plan large.
// Tout part de la pose d'origine de la caméra et y revient quand elle n'est plus affichée.
//
// ===================== GUIDE POUR MODIFIER CE FICHIER =====================
// QUI L'UTILISE
//  - IntegrationScene3D.AfficherCamera() appelle Installer(camera) sur la caméra de la salle tirée.
//  - ScenarioEntrevue écrit DecalageScenario / RotationScenario pendant l'entrée et la sortie
//    (marcher jusqu'à la chaise, s'asseoir, se lever, se retourner vers la porte).
//  - IntervieweurAnime.TeteDuParleur() indique vers qui se tourner.
//
// CALCUL DE LA POSE À CHAQUE IMAGE (LateUpdate)
//  position = position d'origine
//           + balancement de respiration (dans le repère de la caméra)
//           + décalage du scénario (horizontal, dans la direction où regarde la caméra)
//  rotation = rotation d'origine × rotation du scénario × tour vers le parleur (lissé) × petit tremblement
//  champ de vision = champ d'origine × resserrement (lissé) quand quelqu'un parle
//  Rien n'est cumulé d'une image à l'autre : tout est recalculé depuis la pose d'origine.
//
// POUR CHANGER LE COMPORTEMENT
//  - Intensité : les champs [SerializeField] ci-dessous (visibles dans l'inspecteur de la caméra en Play).
//    Mettre balancementPosition et balancementRotation à 0 pour une caméra parfaitement fixe ;
//    angleVersParleur à 0 et resserrement à 1 pour ne jamais suivre l'intervieweur qui parle.
//  - Vitesse du suivi : "vitesse" dans LateUpdate (0.9 en approche, 0.5 au retour ; plus grand = plus rapide).
//
// PIÈGES
//  - La pose d'origine est mémorisée au premier OnEnable. Si quelqu'un déplace la caméra dans la scène
//    pendant le Play, ce composant la remettra à sa pose mémorisée.
//  - Ce script modifie localPosition/localRotation : si la caméra a un parent qui bouge, tout reste relatif à lui.
// ==========================================================================
[RequireComponent(typeof(Camera))]
public class CameraVivante : MonoBehaviour
{
    [SerializeField] private float balancementPosition = 0.006f;   // mètres
    [SerializeField] private float balancementRotation = 0.35f;    // degrés
    [SerializeField] private float angleVersParleur = 0.35f;       // part de l'angle vers le parleur (0..1)
    [SerializeField] private float angleMaxVersParleur = 6f;       // degrés
    [SerializeField] private float resserrement = 0.92f;           // champ de vision quand quelqu'un parle (0.92 = zoom de 8 %)

    // Déplacement imposé par l'entrée / la sortie (ScenarioEntrevue), dans le repère de la caméra d'origine :
    // position en mètres (x droite, y haut, z devant), rotation en degrés (x = tangage, y = lacet).
    public static Vector3 DecalageScenario;
    public static Vector2 RotationScenario;

    private Camera cam;
    private Vector3 positionBase;          // pose d'origine de la caméra (dans la scène Prototype)
    private Quaternion rotationBase;
    private float champBase;               // champ de vision d'origine (degrés)
    private bool baseConnue;               // la pose d'origine n'est lue qu'une fois
    private float phase;                   // décalage aléatoire du bruit de balancement
    private Quaternion orientationLisse = Quaternion.identity;   // tour vers le parleur, lissé (identity = aucun)
    private float champLisse = 1f;                              // facteur de zoom lissé (1 = champ d'origine)

    // Ajoute (ou réactive) l'effet sur la caméra affichée
    public static void Installer(Camera camera)
    {
        if (camera == null) return;
        CameraVivante c = camera.GetComponent<CameraVivante>();
        if (c == null) c = camera.gameObject.AddComponent<CameraVivante>();
        c.enabled = true;
    }

    // Première activation : on mémorise la pose d'origine (point de départ de tous les calculs)
    private void OnEnable()
    {
        cam = GetComponent<Camera>();
        if (!baseConnue)
        {
            positionBase = transform.localPosition;
            rotationBase = transform.localRotation;
            champBase = cam.fieldOfView;
            baseConnue = true;
        }
        phase = Random.value * 50f;
    }

    private void OnDisable()
    {
        Restaurer();
    }

    // Remet la caméra exactement comme dans la scène (position, rotation, champ de vision)
    private void Restaurer()
    {
        if (!baseConnue) return;
        transform.localPosition = positionBase;
        transform.localRotation = rotationBase;
        if (cam != null) cam.fieldOfView = champBase;
        orientationLisse = Quaternion.identity;
        champLisse = 1f;
    }

    private void LateUpdate()
    {
        // Caméra plus affichée (une autre salle a été tirée) : on la remet comme avant
        if (cam == null || !cam.enabled)
        {
            Restaurer();
            return;
        }

        float dt = Time.deltaTime;
        float t = Time.time + phase;

        // 1. Balancement de respiration
        //    x : dérive lente gauche/droite (bruit de Perlin) ; y : montée/descente régulière, une respiration
        //    toutes les 4.5 s (sinus) ; le tout multiplié par balancementPosition (quelques millimètres).
        Vector3 decalage = new Vector3(
            (Mathf.PerlinNoise(t * 0.25f, 0f) - 0.5f) * 2f,
            Mathf.Sin(t * Mathf.PI * 2f / 4.5f),
            0f) * balancementPosition;
        Quaternion tremble = Quaternion.Euler(
            (Mathf.PerlinNoise(0f, t * 0.2f) - 0.5f) * 2f * balancementRotation,
            (Mathf.PerlinNoise(t * 0.18f, 3f) - 0.5f) * 2f * balancementRotation,
            0f);

        // 2. Vers l'intervieweur qui parle
        //    On calcule la rotation complète qui pointerait la caméra sur sa tête, puis on n'en garde
        //    qu'une part (angleVersParleur, ex. 35 %) limitée à angleMaxVersParleur : la caméra "s'intéresse"
        //    à celui qui parle sans le recadrer complètement (comme un regard, pas un zoom de télévision).
        Quaternion voulue = Quaternion.identity;
        float champVoulu = 1f;
        Transform teteParleur = IntervieweurAnime.TeteDuParleur();
        if (teteParleur != null)
        {
            Transform parent = transform.parent;
            Vector3 positionMonde = parent != null ? parent.TransformPoint(positionBase) : positionBase;
            Quaternion rotationMonde = parent != null ? parent.rotation * rotationBase : rotationBase;
            Vector3 versParleur = teteParleur.position - positionMonde;
            Vector3 devant = rotationMonde * Vector3.forward;
            Quaternion complet = Quaternion.FromToRotation(devant, versParleur);
            complet.ToAngleAxis(out float angle, out Vector3 axe);
            if (angle > 180f) angle -= 360f;
            if (!float.IsNaN(axe.x) && axe != Vector3.zero)
            {
                angle = Mathf.Clamp(angle * angleVersParleur, -angleMaxVersParleur, angleMaxVersParleur);
                // axe exprimé dans le repère local de la caméra d'origine
                voulue = Quaternion.AngleAxis(angle, Quaternion.Inverse(rotationMonde) * axe);
            }
            champVoulu = resserrement;
        }

        // Approche lente (environ 2 s), retour encore plus doux
        float vitesse = teteParleur != null ? 0.9f : 0.5f;
        orientationLisse = Quaternion.Slerp(orientationLisse, voulue, 1f - Mathf.Exp(-vitesse * dt));
        champLisse = Mathf.Lerp(champLisse, champVoulu, 1f - Mathf.Exp(-vitesse * dt));

        // 3. Pose finale, toujours recalculée depuis la pose d'origine (voir le guide en haut du fichier).
        // Le décalage du scénario suit la direction de la caméra, mais à l'horizontale (on marche, on ne vole pas)
        Vector3 devantPlat = rotationBase * Vector3.forward;
        devantPlat.y = 0f;
        Quaternion plat = devantPlat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(devantPlat) : Quaternion.identity;
        transform.localPosition = positionBase + rotationBase * decalage + plat * DecalageScenario;
        transform.localRotation = rotationBase * Quaternion.Euler(RotationScenario.x, RotationScenario.y, 0f) * orientationLisse * tremble;
        cam.fieldOfView = champBase * champLisse;
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

// Entrée et sortie de l'entrevue, comme une vraie entrevue d'embauche (vue du candidat) :
//  ENTRÉE (avant l'enregistrement) : le candidat entre, marche jusqu'à sa chaise ; les intervieweurs se lèvent,
//          l'un d'eux l'accueille ("Please, have a seat") ; le candidat s'assoit, les intervieweurs aussi.
//  SORTIE (après la conclusion) : les intervieweurs se lèvent, l'un dit au revoir ; le candidat se lève,
//          se tourne vers la sortie, marche, et l'image s'assombrit.
// Un bouton "Skip" permet de passer l'entrée. Rien n'est enregistré pendant l'entrée.
// À mettre sur EcranEntrevue (EntrevueController l'ajoute tout seul). La scène n'est pas modifiée.
//
// ===================== GUIDE POUR MODIFIER CE FICHIER =====================
// DÉROULEMENT COMPLET D'UNE ENTREVUE (qui appelle quoi)
//  1. EntrevueController.Demarrer() -> écran "Preparing your interview" (vérifications caméra, micro...)
//  2. EntrevueController lance la coroutine Entree() de ce fichier (scène d'entrée, voir ci-dessous).
//  3. Enregistrement vidéo + chronomètre, puis EntrevueQuestions pose les questions une à une.
//  4. Après la dernière question, EntrevueQuestions lit la conclusion puis appelle Sortie().
//  5. À la fin de la sortie, ApresSortie() est appelé : EntrevueController affiche la carte de fin
//     ("Send to my teacher", "Try again", "Back to dashboard").
//  6. Quitter l'entrevue (ou en recommencer une) appelle Reinitialiser() : tout revient comme avant.
//
// COMMENT LA CAMÉRA "MARCHE"
//  Ce script ne déplace pas la caméra lui-même : il écrit CameraVivante.DecalageScenario (mètres :
//  x droite, y haut, z devant) et CameraVivante.RotationScenario (degrés : x tangage, y lacet), et
//  CameraVivante les applique par-dessus la pose d'origine. Exemple : (0, hauteurDebout, -recul) =
//  debout, "recul" mètres derrière la chaise. Remettre les deux à zéro = assis à sa place.
//
// LES COROUTINES
//  Entree() et SortieCoroutine() sont des coroutines Unity : chaque "yield return null" attend l'image
//  suivante, ce qui permet d'écrire une animation pas à pas (une boucle for sur le temps). Le bouton
//  "Skip" met "passer" à true : chaque boucle s'arrête alors et la suite saute directement à la fin.
//
// POUR CHANGER LE COMPORTEMENT
//  - Hauteur des yeux debout, distance et vitesse de marche : champs [SerializeField] ci-dessous.
//  - Phrases dites (accueil, au revoir) : StreamingAssets/interview_phrases.json (voir DialogueEntrevue).
//  - Durées : les nombres dans Bouger(...) / Fondu(...) / les boucles for sont des secondes
//    (ex. 1.3 s pour s'asseoir, 2 s pour se retourner, 1.6 s de fondu au noir à la sortie).
//  - Se lever / s'asseoir / parler : ce sont les Animator Controllers des intervieweurs
//    (Assets/Animations/Anim_*.controller) qui jouent les animations. Ce script ne fait que les déclencher :
//    trigger "Standing" (se lever), trigger "Sitting" (s'asseoir). Le bool "Talking" (parler, assis ou debout)
//    est mis par IntervieweurAnime quand l'intervieweur parle. Les états assis portent le tag "Seated".
//    Pour changer un clip, une durée ou un fondu : ouvrir le controller dans la fenêtre Animator.
//
// PIÈGES
//  - DistanceLibre() lance un rayon physique derrière la caméra pour ne pas "entrer" à travers un mur :
//    un mur sans Collider ne sera pas vu ; la marche sera alors de distanceEntree mètres.
//  - Un intervieweur dont l'Animator n'a pas les triggers "Standing"/"Sitting" ne se lève pas (il reste assis, sans erreur).
//  - Rien n'est enregistré pendant l'entrée : l'enregistrement vidéo commence après Entree().
// ==========================================================================
public class ScenarioEntrevue : MonoBehaviour
{
    [SerializeField] private float hauteurDebout = 0.45f;     // différence entre les yeux debout et assis (m)
    [SerializeField] private float distanceEntree = 2.4f;     // distance de marche maximale avant la chaise (m)
    [SerializeField] private float vitesseMarche = 1.1f;      // m/s

    private VisualElement voile;        // fondu au noir sur la vue 3D
    private Label texteVoile;           // texte optionnel au centre du voile (caché par défaut)
    private Button boutonPasser;        // bouton "Skip" de l'entrée
    private bool passer;                // true quand "Skip" a été cliqué
    private Coroutine sortie;           // coroutine de sortie en cours (null sinon)
    private readonly List<Animator> debout = new List<Animator>();   // Animators des intervieweurs actuellement levés

    // Paramètres des Animator Controllers des intervieweurs (Assets/Animations/Anim_*.controller)
    private static readonly int TriggerSeLever = Animator.StringToHash("Standing");
    private static readonly int TriggerSAsseoir = Animator.StringToHash("Sitting");

    public bool SortieTerminee { get; private set; }

    // Appelée quand le candidat est sorti de la salle (EntrevueController affiche alors la carte de fin)
    public System.Action ApresSortie;

    // ---------------- Entrée ----------------

    // Scène d'entrée, lancée par EntrevueController avec StartCoroutine / yield return.
    // Étapes : fondu depuis le noir -> les intervieweurs se lèvent -> le candidat marche jusqu'à la chaise
    // -> accueil à voix haute -> tout le monde s'assoit -> retour à l'animation assise d'origine.
    public IEnumerator Entree()
    {
        Reinitialiser();
        PreparerInterface();
        passer = false;
        SortieTerminee = false;

        Camera cam = CameraAffichee();
        GameObject[] presents = IntegrationScene3D.IntervieweursPresents();

        // Distance libre derrière la chaise (on ne traverse pas un mur)
        float recul = DistanceLibre(cam, -1f);
        Debug.Log("[Scenario] Entrée : " + recul.ToString("0.0") + " m de marche, " + presents.Length + " intervieweur(s).");

        CameraVivante.DecalageScenario = new Vector3(0f, hauteurDebout, -recul);
        CameraVivante.RotationScenario = Vector2.zero;
        MontrerPasser(true);
        yield return Fondu(1f, 0f, 0.6f);

        // Les intervieweurs se lèvent quand le candidat entre (état "Sit to Stand" de leur controller)
        foreach (GameObject g in presents)
            Lever(g);

        // Le candidat marche jusqu'à sa chaise
        // u = avancement 0..1 avec SmoothStep (démarre et s'arrête en douceur) ;
        // "pas" = petit balancement vertical de 1.8 pas par seconde, 1.8 cm, qui diminue en arrivant.
        float duree = recul / vitesseMarche;
        for (float t = 0f; t < duree && !passer; t += Time.deltaTime)
        {
            float u = Mathf.SmoothStep(0f, 1f, t / duree);
            float pas = Mathf.Sin(t * Mathf.PI * 2f * 1.8f) * 0.018f * (1f - u * 0.5f);
            CameraVivante.DecalageScenario = new Vector3(0f, hauteurDebout + pas, -recul * (1f - u));
            yield return null;
        }
        CameraVivante.DecalageScenario = new Vector3(0f, hauteurDebout, 0f);

        // Un intervieweur l'accueille
        GameObject accueillant = presents.Length > 0 ? presents[Random.Range(0, presents.Length)] : null;
        yield return Dire(accueillant, DialogueEntrevue.Accueil());

        // Tout le monde s'assoit (le candidat descend de hauteurDebout en 1.3 s, avec un petit mouvement de tête)
        foreach (Animator a in debout)
            if (a != null && a.isActiveAndEnabled)
                a.SetTrigger(TriggerSAsseoir);
        yield return Bouger(new Vector3(0f, hauteurDebout, 0f), Vector3.zero, Vector2.zero, new Vector2(4f, 0f), 1.3f);
        CameraVivante.RotationScenario = Vector2.zero;

        // Attendre qu'ils soient tous revenus dans un état assis (tag "Seated"), 6 s au plus
        // (les clips "Stand to Sit" des femmes sont plus longs que ceux des hommes)
        float attente = 0f;
        while (!passer && attente < 6f && debout.Exists(a => a != null && a.isActiveAndEnabled && !EstAssis(a)))
        {
            attente += Time.deltaTime;
            yield return null;
        }
        if (passer) RasseoirTout();   // "Skip" : on ne laisse personne debout
        debout.Clear();
        MontrerPasser(false);
        // Après un "Skip", le voile a pu rester à mi-chemin : on finit de l'enlever
        if (passer) yield return Fondu(VoileOpacite(), 0f, 0.3f);
    }

    // ---------------- Sortie ----------------

    // Appelée après la conclusion de l'intervieweur (EntrevueQuestions). Ne fait rien si une sortie est
    // déjà en cours ou si l'écran d'entrevue n'est plus actif.
    public void Sortie()
    {
        if (!isActiveAndEnabled || sortie != null) return;
        sortie = StartCoroutine(SortieCoroutine());
    }

    // Étapes : les intervieweurs se lèvent -> le candidat se lève -> au revoir à voix haute
    // -> demi-tour (165°) -> quelques pas pendant le fondu au noir -> ApresSortie().
    private IEnumerator SortieCoroutine()
    {
        PreparerInterface();
        passer = false;
        GameObject[] presents = IntegrationScene3D.IntervieweursPresents();

        foreach (GameObject g in presents)
            Lever(g);

        // Le candidat se lève
        yield return Bouger(Vector3.zero, new Vector3(0f, hauteurDebout, 0f), Vector2.zero, Vector2.zero, 1.3f);

        GameObject parleur = presents.Length > 0 ? presents[Random.Range(0, presents.Length)] : null;
        yield return Dire(parleur, DialogueEntrevue.AuRevoir());

        // Il se tourne vers la sortie et marche ; l'image s'assombrit
        Vector3 debut = new Vector3(0f, hauteurDebout, 0f);
        float demiTour = 165f;
        for (float t = 0f; t < 2f; t += Time.deltaTime)
        {
            float u = Mathf.SmoothStep(0f, 1f, t / 2f);
            CameraVivante.RotationScenario = new Vector2(0f, demiTour * u);
            yield return null;
        }
        // Après le demi-tour, on marche vers l'arrière de la caméra d'origine (-z, ce qui est maintenant devant
        // le candidat), au plus 1.2 m et moins s'il y a un mur. Le fondu au noir tourne en parallèle
        // (StartCoroutine sans attendre sa fin).
        Camera cam = CameraAffichee();
        float avance = Mathf.Min(1.2f, DistanceLibre(cam, -1f));
        StartCoroutine(Fondu(0f, 1f, 1.6f));
        for (float t = 0f; t < 1.6f; t += Time.deltaTime)
        {
            float u = t / 1.6f;
            float pas = Mathf.Sin(t * Mathf.PI * 2f * 1.8f) * 0.018f;
            CameraVivante.DecalageScenario = debut + new Vector3(0f, pas, -avance * u);
            yield return null;
        }

        SortieTerminee = true;
        sortie = null;
        if (ApresSortie != null) ApresSortie();
    }

    // ---------------- Remise à zéro ----------------

    // Appelée quand on quitte l'entrevue (ou au début d'une nouvelle) : tout revient comme avant
    public void Reinitialiser()
    {
        if (sortie != null) { StopCoroutine(sortie); sortie = null; }
        CameraVivante.DecalageScenario = Vector3.zero;
        CameraVivante.RotationScenario = Vector2.zero;
        RasseoirTout();
        debout.Clear();
        if (voile != null) voile.style.opacity = 0f;
        if (texteVoile != null) texteVoile.style.display = DisplayStyle.None;
        MontrerPasser(false);
        SortieTerminee = false;
    }

    // L'écran d'entrevue est caché ou détruit : on ne laisse rien en plan (caméra, intervieweurs debout, voile)
    private void OnDisable()
    {
        Reinitialiser();
    }

    // ---------------- Outils ----------------

    // Fait lever un intervieweur (trigger "Standing" de son controller) et le note dans "debout"
    private void Lever(GameObject g)
    {
        Animator a = AnimatorDe(g);
        if (a == null) return;   // pas de controller avec "Standing"/"Sitting" : il reste assis
        a.ResetTrigger(TriggerSAsseoir);
        a.SetTrigger(TriggerSeLever);
        if (!debout.Contains(a)) debout.Add(a);
    }

    // Animator de l'intervieweur, seulement si son controller a les triggers "Standing" et "Sitting"
    private static Animator AnimatorDe(GameObject g)
    {
        if (g == null) return null;
        Animator a = g.GetComponentInChildren<Animator>();
        if (a == null || !a.isActiveAndEnabled || a.runtimeAnimatorController == null) return null;
        bool lever = false, asseoir = false;
        foreach (AnimatorControllerParameter p in a.parameters)
        {
            if (p.nameHash == TriggerSeLever) lever = true;
            if (p.nameHash == TriggerSAsseoir) asseoir = true;
        }
        return lever && asseoir ? a : null;
    }

    // true quand l'intervieweur est dans un état assis de son controller (tag "Seated") et pas en transition
    private static bool EstAssis(Animator a)
    {
        return !a.IsInTransition(0) && a.GetCurrentAnimatorStateInfo(0).IsTag("Seated");
    }

    // Remet tout de suite tous les intervieweurs dans l'état de départ de leur controller ("Sitting Idle")
    // (fin d'entrevue, "Skip", changement de salle). Rebind() efface aussi les triggers en attente.
    private void RasseoirTout()
    {
        foreach (GameObject g in IntegrationScene3D.IntervieweursPresents())
        {
            Animator a = AnimatorDe(g);
            if (a == null || EstAssis(a)) continue;
            a.Rebind();
            a.Update(0f);
        }
    }

    // Lit une phrase avec la voix de l'intervieweur (ou attend un peu s'il n'y a pas de voix).
    // La synthèse vocale est asynchrone (Task) : on attend qu'elle finisse, au plus 15 s,
    // ou qu'on clique sur "Skip" (la voix est alors coupée).
    private IEnumerator Dire(GameObject qui, string texte)
    {
        if (passer || string.IsNullOrEmpty(texte)) yield break;

        S_Controler2 voix = FindAnyObjectByType<S_Controler2>();
        if (voix == null || qui == null)
        {
            yield return new WaitForSeconds(1.5f);
            yield break;
        }

        Task lecture = voix.SpeakForInterviewerAsync(qui, texte);
        float limite = 15f;
        while (!lecture.IsCompleted && !passer && limite > 0f)
        {
            limite -= Time.deltaTime;
            yield return null;
        }
        if (passer) voix.StopInterviewSpeech();
        if (lecture.IsFaulted)
            Debug.LogWarning("[Scenario] Phrase non lue : " + lecture.Exception.GetBaseException().Message);
        yield return new WaitForSeconds(passer ? 0f : 0.3f);
    }

    // Déplace la caméra du candidat de "de" à "vers" (mètres, voir CameraVivante.DecalageScenario) en "duree" s.
    // La rotation va de rotDe à rotMilieu puis revient (sin(u * PI) : 0 -> 1 -> 0) : un mouvement de tête
    // qui accompagne le geste de s'asseoir ou de se lever.
    private IEnumerator Bouger(Vector3 de, Vector3 vers, Vector2 rotDe, Vector2 rotMilieu, float duree)
    {
        for (float t = 0f; t < duree && !passer; t += Time.deltaTime)
        {
            float u = Mathf.SmoothStep(0f, 1f, t / duree);
            CameraVivante.DecalageScenario = Vector3.Lerp(de, vers, u);
            CameraVivante.RotationScenario = Vector2.Lerp(rotDe, rotMilieu, Mathf.Sin(u * Mathf.PI));   // petit mouvement de tête en s'asseyant
            yield return null;
        }
        CameraVivante.DecalageScenario = passer ? Vector3.zero : vers;
    }

    // Opacité du voile noir de "de" à "vers" (0 = transparent, 1 = noir) en "duree" secondes
    private IEnumerator Fondu(float de, float vers, float duree)
    {
        if (voile == null) yield break;
        for (float t = 0f; t < duree; t += Time.deltaTime)
        {
            voile.style.opacity = Mathf.Lerp(de, vers, t / duree);
            yield return null;
        }
        voile.style.opacity = vers;
    }

    private float VoileOpacite()
    {
        return voile != null ? voile.resolvedStyle.opacity : 0f;
    }

    // Distance libre derrière (sens = -1) ou devant (+1) la caméra, à hauteur des yeux debout
    private float DistanceLibre(Camera cam, float sens)
    {
        if (cam == null) return 0f;
        Vector3 devant = cam.transform.forward;
        devant.y = 0f;
        if (devant.sqrMagnitude < 0.0001f) return 0f;
        devant.Normalize();
        Vector3 depart = cam.transform.position + Vector3.up * hauteurDebout;
        if (Physics.Raycast(depart, devant * sens, out RaycastHit hit, distanceEntree + 0.5f, ~0, QueryTriggerInteraction.Ignore))
            return Mathf.Clamp(hit.distance - 0.5f, 0f, distanceEntree);
        return distanceEntree;
    }

    // Caméra de la salle tirée au sort (choisie par IntegrationScene3D)
    private Camera CameraAffichee()
    {
        IntegrationScene3D scene3D = GetComponent<IntegrationScene3D>();
        return scene3D != null ? scene3D.CameraAffichee : null;
    }

    // Voile noir + bouton "Skip" posés sur la vue 3D (créés par le code, pas besoin de toucher au UXML)
    private void PreparerInterface()
    {
        if (voile != null) return;
        UIDocument doc = GetComponent<UIDocument>();
        VisualElement vue = doc != null ? doc.rootVisualElement?.Q<VisualElement>("Viewport3D") : null;
        if (vue == null) return;

        voile = new VisualElement { name = "VoileScenario", pickingMode = PickingMode.Ignore };
        voile.style.position = Position.Absolute;
        voile.style.left = 0; voile.style.top = 0; voile.style.right = 0; voile.style.bottom = 0;
        voile.style.backgroundColor = Color.black;
        voile.style.opacity = 0f;
        voile.style.alignItems = Align.Center;
        voile.style.justifyContent = Justify.Center;

        texteVoile = new Label { pickingMode = PickingMode.Ignore };
        texteVoile.style.color = Color.white;
        texteVoile.style.fontSize = 20;
        texteVoile.style.whiteSpace = WhiteSpace.Normal;
        texteVoile.style.unityTextAlign = TextAnchor.MiddleCenter;
        texteVoile.style.maxWidth = Length.Percent(80);
        texteVoile.style.display = DisplayStyle.None;
        voile.Add(texteVoile);
        vue.Add(voile);

        boutonPasser = new Button(() => passer = true) { name = "BoutonPasserScenario", text = "Skip" };
        boutonPasser.style.position = Position.Absolute;
        boutonPasser.style.right = 16; boutonPasser.style.bottom = 16;
        boutonPasser.style.backgroundColor = new Color(0.12f, 0.23f, 0.40f);
        boutonPasser.style.color = Color.white;
        boutonPasser.style.fontSize = 15;
        boutonPasser.style.paddingLeft = 18; boutonPasser.style.paddingRight = 18;
        boutonPasser.style.paddingTop = 8; boutonPasser.style.paddingBottom = 8;
        boutonPasser.style.borderTopWidth = 0; boutonPasser.style.borderBottomWidth = 0;
        boutonPasser.style.borderLeftWidth = 0; boutonPasser.style.borderRightWidth = 0;
        boutonPasser.style.borderTopLeftRadius = 8; boutonPasser.style.borderTopRightRadius = 8;
        boutonPasser.style.borderBottomLeftRadius = 8; boutonPasser.style.borderBottomRightRadius = 8;
        boutonPasser.style.display = DisplayStyle.None;
        vue.Add(boutonPasser);
    }

    private void MontrerPasser(bool visible)
    {
        if (boutonPasser != null)
            boutonPasser.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }
}

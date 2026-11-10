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
public class ScenarioEntrevue : MonoBehaviour
{
    [SerializeField] private float hauteurDebout = 0.45f;     // différence entre les yeux debout et assis (m)
    [SerializeField] private float distanceEntree = 2.4f;     // distance de marche maximale avant la chaise (m)
    [SerializeField] private float vitesseMarche = 1.1f;      // m/s

    private VisualElement voile;        // fondu au noir sur la vue 3D
    private Label texteVoile;
    private Button boutonPasser;
    private bool passer;
    private Coroutine sortie;
    private readonly List<PostureIntervieweur> debout = new List<PostureIntervieweur>();

    public bool SortieTerminee { get; private set; }

    // Appelée quand le candidat est sorti de la salle (EntrevueController affiche alors la carte de fin)
    public System.Action ApresSortie;

    // ---------------- Entrée ----------------

    public IEnumerator Entree()
    {
        Reinitialiser();
        PreparerInterface();
        passer = false;
        SortieTerminee = false;

        Camera cam = CameraAffichee();
        GameObject[] presents = IntegrationScene3D.IntervieweursPresents();
        AnimationsEntrevue clips = AnimationsEntrevue.Charger();

        // Distance libre derrière la chaise (on ne traverse pas un mur)
        float recul = DistanceLibre(cam, -1f);
        Debug.Log("[Scenario] Entrée : " + recul.ToString("0.0") + " m de marche, " + presents.Length + " intervieweur(s).");

        CameraVivante.DecalageScenario = new Vector3(0f, hauteurDebout, -recul);
        CameraVivante.RotationScenario = Vector2.zero;
        MontrerPasser(true);
        yield return Fondu(1f, 0f, 0.6f);

        // Les intervieweurs se lèvent quand le candidat entre
        if (clips != null)
            foreach (GameObject g in presents)
                Lever(g, clips.DeboutVersAssis);

        // Le candidat marche jusqu'à sa chaise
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

        // Tout le monde s'assoit
        if (clips != null)
            foreach (PostureIntervieweur p in debout)
                p.SAsseoir(clips.DeboutVersAssis);
        yield return Bouger(new Vector3(0f, hauteurDebout, 0f), Vector3.zero, Vector2.zero, new Vector2(4f, 0f), 1.3f);
        CameraVivante.RotationScenario = Vector2.zero;

        // Attendre la fin de "s'asseoir", puis rendre la main à l'animation assise d'origine
        float attente = 0f;
        while (!passer && attente < 3f && debout.Exists(p => p != null && !p.Termine))
        {
            attente += Time.deltaTime;
            yield return null;
        }
        Assis();
        MontrerPasser(false);
        if (passer) yield return Fondu(VoileOpacite(), 0f, 0.3f);
    }

    // ---------------- Sortie ----------------

    // Appelée après la conclusion de l'intervieweur
    public void Sortie()
    {
        if (!isActiveAndEnabled || sortie != null) return;
        sortie = StartCoroutine(SortieCoroutine());
    }

    private IEnumerator SortieCoroutine()
    {
        PreparerInterface();
        passer = false;
        AnimationsEntrevue clips = AnimationsEntrevue.Charger();
        GameObject[] presents = IntegrationScene3D.IntervieweursPresents();

        if (clips != null)
            foreach (GameObject g in presents)
                Lever(g, clips.DeboutVersAssis);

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
        foreach (PostureIntervieweur p in FindObjectsByType<PostureIntervieweur>(FindObjectsSortMode.None))
            p.RevenirTout();
        debout.Clear();
        if (voile != null) voile.style.opacity = 0f;
        if (texteVoile != null) texteVoile.style.display = DisplayStyle.None;
        MontrerPasser(false);
        SortieTerminee = false;
    }

    private void OnDisable()
    {
        Reinitialiser();
    }

    // ---------------- Outils ----------------

    private void Lever(GameObject g, AnimationClip clip)
    {
        if (g == null || clip == null) return;
        PostureIntervieweur p = PostureIntervieweur.De(g);
        if (!p.Disponible) return;   // squelette non humanoïde : il reste assis
        p.SeLever(clip);
        if (!debout.Contains(p)) debout.Add(p);
    }

    private void Assis()
    {
        foreach (PostureIntervieweur p in debout)
            if (p != null) p.Revenir();
        debout.Clear();
    }

    // Lit une phrase avec la voix de l'intervieweur (ou attend un peu s'il n'y a pas de voix)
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

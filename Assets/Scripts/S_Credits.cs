using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Home screen (scene Credits): animated intro, then the Student / Teacher choice,
// a transition screen, and the About / Help / Quit buttons.
[RequireComponent(typeof(UIDocument))]
public class S_Credits : MonoBehaviour
{
    [Header("Nom de l'app")]
    [SerializeField] private string nomApp = "Interv_You";
    [SerializeField] private string partieAccent = "You";   // partie du nom en couleur

    [Header("Timing")]
    [SerializeField] private float pauseApresSlogan = 0.9f;  // temps où l'intro reste affichée une fois complète
    [SerializeField] private float dureeTransition = 1.6f;   // durée minimum de l'écran de transition

    [Header("Scènes")]
    [SerializeField] private string sceneEtudiant = "Parcours_Etudiant";
    [SerializeField] private string sceneEnseignant = "Parcours_Enseignant";

    private VisualElement root;
    private VisualElement ecranLogo, ecranChoix, ecranTransition;
    private VisualElement conteneurLettres, curseur;
    private List<VisualElement> points;
    private CreditsAboutPanel aPropos;

    private bool passer;          // le joueur a cliqué : on saute l'animation
    private bool introTerminee;   // pour arrêter la pulsation du halo
    private bool arretCurseur;
    private bool enChargement;

    private void OnEnable()
    {
        root = GetComponent<UIDocument>().rootVisualElement;
        ecranLogo = root.Q("ecran-logo");
        ecranChoix = root.Q("ecran-choix");
        ecranTransition = root.Q("ecran-transition");
        conteneurLettres = root.Q("titre-lettres");
        points = root.Q("transition-points").Query<VisualElement>(className: "point").ToList();

        BrancherCarte(root.Q("btn-etudiant"), true);
        BrancherCarte(root.Q("btn-enseignant"), false);

        // « About », « Help » (étudiant et enseignant, sans se connecter) et « Quit »
        aPropos = new CreditsAboutPanel(root);
        root.Q<Button>("btn-about").clicked += () => { if (!enChargement) aPropos.Open(); };
        root.Q<Button>("btn-help").clicked += () => { if (!enChargement) HelpWindow.Open(root, HelpWindow.Audience.Student, bothTabs: true); };
        root.Q<Button>("btn-quit").clicked += Quitter;
        root.RegisterCallback<PointerDownEvent>(OnClicEcran);

        // Départ : on voit seulement le fond et l'intro
        ecranLogo.style.display = DisplayStyle.Flex;
        ecranChoix.style.display = DisplayStyle.None;
        ecranTransition.style.display = DisplayStyle.None;
        StartCoroutine(Sequence());
    }

    private void OnDisable()
    {
        root?.UnregisterCallback<PointerDownEvent>(OnClicEcran);
        StopAllCoroutines();
    }

    // Un clic pendant l'intro = on saute l'animation
    private void OnClicEcran(PointerDownEvent evt) => passer = true;

    private void Quitter()
    {
        if (enChargement) return;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // Une carte = un VisualElement cliquable (clic + petit effet d'appui)
    private void BrancherCarte(VisualElement carte, bool etudiant)
    {
        carte.RegisterCallback<ClickEvent>(evt => Choisir(etudiant));
        carte.RegisterCallback<PointerDownEvent>(evt => carte.AddToClassList("appui"));
        carte.RegisterCallback<PointerUpEvent>(evt => carte.RemoveFromClassList("appui"));
        carte.RegisterCallback<PointerLeaveEvent>(evt => carte.RemoveFromClassList("appui"));
    }

    // Attend X secondes, mais s'arrête tout de suite si le joueur clique
    private IEnumerator Attendre(float secondes)
    {
        for (float temps = 0f; temps < secondes && !passer; temps += Time.unscaledDeltaTime)
            yield return null;
    }

    private void Montrer(string nom, string classe = "visible") => root.Q(nom).AddToClassList(classe);

    // ---------------- 1. Intro puis choix ----------------

    private IEnumerator Sequence()
    {
        // 2 images d'attente : Unity doit calculer les styles de départ, sinon pas de transition
        yield return null;
        yield return null;

        // Fond + logo qui apparaissent (fondu + léger zoom)
        Montrer("fond");
        StartCoroutine(PulserLueur());
        yield return Attendre(0.5f);
        Montrer("lueur-logo");
        Montrer("logo-app");
        yield return Attendre(1.5f);

        // Le logo monte pour laisser la place au nom
        Montrer("logo-zone", "haut");
        yield return Attendre(0.6f);

        // Le nom s'écrit lettre par lettre, avec un curseur qui clignote
        Montrer("barre-piste");
        Montrer("barre-remplissage", "plein");
        yield return EcrireNom();

        // Le slogan arrive mot par mot
        yield return Attendre(0.15f);
        foreach (VisualElement mot in root.Query<VisualElement>(className: "slogan-mot").ToList())
        {
            mot.AddToClassList("visible");
            yield return Attendre(0.3f);
        }
        yield return Attendre(pauseApresSlogan);

        // L'intro monte en s'estompant, puis les choix arrivent
        introTerminee = true;
        Montrer("intro-bloc", "sortie");
        yield return new WaitForSeconds(0.6f);

        ecranLogo.style.display = DisplayStyle.None;
        ecranChoix.style.display = DisplayStyle.Flex;
        yield return null;
        yield return null;

        Montrer("entete");
        yield return new WaitForSeconds(0.25f);
        Montrer("sous-slogan");
        yield return new WaitForSeconds(0.2f);
        Montrer("entree-etudiant");
        yield return new WaitForSeconds(0.22f);          // petit décalage entre les deux cartes
        Montrer("entree-enseignant");
        yield return new WaitForSeconds(0.4f);
        Montrer("pied");
    }

    private IEnumerator EcrireNom()
    {
        conteneurLettres.Clear();

        // Le curseur reste toujours le dernier enfant : les lettres sont insérées avant lui
        curseur = new VisualElement { pickingMode = PickingMode.Ignore };
        curseur.AddToClassList("curseur");
        conteneurLettres.Add(curseur);
        arretCurseur = false;
        StartCoroutine(ClignoterCurseur());

        int debutAccent = nomApp.EndsWith(partieAccent) ? nomApp.Length - partieAccent.Length : nomApp.Length;
        for (int i = 0; i < nomApp.Length; i++)
        {
            Label lettre = new Label(nomApp[i].ToString()) { pickingMode = PickingMode.Ignore };
            lettre.AddToClassList("lettre");
            if (i >= debutAccent)
                lettre.AddToClassList("lettre-accent");
            conteneurLettres.Insert(conteneurLettres.childCount - 1, lettre);

            yield return null;                       // 1 image pour que la transition démarre
            lettre.AddToClassList("visible");
            yield return Attendre(i + 1 == debutAccent ? 0.25f : 0.075f); // petite pause avant "You"
        }

        yield return Attendre(0.35f);
        arretCurseur = true;                         // le curseur arrête de clignoter et disparaît
        curseur.AddToClassList("cache");
    }

    private IEnumerator ClignoterCurseur()
    {
        while (!arretCurseur)
        {
            curseur.ToggleInClassList("cache");
            yield return new WaitForSecondsRealtime(0.45f);
        }
        curseur.AddToClassList("cache");
    }

    // Le halo derrière le logo "respire" doucement
    private IEnumerator PulserLueur()
    {
        VisualElement lueur = root.Q("lueur-logo");
        while (!introTerminee)
        {
            lueur.ToggleInClassList("grand");
            yield return new WaitForSecondsRealtime(2.4f);
        }
    }

    // ---------------- 2. Choix -> transition -> scène ----------------

    private void Choisir(bool etudiant)
    {
        if (enChargement || aPropos.IsOpen || HelpWindow.IsOpen) return;

        string nomScene = etudiant ? sceneEtudiant : sceneEnseignant;
        if (!Application.CanStreamedLevelBeLoaded(nomScene))
        {
            Debug.LogWarning($"La scène '{nomScene}' n'est pas dans Build Settings.");
            return;
        }

        enChargement = true;
        StartCoroutine(Transition(etudiant, nomScene));
    }

    private IEnumerator Transition(bool etudiant, string nomScene)
    {
        // Les cartes et l'en-tête s'estompent
        ecranChoix.AddToClassList("sortie");
        yield return new WaitForSeconds(0.45f);
        ecranChoix.style.display = DisplayStyle.None;

        // Écran de transition aux couleurs du parcours choisi
        root.Q("transition-icone").AddToClassList(etudiant ? "etudiant" : "enseignant");
        if (!etudiant) root.Q("transition-cercle").AddToClassList("enseignant");
        root.Q<Label>("transition-titre").text = etudiant ? "Student space" : "Teacher space";
        root.Q<Label>("transition-texte").text = etudiant ? "Your future starts today." : "Let's guide your students to success.";

        ecranTransition.style.display = DisplayStyle.Flex;
        yield return null;
        yield return null;

        Montrer("transition-cercle");
        yield return new WaitForSeconds(0.3f);
        Montrer("transition-titre");
        yield return new WaitForSeconds(0.15f);
        Montrer("transition-texte");
        yield return new WaitForSeconds(0.2f);
        Montrer("transition-points");

        // On charge la scène pendant l'animation, et on l'active quand c'est prêt
        AsyncOperation chargement = SceneManager.LoadSceneAsync(nomScene);
        chargement.allowSceneActivation = false;
        float debut = Time.unscaledTime;
        while (chargement.progress < 0.9f || Time.unscaledTime - debut < dureeTransition)
        {
            int actif = (int)((Time.unscaledTime - debut) / 0.3f) % Mathf.Max(1, points.Count);
            for (int i = 0; i < points.Count; i++)
                points[i].EnableInClassList("actif", i == actif);
            yield return null;
        }
        chargement.allowSceneActivation = true;
    }
}

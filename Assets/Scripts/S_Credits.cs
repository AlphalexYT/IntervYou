using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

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
    private VisualElement fond;
    private VisualElement ecranLogo, ecranChoix, ecranTransition;
    private VisualElement introBloc, logoZone, logoApp, lueurLogo;
    private VisualElement conteneurLettres, curseur, barrePiste, barreRemplissage;
    private VisualElement entete, entreeEtudiant, entreeEnseignant;
    private VisualElement carteEtudiant, carteEnseignant;
    private VisualElement transitionCercle, transitionIcone, transitionPoints;
    private Label sousSlogan, pied, transitionTitre, transitionTexte;
    private List<VisualElement> motsSlogan;
    private List<VisualElement> points;

    private bool passer;          // le joueur a cliqué : on saute l'animation
    private bool introTerminee;   // pour arrêter le clignotement / la pulsation
    private bool enChargement;

    // Boutons « About », « Help » et « Quit » de l'écran de choix
    private CreditsAboutPanel aPropos;
    private Button boutonAPropos, boutonAide, boutonQuitter;

    private void OnEnable()
    {
        root = GetComponent<UIDocument>().rootVisualElement;

        fond = root.Q<VisualElement>("fond");
        ecranLogo = root.Q<VisualElement>("ecran-logo");
        ecranChoix = root.Q<VisualElement>("ecran-choix");
        ecranTransition = root.Q<VisualElement>("ecran-transition");
        introBloc = root.Q<VisualElement>("intro-bloc");
        logoZone = root.Q<VisualElement>("logo-zone");
        logoApp = root.Q<VisualElement>("logo-app");
        lueurLogo = root.Q<VisualElement>("lueur-logo");
        conteneurLettres = root.Q<VisualElement>("titre-lettres");
        barrePiste = root.Q<VisualElement>("barre-piste");
        barreRemplissage = root.Q<VisualElement>("barre-remplissage");
        motsSlogan = root.Query<VisualElement>(className: "slogan-mot").ToList();

        entete = root.Q<VisualElement>("entete");
        sousSlogan = root.Q<Label>("sous-slogan");
        pied = root.Q<Label>("pied");
        entreeEtudiant = root.Q<VisualElement>("entree-etudiant");
        entreeEnseignant = root.Q<VisualElement>("entree-enseignant");
        carteEtudiant = root.Q<VisualElement>("btn-etudiant");
        carteEnseignant = root.Q<VisualElement>("btn-enseignant");

        transitionCercle = root.Q<VisualElement>("transition-cercle");
        transitionIcone = root.Q<VisualElement>("transition-icone");
        transitionTitre = root.Q<Label>("transition-titre");
        transitionTexte = root.Q<Label>("transition-texte");
        transitionPoints = root.Q<VisualElement>("transition-points");
        points = transitionPoints != null ? transitionPoints.Query<VisualElement>(className: "point").ToList() : new List<VisualElement>();

        if (ecranLogo == null || ecranChoix == null || ecranTransition == null || carteEtudiant == null || carteEnseignant == null
            || entreeEtudiant == null || entreeEnseignant == null || transitionCercle == null || transitionIcone == null
            || transitionTitre == null || transitionTexte == null || transitionPoints == null)
        {
            Debug.LogWarning("[Credits] Éléments manquants dans le UXML : vérifie que le UXML est bien la nouvelle version (ecran-logo, ecran-choix, ecran-transition, btn-etudiant, btn-enseignant...).");
            return;
        }

        BrancherCarte(carteEtudiant, true);
        BrancherCarte(carteEnseignant, false);
        BrancherActions();
        root.RegisterCallback<PointerDownEvent>(OnClicEcran);

        // Départ : on voit seulement le fond et l'intro
        ecranLogo.style.display = DisplayStyle.Flex;
        ecranChoix.style.display = DisplayStyle.None;
        ecranTransition.style.display = DisplayStyle.None;

        StartCoroutine(Sequence());
    }

    private void OnDisable()
    {
        if (root != null)
            root.UnregisterCallback<PointerDownEvent>(OnClicEcran);
        StopAllCoroutines();
    }

    // Un clic pendant l'intro = on saute l'animation
    private void OnClicEcran(PointerDownEvent evt)
    {
        passer = true;
    }

    // « About » ouvre la fenêtre À propos ; « Quit » ferme l'application
    private void BrancherActions()
    {
        if (aPropos == null)
            aPropos = new CreditsAboutPanel(root);
        boutonAPropos = root.Q<Button>("btn-about");
        boutonQuitter = root.Q<Button>("btn-quit");
        if (boutonAPropos != null)
        {
            boutonAPropos.clicked -= OuvrirAPropos;
            boutonAPropos.clicked += OuvrirAPropos;
        }
        if (boutonQuitter != null)
        {
            boutonQuitter.clicked -= Quitter;
            boutonQuitter.clicked += Quitter;
        }
        // « Help » : centre d'aide (étudiant et enseignant), consultable sans se connecter
        boutonAide = root.Q<Button>("btn-help");
        if (boutonAide != null)
        {
            boutonAide.clicked -= OuvrirAide;
            boutonAide.clicked += OuvrirAide;
        }
        else
            Debug.LogWarning("[HELP] Credits: button 'btn-help' not found in Creditslayout.uxml (old version of the file?).");

        // DIAGNOSTIC: a press over the Help button says which element really received it
        // (if it is not the button, something invisible covers it and blocks the click).
        root.RegisterCallback<PointerDownEvent>(evt =>
        {
            if (boutonAide == null || !boutonAide.worldBound.Contains(evt.position)) return;
            VisualElement picked = root.panel?.Pick(evt.position);
            Debug.Log("[HELP] Credits: press over Help. Element under the pointer: "
                + (picked == null ? "none" : picked.GetType().Name + " '" + picked.name + "'")
                + (picked == boutonAide || (picked != null && boutonAide.Contains(picked)) ? " (the Help button: OK)" : " (NOT the Help button: something covers it)"));
        }, TrickleDown.TrickleDown);
    }

    private void OuvrirAPropos()
    {
        if (!enChargement)
            aPropos?.Open();
    }

    private void OuvrirAide()
    {
        if (enChargement)
        {
            Debug.Log("[HELP] Credits: Help clicked while a space is loading: ignored.");
            return;
        }
        // Home screen: the only place where both helps are offered (two tabs)
        HelpWindow.Open(root, HelpWindow.Audience.Student, "home screen (Credits)", bothTabs: true);
    }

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
        float temps = 0f;
        while (temps < secondes && !passer)
        {
            temps += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    // ---------------- 1. Intro puis choix ----------------

    private IEnumerator Sequence()
    {
        // 2 images d'attente : Unity doit calculer les styles de départ, sinon pas de transition
        yield return null;
        yield return null;

        // Fond + logo qui apparaissent (fondu + léger zoom)
        if (fond != null) fond.AddToClassList("visible");
        StartCoroutine(PulserLueur());
        yield return Attendre(0.5f);

        if (lueurLogo != null) lueurLogo.AddToClassList("visible");
        if (logoApp != null) logoApp.AddToClassList("visible");
        yield return Attendre(1.5f);

        // Le logo monte pour laisser la place au nom
        if (logoZone != null) logoZone.AddToClassList("haut");
        yield return Attendre(0.6f);

        // Le nom s'écrit lettre par lettre, avec un curseur qui clignote
        if (barrePiste != null) barrePiste.AddToClassList("visible");
        if (barreRemplissage != null) barreRemplissage.AddToClassList("plein");
        yield return EcrireNom();

        // Le slogan arrive mot par mot
        yield return Attendre(0.15f);
        foreach (VisualElement mot in motsSlogan)
        {
            mot.AddToClassList("visible");
            yield return Attendre(0.3f);
        }

        yield return Attendre(pauseApresSlogan);

        // L'intro monte en s'estompant, puis les choix arrivent
        introTerminee = true;
        if (introBloc != null) introBloc.AddToClassList("sortie");
        yield return new WaitForSeconds(0.6f);

        ecranLogo.style.display = DisplayStyle.None;
        ecranChoix.style.display = DisplayStyle.Flex;
        yield return null;
        yield return null;

        if (entete != null) entete.AddToClassList("visible");
        yield return new WaitForSeconds(0.25f);
        if (sousSlogan != null) sousSlogan.AddToClassList("visible");
        yield return new WaitForSeconds(0.2f);
        entreeEtudiant.AddToClassList("visible");
        yield return new WaitForSeconds(0.22f);          // petit décalage entre les deux cartes
        entreeEnseignant.AddToClassList("visible");
        yield return new WaitForSeconds(0.4f);
        if (pied != null) pied.AddToClassList("visible");
    }

    private IEnumerator EcrireNom()
    {
        if (conteneurLettres == null) yield break;
        conteneurLettres.Clear();

        // Le curseur reste toujours le dernier enfant : les lettres sont insérées avant lui
        curseur = new VisualElement();
        curseur.AddToClassList("curseur");
        curseur.pickingMode = PickingMode.Ignore;
        conteneurLettres.Add(curseur);
        arretCurseur = false;
        StartCoroutine(ClignoterCurseur());

        int debutAccent = nomApp.EndsWith(partieAccent) ? nomApp.Length - partieAccent.Length : nomApp.Length;

        for (int i = 0; i < nomApp.Length; i++)
        {
            Label lettre = new Label(nomApp[i].ToString());
            lettre.AddToClassList("lettre");
            if (i >= debutAccent)
                lettre.AddToClassList("lettre-accent");
            lettre.pickingMode = PickingMode.Ignore;
            conteneurLettres.Insert(conteneurLettres.childCount - 1, lettre);

            yield return null;                       // 1 image pour que la transition démarre
            lettre.AddToClassList("visible");

            // petite pause avant "You"
            yield return Attendre(i + 1 == debutAccent ? 0.25f : 0.075f);
        }

        yield return Attendre(0.35f);
        arretCurseur = true;                         // le curseur arrête de clignoter et disparaît
        curseur.AddToClassList("cache");
    }

    private bool arretCurseur;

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
        while (!introTerminee)
        {
            if (lueurLogo != null) lueurLogo.ToggleInClassList("grand");
            yield return new WaitForSecondsRealtime(2.4f);
        }
    }

    // ---------------- 2. Choix -> transition -> scène ----------------

    private void Choisir(bool etudiant)
    {
        if (enChargement || (aPropos != null && aPropos.IsOpen) || HelpWindow.IsOpen) return;

        string nomScene = etudiant ? sceneEtudiant : sceneEnseignant;
        if (!Application.CanStreamedLevelBeLoaded(nomScene))
        {
            Debug.LogWarning($"La scène '{nomScene}' n'existe pas encore ou n'est pas dans Build Settings.");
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
        string theme = etudiant ? "etudiant" : "enseignant";
        transitionIcone.AddToClassList(theme);
        if (!etudiant) transitionCercle.AddToClassList("enseignant");
        transitionTitre.text = etudiant ? "Student space" : "Teacher space";
        transitionTexte.text = etudiant ? "Your future starts today." : "Let's guide your students to success.";

        ecranTransition.style.display = DisplayStyle.Flex;
        yield return null;
        yield return null;

        transitionCercle.AddToClassList("visible");
        yield return new WaitForSeconds(0.3f);
        transitionTitre.AddToClassList("visible");
        yield return new WaitForSeconds(0.15f);
        transitionTexte.AddToClassList("visible");
        yield return new WaitForSeconds(0.2f);
        transitionPoints.AddToClassList("visible");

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

using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;

// Gère toute la navigation du parcours étudiant.
// On glisse les 6 UIDocument dans les cases de l'inspecteur Unity.
public class NavigationEtudiant : MonoBehaviour
{
    public UIDocument ecranConnexion;
    public UIDocument ecranInscription;
    public UIDocument ecranTableauBord;
    public UIDocument ecranSalleAttente;
    public UIDocument ecranHistorique;
    public UIDocument ecranEntrevue;

    private EtudiantAuthService authEtudiant;

    private void Start()
    {
        authEtudiant = new EtudiantAuthService();

        // --- Diagnostic : état de chaque écran ---
        foreach (var e in new[] { ecranConnexion, ecranInscription, ecranTableauBord, ecranSalleAttente, ecranHistorique, ecranEntrevue })
        {
            if (e == null) { Debug.LogWarning("[NAV] champ vide"); continue; }
            Debug.Log("[NAV] " + e.name
                + " | actif=" + e.gameObject.activeInHierarchy
                + " | composant=" + e.enabled
                + " | source=" + (e.visualTreeAsset != null)
                + " | panel=" + (e.panelSettings != null)
                + " | root=" + (e.rootVisualElement != null));
        }

        // Au démarrage : seulement la connexion
        Afficher(ecranConnexion);
        Cacher(ecranInscription);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Cacher(ecranHistorique);
        Cacher(ecranEntrevue);

        // --- Écran de connexion ---
        var racineConnexion = Racine(ecranConnexion);
        if (racineConnexion != null)
        {
            Button boutonConnexion = racineConnexion.Q<Button>("BoutonConnexion");
            if (boutonConnexion != null)
                boutonConnexion.clicked += Connexion;

            Button boutonRetour = racineConnexion.Q<Button>("BoutonRetour");
            if (boutonRetour != null)
                boutonRetour.clicked += RetourAccueil;

            Label lienInscription = racineConnexion.Q<Label>("LienInscription");
            if (lienInscription != null)
                lienInscription.RegisterCallback<ClickEvent>(evt => AfficherInscription());
        }

        // --- Écran d'inscription ---
        var racineInscription = Racine(ecranInscription);
        if (racineInscription != null)
        {
            Button boutonCreer = racineInscription.Q<Button>("BoutonCreer");
            if (boutonCreer != null)
                boutonCreer.clicked += Inscrire;

            Label lienConnexion = racineInscription.Q<Label>("LienConnexion");
            if (lienConnexion != null)
                lienConnexion.RegisterCallback<ClickEvent>(evt => AfficherConnexion());
        }

        // --- Menus des écrans internes ---
        BrancherMenus(ecranTableauBord);
        BrancherMenus(ecranSalleAttente);
        BrancherMenus(ecranHistorique);

        // Bouton "Commencer l'entrevue" (dans la salle d'attente)
        var racineSalle = Racine(ecranSalleAttente);
        if (racineSalle != null)
        {
            Button boutonCommencer = racineSalle.Q<Button>("BoutonCommencerEntrevue");
            if (boutonCommencer != null)
                boutonCommencer.clicked += AllerALEntrevue;
        }

        // Bouton "Quitter" (dans l'entrevue)
        var racineEntrevue = Racine(ecranEntrevue);
        if (racineEntrevue != null)
        {
            Button boutonQuitter = racineEntrevue.Q<Button>("BoutonQuitter");
            if (boutonQuitter != null)
                boutonQuitter.clicked += AllerAuTableauBord;
            else
                Debug.LogWarning("[NAV] BoutonQuitter introuvable dans EcranEntrevue");
        }

        // Bouton "Commencer" d'un devoir dans le tableau de bord
        TableauBordController.OnCommencerDevoir += SurCommencerDevoir;
    }

    private void OnDestroy()
    {
        TableauBordController.OnCommencerDevoir -= SurCommencerDevoir;
    }

    // Appelé quand l'élève clique "Commencer" sur un devoir
    private void SurCommencerDevoir(DevoirImporte devoir)
    {
        AllerALaSalleAttente();
    }

    private void BrancherMenus(UIDocument ecran)
    {
        var racine = Racine(ecran);
        if (racine == null) return;

        Label menuTableauBord = racine.Q<Label>("MenuTableauBord");
        if (menuTableauBord != null)
            menuTableauBord.RegisterCallback<ClickEvent>(evt => AllerAuTableauBord());

        Label menuSalleAttente = racine.Q<Label>("MenuSalleAttente");
        if (menuSalleAttente != null)
            menuSalleAttente.RegisterCallback<ClickEvent>(evt => AllerALaSalleAttente());

        Label menuHistorique = racine.Q<Label>("MenuHistorique");
        if (menuHistorique != null)
            menuHistorique.RegisterCallback<ClickEvent>(evt => AllerALHistorique());

        Label menuDeconnexion = racine.Q<Label>("MenuDeconnexion");
        if (menuDeconnexion != null)
            menuDeconnexion.RegisterCallback<ClickEvent>(evt => Deconnexion());
    }

    // --- Déconnexion : vide la session et revient à la connexion ---
    private void Deconnexion()
    {
        SessionEtudiant.Fermer();

        // On vide les champs de l'écran de connexion
        var r = Racine(ecranConnexion);
        if (r != null)
        {
            TextField courriel = r.Q<TextField>("ChampCourriel");
            if (courriel != null) courriel.value = "";
            TextField motDePasse = r.Q<TextField>("ChampMotDePasse");
            if (motDePasse != null) motDePasse.value = "";
            Label messageErreur = r.Q<Label>("MessageErreur");
            if (messageErreur != null) messageErreur.text = "";
        }

        Cacher(ecranInscription);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Cacher(ecranHistorique);
        Cacher(ecranEntrevue);
        Afficher(ecranConnexion);
    }

    private void RetourAccueil()
    {
        SceneManager.LoadScene("Credits");
    }

    // --- Connexion d'un étudiant existant ---
    private void Connexion()
    {
        var racine = ecranConnexion.rootVisualElement;
        string courriel = racine.Q<TextField>("ChampCourriel").value;
        string motDePasse = racine.Q<TextField>("ChampMotDePasse").value;
        Label messageErreur = racine.Q<Label>("MessageErreur");

        if (string.IsNullOrEmpty(courriel) || string.IsNullOrEmpty(motDePasse))
        {
            messageErreur.text = "Veuillez remplir tous les champs.";
            return;
        }

        if (authEtudiant.Connecter(courriel, motDePasse))
        {
            messageErreur.text = "";
            AllerAuTableauBord();
        }
        else
        {
            messageErreur.text = "Courriel ou mot de passe incorrect.";
        }
    }

    // --- Création d'un nouveau compte étudiant ---
    private void Inscrire()
    {
        var racine = ecranInscription.rootVisualElement;
        string prenom = racine.Q<TextField>("ChampPrenom").value;
        string nom = racine.Q<TextField>("ChampNom").value;
        string courriel = racine.Q<TextField>("ChampCourriel").value;
        string motDePasse = racine.Q<TextField>("ChampMotDePasse").value;
        Label messageErreur = racine.Q<Label>("MessageErreur");

        if (string.IsNullOrEmpty(prenom) || string.IsNullOrEmpty(nom)
            || string.IsNullOrEmpty(courriel) || string.IsNullOrEmpty(motDePasse))
        {
            messageErreur.text = "Veuillez remplir tous les champs.";
            return;
        }

        string erreur = authEtudiant.Inscrire(prenom, nom, courriel, motDePasse);
        if (erreur == "")
        {
            messageErreur.text = "";
            AllerAuTableauBord();   // compte créé -> on connecte direct
        }
        else
        {
            messageErreur.text = erreur;
        }
    }

    private void AfficherInscription()
    {
        Cacher(ecranConnexion);
        Afficher(ecranInscription);
    }

    private void AfficherConnexion()
    {
        Cacher(ecranInscription);
        Afficher(ecranConnexion);
    }

    private void AllerAuTableauBord()
    {
        Debug.Log("[NAV] AllerAuTableauBord");

        EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
        if (controller != null)
            controller.ArreterEntretien();

        Cacher(ecranConnexion);
        Cacher(ecranInscription);
        Afficher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Cacher(ecranHistorique);
        Cacher(ecranEntrevue);

        // Met à jour le tableau de bord avec l'étudiant connecté
        TableauBordController tb = ecranTableauBord.GetComponent<TableauBordController>();
        if (tb != null)
            tb.Rafraichir();
    }

    private void AllerALaSalleAttente()
    {
        Cacher(ecranConnexion);
        Cacher(ecranInscription);
        Cacher(ecranTableauBord);
        Afficher(ecranSalleAttente);
        Cacher(ecranHistorique);
        Cacher(ecranEntrevue);
    }

    private void AllerALHistorique()
    {
        Cacher(ecranConnexion);
        Cacher(ecranInscription);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Afficher(ecranHistorique);
        Cacher(ecranEntrevue);
    }

    private void AllerALEntrevue()
    {
        Cacher(ecranConnexion);
        Cacher(ecranInscription);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Cacher(ecranHistorique);
        Afficher(ecranEntrevue);

        EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
        if (controller != null)
            controller.Demarrer(TableauBordController.DevoirSelectionne);

        IntegrationScene3D scene3D = ecranEntrevue.GetComponent<IntegrationScene3D>();
        if (scene3D != null)
            scene3D.Demarrer();
    }

    // Retourne la racine d'un écran, ou null (avec avertissement) s'il n'est pas prêt
    private VisualElement Racine(UIDocument ecran)
    {
        if (ecran == null || ecran.rootVisualElement == null)
        {
            Debug.LogWarning("[NAV] rootVisualElement null : " + (ecran != null ? ecran.name : "champ vide"));
            return null;
        }
        return ecran.rootVisualElement;
    }

    private void Afficher(UIDocument ecran)
    {
        var r = Racine(ecran);
        if (r != null) r.style.display = DisplayStyle.Flex;
    }

    private void Cacher(UIDocument ecran)
    {
        var r = Racine(ecran);
        if (r != null) r.style.display = DisplayStyle.None;
    }
}

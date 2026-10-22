using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;

// Gère toute la navigation du parcours étudiant.
// On glisse les UIDocument dans les cases de l'inspecteur Unity.
public class NavigationEtudiant : MonoBehaviour
{
    public UIDocument ecranConnexion;
    public UIDocument ecranInscription;
    public UIDocument ecranTableauBord;
    public UIDocument ecranSalleAttente;
    public UIDocument ecranHistorique;
    public UIDocument ecranEntrevue;
    public UIDocument ecranMonCompte;   // nouvelle page "My Account"

    private EtudiantAuthService authEtudiant;

    // Tous les écrans (sert à cacher tout le monde sauf un)
    private List<UIDocument> tousLesEcrans = new List<UIDocument>();

    private void Start()
    {
        // Une copie du script sans écrans (ex: posée par erreur sur un autre objet) ne fait rien
        if (ecranConnexion == null && ecranTableauBord == null && ecranEntrevue == null)
        {
            Debug.LogWarning("[NAV] Aucun écran assigné sur l'objet '" + gameObject.name + "' : script ignoré.");
            enabled = false;
            return;
        }

        // On attend que les écrans soient prêts avant de brancher les boutons
        // (sur certains PC, rootVisualElement est encore null dans Start)
        StartCoroutine(InitialiserQuandPret());
    }

    private void OnDestroy()
    {
        TableauBordController.OnCommencerDevoir -= SurCommencerDevoir;
    }

    private IEnumerator InitialiserQuandPret()
    {
        if (ecranMonCompte == null)
            Debug.LogWarning("[NAV] ecranMonCompte est vide : la page My Account ne sera pas disponible.");

        int images = 0;
        while (!TousLesEcransSontPrets())
        {
            images++;
            if (images == 60)
                Debug.LogWarning("[NAV] Toujours en attente apres 60 images : " + EcransPasPrets());
            if (images == 300)
                Debug.LogError("[NAV] Écran(s) pas prêt(s) après 300 images : " + EcransPasPrets());
            yield return null;
        }

        Debug.Log("[NAV] Tous les ecrans sont prets apres " + images + " images.");
        Initialiser();
    }

    private bool EstPret(UIDocument ecran)
    {
        return ecran != null && ecran.rootVisualElement != null;
    }

    private bool TousLesEcransSontPrets()
    {
        return EstPret(ecranConnexion) && EstPret(ecranInscription)
            && EstPret(ecranTableauBord) && EstPret(ecranSalleAttente)
            && EstPret(ecranHistorique) && EstPret(ecranEntrevue)
            && (ecranMonCompte == null || EstPret(ecranMonCompte));
    }

    // Pour savoir lequel pose problème (affiché dans la Console)
    private string EcransPasPrets()
    {
        string liste = "";
        if (!EstPret(ecranConnexion)) liste += "Connexion ";
        if (!EstPret(ecranInscription)) liste += "Inscription ";
        if (!EstPret(ecranTableauBord)) liste += "TableauBord ";
        if (!EstPret(ecranSalleAttente)) liste += "SalleAttente ";
        if (!EstPret(ecranHistorique)) liste += "Historique ";
        if (!EstPret(ecranEntrevue)) liste += "Entrevue ";
        if (ecranMonCompte != null && !EstPret(ecranMonCompte)) liste += "MonCompte ";
        return liste;
    }

    private void Initialiser()
    {
        authEtudiant = new EtudiantAuthService();

        tousLesEcrans.Clear();
        tousLesEcrans.Add(ecranConnexion);
        tousLesEcrans.Add(ecranInscription);
        tousLesEcrans.Add(ecranTableauBord);
        tousLesEcrans.Add(ecranSalleAttente);
        tousLesEcrans.Add(ecranHistorique);
        tousLesEcrans.Add(ecranEntrevue);
        if (ecranMonCompte != null)
            tousLesEcrans.Add(ecranMonCompte);

        // Au démarrage : seulement la connexion
        MontrerSeulement(ecranConnexion);

        // --- Écran de connexion ---
        var racineConnexion = ecranConnexion.rootVisualElement;

        Button boutonConnexion = racineConnexion.Q<Button>("BoutonConnexion");
        if (boutonConnexion != null)
            boutonConnexion.clicked += Connexion;

        Button boutonRetour = racineConnexion.Q<Button>("BoutonRetour");
        if (boutonRetour != null)
            boutonRetour.clicked += RetourAccueil;

        Label lienInscription = racineConnexion.Q<Label>("LienInscription");
        if (lienInscription != null)
            lienInscription.RegisterCallback<ClickEvent>(evt => AfficherInscription());

        // --- Écran d'inscription ---
        var racineInscription = ecranInscription.rootVisualElement;

        Button boutonCreer = racineInscription.Q<Button>("BoutonCreer");
        if (boutonCreer != null)
            boutonCreer.clicked += Inscrire;

        Label lienConnexion = racineInscription.Q<Label>("LienConnexion");
        if (lienConnexion != null)
            lienConnexion.RegisterCallback<ClickEvent>(evt => AfficherConnexion());

        // --- Menus des écrans internes ---
        BrancherMenus(ecranTableauBord);
        BrancherMenus(ecranSalleAttente);
        BrancherMenus(ecranHistorique);
        if (ecranMonCompte != null)
        {
            BrancherMenus(ecranMonCompte);

            // Gros bouton "Log out" dans la page My Account
            Button boutonDeconnexionCompte = ecranMonCompte.rootVisualElement.Q<Button>("BoutonDeconnexionCompte");
            if (boutonDeconnexionCompte != null)
                boutonDeconnexionCompte.clicked += Deconnexion;
        }

        // Bouton "Start interview" (dans la salle d'attente)
        Button boutonCommencer = ecranSalleAttente.rootVisualElement.Q<Button>("BoutonCommencerEntrevue");
        if (boutonCommencer != null)
            boutonCommencer.clicked += AllerALEntrevue;

        // Bouton "Quit interview" : l'écran d'entrevue demande confirmation d'abord
        Button boutonQuitter = ecranEntrevue.rootVisualElement.Q<Button>("BoutonQuitter");
        if (boutonQuitter != null)
        {
            EntrevueController entrevue = ecranEntrevue.GetComponent<EntrevueController>();
            if (entrevue != null)
                boutonQuitter.clicked += () => entrevue.DemanderQuitter(AllerAuTableauBord);
            else
                boutonQuitter.clicked += AllerAuTableauBord;
        }
        else
        {
            Debug.LogWarning("[NAV] BoutonQuitter introuvable dans EcranEntrevue");
        }

        // Bouton "Start" d'un devoir dans le tableau de bord
        TableauBordController.OnCommencerDevoir += SurCommencerDevoir;

        Debug.Log("[NAV] Boutons branches.");
    }

    // Appelé quand l'élève clique "Start" sur un devoir
    private void SurCommencerDevoir(DevoirImporte devoir)
    {
        AllerALaSalleAttente();
    }

    private void BrancherMenus(UIDocument ecran)
    {
        var racine = ecran.rootVisualElement;

        Label menuTableauBord = racine.Q<Label>("MenuTableauBord");
        if (menuTableauBord != null)
            menuTableauBord.RegisterCallback<ClickEvent>(evt => AllerAuTableauBord());

        Label menuSalleAttente = racine.Q<Label>("MenuSalleAttente");
        if (menuSalleAttente != null)
            menuSalleAttente.RegisterCallback<ClickEvent>(evt => AllerALaSalleAttente());

        Label menuHistorique = racine.Q<Label>("MenuHistorique");
        if (menuHistorique != null)
            menuHistorique.RegisterCallback<ClickEvent>(evt => AllerALHistorique());

        Label menuMonCompte = racine.Q<Label>("MenuMonCompte");
        if (menuMonCompte != null)
            menuMonCompte.RegisterCallback<ClickEvent>(evt => AllerAMonCompte());

        Label menuDeconnexion = racine.Q<Label>("MenuDeconnexion");
        if (menuDeconnexion != null)
            menuDeconnexion.RegisterCallback<ClickEvent>(evt => Deconnexion());
    }

    // --- Déconnexion : vide la session et revient à la connexion ---
    private void Deconnexion()
    {
        SessionEtudiant.Fermer();

        // On vide les champs de l'écran de connexion
        var r = ecranConnexion.rootVisualElement;
        TextField courriel = r.Q<TextField>("ChampCourriel");
        if (courriel != null) courriel.value = "";
        TextField motDePasse = r.Q<TextField>("ChampMotDePasse");
        if (motDePasse != null) motDePasse.value = "";
        Label messageErreur = r.Q<Label>("MessageErreur");
        if (messageErreur != null) messageErreur.text = "";

        MontrerSeulement(ecranConnexion);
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
            messageErreur.text = "Please fill in all fields.";
            return;
        }

        if (authEtudiant.Connecter(courriel, motDePasse))
        {
            messageErreur.text = "";
            AllerAuTableauBord();
        }
        else
        {
            messageErreur.text = "Incorrect email or password.";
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
        TextField champConfirmation = racine.Q<TextField>("ChampConfirmation");
        Label messageErreur = racine.Q<Label>("MessageErreur");

        if (string.IsNullOrEmpty(prenom) || string.IsNullOrEmpty(nom)
            || string.IsNullOrEmpty(courriel) || string.IsNullOrEmpty(motDePasse))
        {
            messageErreur.text = "Please fill in all fields.";
            return;
        }

        if (champConfirmation != null && champConfirmation.value != motDePasse)
        {
            messageErreur.text = "Passwords do not match.";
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
        MontrerSeulement(ecranInscription);
    }

    private void AfficherConnexion()
    {
        MontrerSeulement(ecranConnexion);
    }

    private void AllerAuTableauBord()
    {
        EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
        if (controller != null)
            controller.ArreterMinuteur();

        MontrerSeulement(ecranTableauBord);

        // Met à jour le tableau de bord avec l'étudiant connecté
        TableauBordController tb = ecranTableauBord.GetComponent<TableauBordController>();
        if (tb != null)
            tb.Rafraichir();
    }

    private void AllerALaSalleAttente()
    {
        MontrerSeulement(ecranSalleAttente);
    }

    private void AllerALHistorique()
    {
        MontrerSeulement(ecranHistorique);

        // Charge les vraies tentatives de l'étudiant
        HistoriqueController historique = ecranHistorique.GetComponent<HistoriqueController>();
        if (historique != null)
            historique.Rafraichir();
    }

    private void AllerAMonCompte()
    {
        if (ecranMonCompte == null) return;

        MontrerSeulement(ecranMonCompte);

        MonCompteController compte = ecranMonCompte.GetComponent<MonCompteController>();
        if (compte != null)
            compte.Rafraichir();
    }

    private void AllerALEntrevue()
    {
        MontrerSeulement(ecranEntrevue);

        EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
        if (controller != null)
            controller.Demarrer();

        IntegrationScene3D scene3D = ecranEntrevue.GetComponent<IntegrationScene3D>();
        if (scene3D != null)
            scene3D.Demarrer();
    }

    // Affiche un seul écran et cache tous les autres
    private void MontrerSeulement(UIDocument ecranVisible)
    {
        foreach (UIDocument ecran in tousLesEcrans)
        {
            if (ecran == null || ecran.rootVisualElement == null) continue;

            ecran.rootVisualElement.style.display =
                (ecran == ecranVisible) ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
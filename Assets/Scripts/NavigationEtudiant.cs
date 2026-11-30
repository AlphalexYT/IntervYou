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
    public UIDocument ecranExport;      // page "Export" (après l'entrevue)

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

        RemplirListeEcrans();

        // On attend que les écrans soient prêts avant de brancher les boutons
        // (sur certains PC, rootVisualElement est encore null dans Start)
        StartCoroutine(InitialiserQuandPret());
    }

    private void OnDestroy()
    {
        TableauBordController.OnCommencerDevoir -= SurCommencerDevoir;
    }

    private void RemplirListeEcrans()
    {
        tousLesEcrans.Clear();
        tousLesEcrans.Add(ecranConnexion);
        tousLesEcrans.Add(ecranInscription);
        tousLesEcrans.Add(ecranTableauBord);
        tousLesEcrans.Add(ecranSalleAttente);
        tousLesEcrans.Add(ecranHistorique);
        tousLesEcrans.Add(ecranEntrevue);
        if (ecranMonCompte != null)
            tousLesEcrans.Add(ecranMonCompte);
        if (ecranExport != null)
            tousLesEcrans.Add(ecranExport);
    }

    private IEnumerator InitialiserQuandPret()
    {
        if (ecranMonCompte == null)
            Debug.LogWarning("[NAV] ecranMonCompte est vide : la page My Account ne sera pas disponible.");
        if (ecranExport == null)
            Debug.LogWarning("[NAV] ecranExport est vide : la page Export ne sera pas disponible.");

        int images = 0;
        while (!TousLesEcransSontPrets())
        {
            // Pendant l'attente, on cache déjà les écrans prêts (sinon ils s'affichent tous empilés)
            MontrerSeulement(ecranConnexion);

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
            && (ecranMonCompte == null || EstPret(ecranMonCompte))
            && (ecranExport == null || EstPret(ecranExport));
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
        if (ecranExport != null && !EstPret(ecranExport)) liste += "Export ";
        return liste;
    }

    private void Initialiser()
    {
        // Base de données : si elle plante (ex. dans un build), la navigation doit quand même marcher
        try
        {
            authEtudiant = new EtudiantAuthService();
        }
        catch (System.Exception ex)
        {
            authEtudiant = null;
            Debug.LogError("[NAV] EtudiantAuthService a planté : " + ex);
        }

        RemplirListeEcrans();

        // Au démarrage : seulement la connexion
        MontrerSeulement(ecranConnexion);

        // --- Écran de connexion ---
        var racineConnexion = ecranConnexion.rootVisualElement;

        Button boutonConnexion = racineConnexion.Q<Button>("BoutonConnexion");
        if (boutonConnexion != null)
            boutonConnexion.clicked += Connexion;

        // Touche Entrée = "Sign In" (dans Email comme dans Password)
        racineConnexion.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
            evt.StopPropagation();
            Connexion();
        }, TrickleDown.TrickleDown);

        Button boutonRetour = racineConnexion.Q<Button>("BoutonRetour");
        if (boutonRetour != null)
            boutonRetour.clicked += RetourAccueil;

        Label lienInscription = racineConnexion.Q<Label>("LienInscription");
        if (lienInscription != null)
            lienInscription.RegisterCallback<ClickEvent>(evt => AfficherInscription());

        // "Need help?" : centre d'aide consultable avant de se connecter (HelpWindow)
        BrancherAide(racineConnexion.Q<Button>("BoutonAide"), racineConnexion);

        // Lien "Forgot your password?" (question de sécurité)
        RecuperationMotDePasse.AjouterLienOublie(racineConnexion, () => authEtudiant);

        // --- Écran d'inscription ---
        var racineInscription = ecranInscription.rootVisualElement;

        Button boutonCreer = racineInscription.Q<Button>("BoutonCreer");
        if (boutonCreer != null)
            boutonCreer.clicked += Inscrire;

        Label lienConnexion = racineInscription.Q<Label>("LienConnexion");
        if (lienConnexion != null)
            lienConnexion.RegisterCallback<ClickEvent>(evt => AfficherConnexion());

        BrancherAide(racineInscription.Q<Button>("BoutonAide"), racineInscription);

        // Champs "Security question" + "Answer" sous le mot de passe
        RecuperationMotDePasse.AjouterChampsInscription(racineInscription);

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
            {
                // "End interview" : confirmation, puis carte de fin (envoyer / recommencer / tableau de bord)
                boutonQuitter.clicked += entrevue.DemanderFin;
                entrevue.RetourTableauBord = AllerAuTableauBord;

                // "Stop & export" -> page Export du jeu (sinon : ancienne fenêtre "Enregistrer sous")
                if (ecranExport != null && ecranExport.GetComponent<ExportController>() != null)
                    entrevue.DemandeExport = AllerAExport;

                // Vérification échouée -> "Back to waiting room"
                entrevue.RetourSalleAttente = AllerALaSalleAttente;
            }
            else
                boutonQuitter.clicked += AllerAuTableauBord;
        }
        else
        {
            Debug.LogWarning("[NAV] BoutonQuitter introuvable dans EcranEntrevue");
        }

        // Page Export : menus + bouton "Back to dashboard"
        if (ecranExport != null)
        {
            BrancherMenus(ecranExport);

            ExportController export = ecranExport.GetComponent<ExportController>();
            if (export != null)
            {
                export.RetourTableauBord = AllerAuTableauBord;
                // Export réussi = devoir terminé : "Waiting Room" redevient grisé
                export.ExportReussi = () => DefinirSalleAttenteDebloquee(false);
            }
            else
                Debug.LogWarning("[NAV] ExportController manque sur EcranExport.");
        }

        // Bouton "Start" d'un devoir dans le tableau de bord
        TableauBordController.OnCommencerDevoir -= SurCommencerDevoir;
        TableauBordController.OnCommencerDevoir += SurCommencerDevoir;

        Debug.Log("[NAV] Boutons branches.");
    }

    // Appelé quand l'élève clique "Start" sur un devoir
    private void SurCommencerDevoir(DevoirImporte devoir)
    {
        DefinirSalleAttenteDebloquee(true);   // "Waiting Room" devient cliquable
        AllerALaSalleAttente();
    }

    // ---------------- Menu "Waiting Room" ----------------
    // Grisé au départ. Débloqué par le bouton Start d'un devoir. Regrisé après l'export ou à la déconnexion.
    private bool salleAttenteDebloquee;
    private readonly System.Collections.Generic.List<Label> menusSalleAttente = new System.Collections.Generic.List<Label>();

    private void DefinirSalleAttenteDebloquee(bool debloquee)
    {
        salleAttenteDebloquee = debloquee;
        MettreAJourMenusSalleAttente();
    }

    // Applique le gris (ou non) sur le menu "Waiting Room" de tous les écrans
    private void MettreAJourMenusSalleAttente()
    {
        foreach (Label menu in menusSalleAttente)
        {
            if (menu == null) continue;
            // Sur l'écran de la salle d'attente, le menu reste en surbrillance (page actuelle)
            bool surSalleAttente = ecranSalleAttente != null && ecranSalleAttente.rootVisualElement != null
                && ecranSalleAttente.rootVisualElement.Contains(menu);
            menu.EnableInClassList("menu-item-desactive", !salleAttenteDebloquee && !surSalleAttente);
        }
    }

    private void CliqueMenuSalleAttente()
    {
        if (salleAttenteDebloquee && TableauBordController.DevoirSelectionne != null)
            AllerALaSalleAttente();
    }

    private void BrancherMenus(UIDocument ecran)
    {
        var racine = ecran.rootVisualElement;

        Label menuTableauBord = racine.Q<Label>("MenuTableauBord");
        if (menuTableauBord != null)
            menuTableauBord.RegisterCallback<ClickEvent>(evt => AllerAuTableauBord());

        // "Waiting Room" : cliquable seulement après le bouton Start d'un devoir (voir DefinirSalleAttenteDebloquee)
        Label menuSalleAttente = racine.Q<Label>("MenuSalleAttente");
        if (menuSalleAttente != null)
        {
            menuSalleAttente.RegisterCallback<ClickEvent>(evt => CliqueMenuSalleAttente());
            menusSalleAttente.Add(menuSalleAttente);
            menuSalleAttente.EnableInClassList("menu-item-desactive", !salleAttenteDebloquee && ecran != ecranSalleAttente);
        }

        Label menuHistorique = racine.Q<Label>("MenuHistorique");
        if (menuHistorique != null)
            menuHistorique.RegisterCallback<ClickEvent>(evt => AllerALHistorique());

        Label menuMonCompte = racine.Q<Label>("MenuMonCompte");
        if (menuMonCompte != null)
            menuMonCompte.RegisterCallback<ClickEvent>(evt => AllerAMonCompte());

        Label menuDeconnexion = racine.Q<Label>("MenuDeconnexion");
        if (menuDeconnexion != null)
            menuDeconnexion.RegisterCallback<ClickEvent>(evt => Deconnexion());

        // "FAQ" : page de questions fréquentes, ajoutée au menu juste au-dessus de "Help" (StudentFaqPage)
        StudentFaqPage.AddMenuItem(racine);

        // "Help" : centre d'aide (onglet étudiant), ouvert par-dessus la page actuelle
        Label menuAide = racine.Q<Label>("MenuAide");
        string page = ecran.gameObject.name;
        if (menuAide != null)
        {
            menuAide.RegisterCallback<ClickEvent>(evt => HelpWindow.Open(racine, HelpWindow.Audience.Student, "student menu (" + page + ")"));
            // DIAGNOSTIC: a press over "Help" says which element really received it (something may cover the menu)
            racine.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (!menuAide.worldBound.Contains(evt.position)) return;
                VisualElement picked = racine.panel?.Pick(evt.position);
                Debug.Log("[HELP] Student menu (" + page + "): press over Help. Element under the pointer: "
                    + (picked == null ? "none" : picked.GetType().Name + " '" + picked.name + "'")
                    + (picked == menuAide ? " (the Help item: OK)" : " (NOT the Help item: something covers it)"));
            }, TrickleDown.TrickleDown);
        }
        else
            Debug.LogWarning("[HELP] Student page " + page + ": menu item 'MenuAide' not found in its UXML (old version of the file?).");
    }

    // Bouton "Need help?" des écrans de connexion et d'inscription
    private static void BrancherAide(Button bouton, VisualElement racine)
    {
        if (bouton != null)
            bouton.clicked += () => HelpWindow.Open(racine, HelpWindow.Audience.Student, "student sign-in / sign-up");
        else
            Debug.LogWarning("[HELP] Student sign-in or sign-up: button 'BoutonAide' not found in its UXML (old version of the file?).");
    }

    // --- Déconnexion : vide la session et revient à la connexion ---
    private void Deconnexion()
    {
        DefinirSalleAttenteDebloquee(false);   // le prochain étudiant repart avec "Waiting Room" grisé
        ArreterPratiqueSalle();
        SessionEtudiant.Fermer();
        TableauBordController.DevoirSelectionne = null;
        Arreter3D(ecranSalleAttente);
        Arreter3D(ecranEntrevue);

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

        if (authEtudiant == null)
        {
            messageErreur.text = "Database unavailable.";
            return;
        }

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

        if (authEtudiant == null)
        {
            messageErreur.text = "Database unavailable.";
            return;
        }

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

        RecuperationMotDePasse.LireChampsInscription(racine, out string question, out string reponse);
        if (question != null)
        {
            string invalide = EtudiantAuthService.VerifierQuestionSecurite(question, reponse);
            if (invalide != "")
            {
                messageErreur.text = invalide;
                return;
            }
        }

        string erreur = authEtudiant.Inscrire(prenom, nom, courriel, motDePasse, question, reponse);
        if (erreur == "")
        {
            messageErreur.text = "";
            RecuperationMotDePasse.ViderChampsInscription(racine);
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
        ArreterPratiqueSalle();

        // Arrête webcam, micro, chrono et enregistre la tentative
        EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
        if (controller != null)
            controller.ArreterMinuteur();

        Arreter3D(ecranSalleAttente);
        Arreter3D(ecranEntrevue);

        MontrerSeulement(ecranTableauBord);

        // Met à jour le tableau de bord avec l'étudiant connecté
        TableauBordController tb = ecranTableauBord.GetComponent<TableauBordController>();
        if (tb != null)
            tb.Rafraichir();
    }

    private void AllerALaSalleAttente()
    {
        Arreter3D(ecranEntrevue);

        MontrerSeulement(ecranSalleAttente);

        // Glossaire du devoir choisi + micro de pratique
        SalleAttenteControler salle = ecranSalleAttente.GetComponent<SalleAttenteControler>();
        if (salle != null)
            salle.Rafraichir();

        // Vue 3D : caméra d'attente d'une salle tirée au hasard
        Demarrer3D(ecranSalleAttente);
    }

    private void AllerALHistorique()
    {
        ArreterPratiqueSalle();
        Arreter3D(ecranSalleAttente);
        Arreter3D(ecranEntrevue);

        MontrerSeulement(ecranHistorique);

        // Charge les vraies tentatives de l'étudiant
        HistoriqueController historique = ecranHistorique.GetComponent<HistoriqueController>();
        if (historique != null)
            historique.Rafraichir();
    }

    private void AllerAMonCompte()
    {
        if (ecranMonCompte == null) return;

        ArreterPratiqueSalle();
        Arreter3D(ecranSalleAttente);
        Arreter3D(ecranEntrevue);

        MontrerSeulement(ecranMonCompte);

        MonCompteController compte = ecranMonCompte.GetComponent<MonCompteController>();
        if (compte != null)
            compte.Rafraichir();
    }

    private void AllerALEntrevue()
    {
        // Pas de devoir ou pas de caméra : on ne démarre pas l'entrevue
        string raison = SalleAttenteControler.RaisonBlocage();
        if (raison != "")
        {
            Debug.LogWarning("[NAV] Entrevue bloquée : " + raison);
            return;
        }

        // On libère le micro de la salle d'attente AVANT que l'entrevue le prenne
        ArreterPratiqueSalle();
        Arreter3D(ecranSalleAttente);

        MontrerSeulement(ecranEntrevue);

        // Démarre webcam, micro, chrono et questions
        EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
        if (controller != null)
            controller.Demarrer();
        else
            Debug.LogWarning("[NAV] EntrevueController introuvable sur EcranEntrevue.");

        // Vue 3D : caméra d'entrevue de la même salle
        Demarrer3D(ecranEntrevue);
    }

    // Après "Stop & export" : on arrête l'entrevue et on ouvre la page Export
    private void AllerAExport()
    {
        EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
        EntrevueQuestions questions = ecranEntrevue.GetComponent<EntrevueQuestions>();

        ExportController export = ecranExport != null ? ecranExport.GetComponent<ExportController>() : null;
        if (export == null)
        {
            Debug.LogWarning("[NAV] Page Export absente : retour au tableau de bord.");
            AllerAuTableauBord();
            return;
        }

        // Arrête webcam, micro, chrono, questions et enregistre la tentative
        if (controller != null)
            controller.ArreterMinuteur();
        Arreter3D(ecranEntrevue);

        MontrerSeulement(ecranExport);
        export.Preparer(controller, questions);
    }

    // --- Micro de pratique de la salle d'attente ---
    private void ArreterPratiqueSalle()
    {
        if (ecranSalleAttente == null) return;
        SalleAttenteControler salle = ecranSalleAttente.GetComponent<SalleAttenteControler>();
        if (salle != null)
            salle.ArreterPratique();
    }

    // --- Vue 3D d'un écran (si le composant IntegrationScene3D est présent) ---
    private void Demarrer3D(UIDocument ecran)
    {
        if (ecran == null) return;
        IntegrationScene3D scene3D = ecran.GetComponent<IntegrationScene3D>();
        if (scene3D != null)
            scene3D.Demarrer();
    }

    private void Arreter3D(UIDocument ecran)
    {
        if (ecran == null) return;
        IntegrationScene3D scene3D = ecran.GetComponent<IntegrationScene3D>();
        if (scene3D != null)
            scene3D.Arreter();
    }

    // Affiche un seul écran et cache tous les autres
    private void MontrerSeulement(UIDocument ecranVisible)
    {
        // Le centre d'aide appartient à la page qui l'a ouvert : on le ferme quand on change de page
        HelpWindow.Close();
        StudentFaqPage.Close();

        foreach (UIDocument ecran in tousLesEcrans)
        {
            if (ecran == null || ecran.rootVisualElement == null) continue;

            ecran.rootVisualElement.style.display =
                (ecran == ecranVisible) ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
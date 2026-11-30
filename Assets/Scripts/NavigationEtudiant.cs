using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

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
    public UIDocument ecranMonCompte;
    public UIDocument ecranExport;

    private readonly EtudiantAuthService authEtudiant = new EtudiantAuthService();
    private UIDocument[] tousLesEcrans;
    private EntrevueController entrevue;
    private SalleAttenteControler salle;

    private void Start()
    {
        // Une copie du script sans écrans (ex. dans la scène Prototype) ne fait rien
        if (ecranConnexion == null)
        {
            enabled = false;
            return;
        }

        tousLesEcrans = new[] { ecranConnexion, ecranInscription, ecranTableauBord, ecranSalleAttente,
                                ecranHistorique, ecranEntrevue, ecranMonCompte, ecranExport };
        StartCoroutine(InitialiserQuandPret());
    }

    private void OnDestroy()
    {
        TableauBordController.OnCommencerDevoir -= SurCommencerDevoir;
    }

    // Sur certains PC, rootVisualElement est encore null dans Start : on attend que tous les écrans soient prêts.
    private IEnumerator InitialiserQuandPret()
    {
        while (Array.Exists(tousLesEcrans, e => e.rootVisualElement == null))
        {
            MontrerSeulement(ecranConnexion); // sinon les écrans prêts s'affichent tous empilés
            yield return null;
        }
        Initialiser();
    }

    private void Initialiser()
    {
        entrevue = ecranEntrevue.GetComponent<EntrevueController>();
        salle = ecranSalleAttente.GetComponent<SalleAttenteControler>();
        MontrerSeulement(ecranConnexion);

        // --- Connexion ---
        VisualElement connexion = ecranConnexion.rootVisualElement;
        connexion.Q<Button>("BoutonConnexion").clicked += Connexion;
        connexion.Q<Button>("BoutonRetour").clicked += () => SceneManager.LoadScene("Credits");
        connexion.Q<Label>("LienInscription").RegisterCallback<ClickEvent>(evt => MontrerSeulement(ecranInscription));
        connexion.Q<Button>("BoutonAide").clicked += () => HelpWindow.Open(connexion, HelpWindow.Audience.Student);
        RecuperationMotDePasse.AjouterLienOublie(connexion);
        // Touche Entrée = "Sign In" (dans Email comme dans Password)
        connexion.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
            evt.StopPropagation();
            Connexion();
        }, TrickleDown.TrickleDown);

        // --- Inscription ---
        VisualElement inscription = ecranInscription.rootVisualElement;
        inscription.Q<Button>("BoutonCreer").clicked += Inscrire;
        inscription.Q<Label>("LienConnexion").RegisterCallback<ClickEvent>(evt => MontrerSeulement(ecranConnexion));
        inscription.Q<Button>("BoutonAide").clicked += () => HelpWindow.Open(inscription, HelpWindow.Audience.Student);
        RecuperationMotDePasse.AjouterChampsInscription(inscription); // "Security question" + "Answer"

        // --- Menus des écrans internes ---
        foreach (UIDocument ecran in new[] { ecranTableauBord, ecranSalleAttente, ecranHistorique, ecranMonCompte, ecranExport })
            BrancherMenus(ecran);
        ecranMonCompte.rootVisualElement.Q<Button>("BoutonDeconnexionCompte").clicked += Deconnexion;

        // --- Salle d'attente, entrevue, export ---
        ecranSalleAttente.rootVisualElement.Q<Button>("BoutonCommencerEntrevue").clicked += AllerALEntrevue;
        // "End interview" : confirmation, puis carte de fin (envoyer / recommencer / tableau de bord)
        ecranEntrevue.rootVisualElement.Q<Button>("BoutonQuitter").clicked += entrevue.DemanderFin;
        entrevue.RetourTableauBord = AllerAuTableauBord;
        entrevue.DemandeExport = AllerAExport;
        entrevue.RetourSalleAttente = AllerALaSalleAttente; // vérification échouée
        ExportController export = ecranExport.GetComponent<ExportController>();
        export.RetourTableauBord = AllerAuTableauBord;
        export.ExportReussi = () => DefinirSalleAttenteDebloquee(false); // devoir terminé : "Waiting Room" regrisé

        // Bouton "Start" d'un devoir dans le tableau de bord
        TableauBordController.OnCommencerDevoir -= SurCommencerDevoir;
        TableauBordController.OnCommencerDevoir += SurCommencerDevoir;
    }

    private void SurCommencerDevoir(DevoirImporte devoir)
    {
        DefinirSalleAttenteDebloquee(true);   // "Waiting Room" devient cliquable
        AllerALaSalleAttente();
    }

    // ---------------- Menu "Waiting Room" ----------------
    // Grisé au départ. Débloqué par le bouton Start d'un devoir. Regrisé après l'export ou à la déconnexion.
    private bool salleAttenteDebloquee;
    private readonly List<Label> menusSalleAttente = new List<Label>();

    private void DefinirSalleAttenteDebloquee(bool debloquee)
    {
        salleAttenteDebloquee = debloquee;
        foreach (Label menu in menusSalleAttente)
            GriserMenuSalleAttente(menu);
    }

    // Sur la salle d'attente elle-même, le menu reste en surbrillance (page actuelle)
    private void GriserMenuSalleAttente(Label menu)
    {
        bool surSalleAttente = ecranSalleAttente.rootVisualElement.Contains(menu);
        menu.EnableInClassList("menu-item-desactive", !salleAttenteDebloquee && !surSalleAttente);
    }

    private void BrancherMenus(UIDocument ecran)
    {
        VisualElement racine = ecran.rootVisualElement;
        racine.Q<Label>("MenuTableauBord")?.RegisterCallback<ClickEvent>(evt => AllerAuTableauBord());
        racine.Q<Label>("MenuHistorique")?.RegisterCallback<ClickEvent>(evt => AllerALHistorique());
        racine.Q<Label>("MenuMonCompte")?.RegisterCallback<ClickEvent>(evt => AllerAMonCompte());
        racine.Q<Label>("MenuDeconnexion")?.RegisterCallback<ClickEvent>(evt => Deconnexion());
        racine.Q<Label>("MenuAide")?.RegisterCallback<ClickEvent>(evt => HelpWindow.Open(racine, HelpWindow.Audience.Student));
        StudentFaqPage.AddMenuItem(racine); // "FAQ", juste au-dessus de "Help"

        // "Waiting Room" : cliquable seulement après le bouton Start d'un devoir (voir DefinirSalleAttenteDebloquee)
        Label menuSalleAttente = racine.Q<Label>("MenuSalleAttente");
        if (menuSalleAttente != null)
        {
            menuSalleAttente.RegisterCallback<ClickEvent>(evt =>
            {
                if (salleAttenteDebloquee && TableauBordController.DevoirSelectionne != null)
                    AllerALaSalleAttente();
            });
            menusSalleAttente.Add(menuSalleAttente);
            GriserMenuSalleAttente(menuSalleAttente);
        }
    }

    // ---------------- Compte ----------------

    private void Connexion()
    {
        VisualElement racine = ecranConnexion.rootVisualElement;
        string courriel = racine.Q<TextField>("ChampCourriel").value;
        string motDePasse = racine.Q<TextField>("ChampMotDePasse").value;
        Label message = racine.Q<Label>("MessageErreur");

        if (string.IsNullOrEmpty(courriel) || string.IsNullOrEmpty(motDePasse))
            message.text = "Please fill in all fields.";
        else if (!authEtudiant.Connecter(courriel, motDePasse))
            message.text = "Incorrect email or password.";
        else
        {
            message.text = "";
            AllerAuTableauBord();
        }
    }

    private void Inscrire()
    {
        VisualElement racine = ecranInscription.rootVisualElement;
        string motDePasse = racine.Q<TextField>("ChampMotDePasse").value;
        Label message = racine.Q<Label>("MessageErreur");

        if (racine.Q<TextField>("ChampConfirmation").value != motDePasse)
        {
            message.text = "Passwords do not match.";
            return;
        }

        RecuperationMotDePasse.LireChampsInscription(racine, out string question, out string reponse);
        string erreur = authEtudiant.Inscrire(racine.Q<TextField>("ChampPrenom").value, racine.Q<TextField>("ChampNom").value,
            racine.Q<TextField>("ChampCourriel").value, motDePasse, question, reponse);
        message.text = erreur ?? "";
        if (erreur == null)
        {
            RecuperationMotDePasse.ViderChampsInscription(racine);
            AllerAuTableauBord(); // compte créé -> connecté directement
        }
    }

    // Vide la session et revient à la connexion (champs vidés)
    private void Deconnexion()
    {
        DefinirSalleAttenteDebloquee(false);   // le prochain étudiant repart avec "Waiting Room" grisé
        QuitterPagesActives();
        SessionEtudiant.Fermer();
        TableauBordController.DevoirSelectionne = null;

        VisualElement racine = ecranConnexion.rootVisualElement;
        racine.Q<TextField>("ChampCourriel").value = "";
        racine.Q<TextField>("ChampMotDePasse").value = "";
        racine.Q<Label>("MessageErreur").text = "";
        MontrerSeulement(ecranConnexion);
    }

    // ---------------- Pages ----------------

    // Avant d'aller ailleurs : micro de pratique de la salle d'attente et vues 3D arrêtés
    private void QuitterPagesActives()
    {
        salle.ArreterPratique();
        Arreter3D(ecranSalleAttente);
        Arreter3D(ecranEntrevue);
    }

    private void AllerAuTableauBord()
    {
        QuitterPagesActives();
        entrevue.ArreterMinuteur(); // webcam, micro, chrono ; enregistre la tentative si une entrevue était en cours
        MontrerSeulement(ecranTableauBord);
        ecranTableauBord.GetComponent<TableauBordController>().Rafraichir();
    }

    private void AllerALaSalleAttente()
    {
        Arreter3D(ecranEntrevue);
        MontrerSeulement(ecranSalleAttente);
        salle.Rafraichir();                // glossaire du devoir choisi + micro de pratique
        Demarrer3D(ecranSalleAttente);     // caméra d'attente d'une salle tirée au hasard
    }

    private void AllerALHistorique()
    {
        QuitterPagesActives();
        MontrerSeulement(ecranHistorique);
        ecranHistorique.GetComponent<HistoriqueController>().Rafraichir();
    }

    private void AllerAMonCompte()
    {
        QuitterPagesActives();
        MontrerSeulement(ecranMonCompte);
        ecranMonCompte.GetComponent<MonCompteController>().Rafraichir();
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

        salle.ArreterPratique(); // libère le micro AVANT que l'entrevue le prenne
        Arreter3D(ecranSalleAttente);
        MontrerSeulement(ecranEntrevue);
        entrevue.Demarrer();      // webcam, micro, chrono et questions
        Demarrer3D(ecranEntrevue); // caméra d'entrevue de la même salle
    }

    // Après "Stop & export" : on arrête l'entrevue et on ouvre la page Export
    private void AllerAExport()
    {
        entrevue.ArreterMinuteur();
        Arreter3D(ecranEntrevue);
        MontrerSeulement(ecranExport);
        ecranExport.GetComponent<ExportController>().Preparer(entrevue, ecranEntrevue.GetComponent<EntrevueQuestions>());
    }

    // ---------------- Outils ----------------

    private static void Demarrer3D(UIDocument ecran)
    {
        if (ecran.TryGetComponent(out IntegrationScene3D scene3D)) scene3D.Demarrer();
    }

    private static void Arreter3D(UIDocument ecran)
    {
        if (ecran.TryGetComponent(out IntegrationScene3D scene3D)) scene3D.Arreter();
    }

    // Affiche un seul écran et cache tous les autres
    private void MontrerSeulement(UIDocument ecranVisible)
    {
        // Le centre d'aide et la FAQ appartiennent à la page qui les a ouverts
        HelpWindow.Close();
        StudentFaqPage.Close();

        foreach (UIDocument ecran in tousLesEcrans)
            if (ecran.rootVisualElement != null)
                ecran.rootVisualElement.style.display = ecran == ecranVisible ? DisplayStyle.Flex : DisplayStyle.None;
    }
}

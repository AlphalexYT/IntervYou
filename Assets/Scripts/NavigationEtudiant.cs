using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;

// Ce script gère toute la navigation du parcours étudiant :
// - le retour à la scène d'accueil (Credits)
// - la connexion, branchée sur la vraie base de données (AuthService)
// - la bascule entre le tableau de bord, la salle d'attente et l'historique.
//
// On glisse les 4 UIDocument dans les cases de l'inspecteur Unity.
public class NavigationEtudiant : MonoBehaviour
{
    public UIDocument ecranConnexion;
    public UIDocument ecranTableauBord;
    public UIDocument ecranSalleAttente;
    public UIDocument ecranHistorique;

    // Le service qui parle à la base de données
    private AuthService authService;

    private void OnEnable()
    {
        // On prépare le service de connexion à la base
        authService = new AuthService();

        // --- Au démarrage : on montre seulement la connexion ---
        Afficher(ecranConnexion);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Cacher(ecranHistorique);

        var racineConnexion = ecranConnexion.rootVisualElement;

        // --- Bouton de connexion ---
        Button boutonConnexion = racineConnexion.Q<Button>("BoutonConnexion");
        if (boutonConnexion != null)
            boutonConnexion.clicked += Connexion;

        // --- Bouton retour vers la scène d'accueil (Credits) ---
        Button boutonRetour = racineConnexion.Q<Button>("BoutonRetour");
        if (boutonRetour != null)
            boutonRetour.clicked += RetourAccueil;

        // --- Menus branchés sur chaque écran qui a une barre latérale ---
        BrancherMenus(ecranTableauBord);
        BrancherMenus(ecranSalleAttente);
        BrancherMenus(ecranHistorique);
    }

    // Attache les clics des 3 items de menu sur un écran donné.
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
    }

    // --- Retour à la scène d'accueil ---
    private void RetourAccueil()
    {
        SceneManager.LoadScene("Credits");
    }

    // --- Connexion (branchée sur la vraie base de données) ---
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

        // On demande à la base de données si ces identifiants existent.
        // (Pour l'instant AuthService vérifie la table Enseignant ;
        //  compte de test : parfait@test.com / 1234)
        bool connexionReussie = authService.Authenticate(courriel, motDePasse);

        if (connexionReussie)
        {
            messageErreur.text = "";
            AllerAuTableauBord();
        }
        else
        {
            messageErreur.text = "Courriel ou mot de passe incorrect.";
        }
    }

    // --- Navigation entre écrans ---
    private void AllerAuTableauBord()
    {
        Cacher(ecranConnexion);
        Afficher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Cacher(ecranHistorique);
    }

    private void AllerALaSalleAttente()
    {
        Cacher(ecranConnexion);
        Cacher(ecranTableauBord);
        Afficher(ecranSalleAttente);
        Cacher(ecranHistorique);
    }

    private void AllerALHistorique()
    {
        Cacher(ecranConnexion);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Afficher(ecranHistorique);
    }

    // --- Utilitaires montrer / cacher ---
    private void Afficher(UIDocument ecran)
    {
        ecran.rootVisualElement.style.display = DisplayStyle.Flex;
    }

    private void Cacher(UIDocument ecran)
    {
        ecran.rootVisualElement.style.display = DisplayStyle.None;
    }
}

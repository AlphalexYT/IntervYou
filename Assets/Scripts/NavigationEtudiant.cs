using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;

// G�re toute la navigation du parcours �tudiant.
// On glisse les 5 UIDocument dans les cases de l'inspecteur Unity.
public class NavigationEtudiant : MonoBehaviour
{
    public UIDocument ecranConnexion;
    public UIDocument ecranTableauBord;
    public UIDocument ecranSalleAttente;
    public UIDocument ecranHistorique;
    public UIDocument ecranEntrevue;

    private AuthService authService;

    private void OnEnable()
    {
        authService = new AuthService();

        // Au d�marrage : seulement la connexion
        Afficher(ecranConnexion);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Cacher(ecranHistorique);
        Cacher(ecranEntrevue);

        var racineConnexion = ecranConnexion.rootVisualElement;

        Button boutonConnexion = racineConnexion.Q<Button>("BoutonConnexion");
        if (boutonConnexion != null)
            boutonConnexion.clicked += Connexion;

        Button boutonRetour = racineConnexion.Q<Button>("BoutonRetour");
        if (boutonRetour != null)
            boutonRetour.clicked += RetourAccueil;

        BrancherMenus(ecranTableauBord);
        BrancherMenus(ecranSalleAttente);
        BrancherMenus(ecranHistorique);

        // Bouton "Commencer l'entrevue" (dans la salle d'attente)
        Button boutonCommencer = ecranSalleAttente.rootVisualElement.Q<Button>("BoutonCommencerEntrevue");
        if (boutonCommencer != null)
            boutonCommencer.clicked += AllerALEntrevue;

        // Bouton "Quitter" (dans l'entrevue)
        Button boutonQuitter = ecranEntrevue.rootVisualElement.Q<Button>("BoutonQuitter");
        if (boutonQuitter != null)
            boutonQuitter.clicked += AllerAuTableauBord;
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
    }

    private void RetourAccueil()
    {
        SceneManager.LoadScene("Credits");
    }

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

    private void AllerAuTableauBord()
{
    EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
    if (controller != null)
        controller.ArreterMinuteur();

    Cacher(ecranConnexion);
    Afficher(ecranTableauBord);
    Cacher(ecranSalleAttente);
    Cacher(ecranHistorique);
    Cacher(ecranEntrevue);
}

    private void AllerALaSalleAttente()
    {
        Cacher(ecranConnexion);
        Cacher(ecranTableauBord);
        Afficher(ecranSalleAttente);
        Cacher(ecranHistorique);
        Cacher(ecranEntrevue);
    }

    private void AllerALHistorique()
    {
        Cacher(ecranConnexion);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Afficher(ecranHistorique);
        Cacher(ecranEntrevue);
    }

    private void AllerALEntrevue()
{
    Cacher(ecranConnexion);
    Cacher(ecranTableauBord);
    Cacher(ecranSalleAttente);
    Cacher(ecranHistorique);
    Afficher(ecranEntrevue);

    EntrevueController controller = ecranEntrevue.GetComponent<EntrevueController>();
    if (controller != null)
        controller.Demarrer();

    IntegrationScene3D scene3D = ecranEntrevue.GetComponent<IntegrationScene3D>();
    if (scene3D != null)
        scene3D.Demarrer();
}

    private void Afficher(UIDocument ecran)
    {
        ecran.rootVisualElement.style.display = DisplayStyle.Flex;
    }

    private void Cacher(UIDocument ecran)
    {
        ecran.rootVisualElement.style.display = DisplayStyle.None;
    }
}
using UnityEngine;
using UnityEngine.UIElements;

// Ce script g�re toute la navigation du parcours �tudiant :
// - la connexion
// - la bascule entre le tableau de bord, la salle d'attente et l'historique
//   via le menu de gauche.
//
// On glisse les 4 UIDocument dans les cases de l'inspecteur Unity.
public class NavigationEtudiant : MonoBehaviour
{
    public UIDocument ecranConnexion;
    public UIDocument ecranTableauBord;
    public UIDocument ecranSalleAttente;
    public UIDocument ecranHistorique;

    private void OnEnable()
    {
        // --- Au d�marrage : on montre seulement la connexion ---
        Afficher(ecranConnexion);
        Cacher(ecranTableauBord);
        Cacher(ecranSalleAttente);
        Cacher(ecranHistorique);

        // --- Bouton de connexion ---
        Button boutonConnexion = ecranConnexion.rootVisualElement.Q<Button>("BoutonConnexion");
        if (boutonConnexion != null)
            boutonConnexion.clicked += Connexion;

        // --- Menus branch�s sur chaque �cran qui a une barre lat�rale ---
        BrancherMenus(ecranTableauBord);
        BrancherMenus(ecranSalleAttente);
        BrancherMenus(ecranHistorique);
    }

    // Attache les clics des 3 items de menu sur un �cran donn�.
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

    // --- Connexion ---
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

        if (courriel == "etudiant@cegep.ca" && motDePasse == "1234")
        {
            messageErreur.text = "";
            AllerAuTableauBord();
        }
        else
        {
            messageErreur.text = "Courriel ou mot de passe incorrect.";
        }
    }

    // --- Navigation entre �crans ---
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

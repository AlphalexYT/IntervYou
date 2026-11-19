using UnityEngine;
using UnityEngine.UIElements;

// Remplit la page "My Account" avec les infos de l'étudiant connecté
// et gère le changement de mot de passe.
// À mettre sur le MÊME objet que le UIDocument de MonCompte.uxml.
// NavigationEtudiant appelle Rafraichir() quand on arrive sur cet écran.
public class MonCompteController : MonoBehaviour
{
    private UIDocument document;
    private EtudiantAuthService authEtudiant;

    private bool boutonsBranches = false;
    private bool motsDePasseVisibles = false;

    private void Awake()
    {
        document = GetComponent<UIDocument>();
    }

    public void Rafraichir()
    {
        if (document == null || document.rootVisualElement == null) return;

        var racine = document.rootVisualElement;

        BrancherBoutons(racine);

        string prenom = string.IsNullOrEmpty(SessionEtudiant.Prenom) ? "" : SessionEtudiant.Prenom;
        string nom = string.IsNullOrEmpty(SessionEtudiant.Nom) ? "" : SessionEtudiant.Nom;
        string courriel = string.IsNullOrEmpty(SessionEtudiant.Courriel) ? "-" : SessionEtudiant.Courriel;

        string nomComplet = (prenom + " " + nom).Trim();
        if (nomComplet == "") nomComplet = "Student";

        // Les deux lettres dans le rond (première lettre du prénom + du nom)
        string initiales = "";
        if (prenom.Length > 0) initiales += prenom.Substring(0, 1).ToUpper();
        if (nom.Length > 0) initiales += nom.Substring(0, 1).ToUpper();
        if (initiales == "") initiales = "?";

        Ecrire(racine, "AvatarInitiales", initiales);
        Ecrire(racine, "CompteNom", nomComplet);
        Ecrire(racine, "ComptePrenom", prenom == "" ? "-" : prenom);
        Ecrire(racine, "CompteNomFamille", nom == "" ? "-" : nom);
        Ecrire(racine, "CompteCourriel", courriel);
        Ecrire(racine, "CompteId", SessionEtudiant.Id.ToString());
        Ecrire(racine, "CompteEntrevues", TableauBordController.CompterTentatives(SessionEtudiant.Id).ToString());

        // On repart avec les mots de passe cachés et le formulaire vide
        motsDePasseVisibles = false;
        ViderFormulaire(racine);
        AppliquerVisibilite(racine);

        // Section "Security question" (sert à récupérer un mot de passe oublié)
        RecuperationMotDePasse.AjouterSectionCompte(racine, Service, () => SessionEtudiant.Id);
    }

    private EtudiantAuthService Service()
    {
        if (authEtudiant == null)
            authEtudiant = new EtudiantAuthService();
        return authEtudiant;
    }

    // ---------------- Mot de passe ----------------

    private void BrancherBoutons(VisualElement racine)
    {
        if (boutonsBranches) return;

        Button changer = racine.Q<Button>("BoutonChangerMotDePasse");
        if (changer != null)
            changer.clicked += ChangerMotDePasse;

        Button voir = racine.Q<Button>("BoutonVoirMotDePasse");
        if (voir != null)
            voir.clicked += BasculerVisibilite;

        boutonsBranches = true;
    }

    private void BasculerVisibilite()
    {
        motsDePasseVisibles = !motsDePasseVisibles;
        AppliquerVisibilite(document.rootVisualElement);
    }

    // Montre ou cache ce qu'on tape dans les 3 champs.
    // Sécurité : le mot de passe ACTUEL n'est jamais affiché en clair (quelqu'un pourrait le lire par-dessus l'épaule).
    private void AppliquerVisibilite(VisualElement racine)
    {
        Ecrire(racine, "CompteMotDePasse", "********");

        foreach (string nom in new[] { "ChampAncienMotDePasse", "ChampNouveauMotDePasse", "ChampConfirmerMotDePasse" })
        {
            TextField champ = racine.Q<TextField>(nom);
            if (champ != null)
                champ.isPasswordField = !motsDePasseVisibles;
        }

        Button voir = racine.Q<Button>("BoutonVoirMotDePasse");
        if (voir != null)
            voir.text = motsDePasseVisibles ? "Hide passwords" : "Show passwords";
    }

    private void ChangerMotDePasse()
    {
        var racine = document.rootVisualElement;

        string ancien = racine.Q<TextField>("ChampAncienMotDePasse").value;
        string nouveau = racine.Q<TextField>("ChampNouveauMotDePasse").value;
        string confirmation = racine.Q<TextField>("ChampConfirmerMotDePasse").value;

        if (string.IsNullOrEmpty(ancien) || string.IsNullOrEmpty(nouveau) || string.IsNullOrEmpty(confirmation))
        {
            AfficherMessage("Please fill in all fields.", true);
            return;
        }

        string faible = EtudiantAuthService.VerifierMotDePasse(nouveau);
        if (faible != "")
        {
            AfficherMessage(faible, true);
            return;
        }

        if (nouveau != confirmation)
        {
            AfficherMessage("The new passwords do not match.", true);
            return;
        }

        if (nouveau == ancien)
        {
            AfficherMessage("The new password must be different from the current one.", true);
            return;
        }

        if (authEtudiant == null)
            authEtudiant = new EtudiantAuthService();

        string erreur = authEtudiant.ChangerMotDePasse(SessionEtudiant.Id, ancien, nouveau);
        if (erreur != "")
        {
            AfficherMessage(erreur, true);
            return;
        }

        SessionEtudiant.MotDePasse = nouveau;
        ViderFormulaire(racine);
        AppliquerVisibilite(racine);
        AfficherMessage("Password updated.", false);
    }

    private void ViderFormulaire(VisualElement racine)
    {
        foreach (string nom in new[] { "ChampAncienMotDePasse", "ChampNouveauMotDePasse", "ChampConfirmerMotDePasse" })
        {
            TextField champ = racine.Q<TextField>(nom);
            if (champ != null)
                champ.value = "";
        }
        AfficherMessage("", false);
    }

    private void AfficherMessage(string texte, bool erreur)
    {
        Label message = document.rootVisualElement.Q<Label>("MessageMotDePasse");
        if (message == null) return;

        message.text = texte;
        message.style.color = erreur ? new Color(0.75f, 0.22f, 0.17f) : new Color(0.15f, 0.6f, 0.3f);
    }

    private void Ecrire(VisualElement racine, string nomElement, string texte)
    {
        Label label = racine.Q<Label>(nomElement);
        if (label != null)
            label.text = texte;
    }
}

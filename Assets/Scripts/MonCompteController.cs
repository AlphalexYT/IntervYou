using UnityEngine;
using UnityEngine.UIElements;

// Page "My Account" : infos de l'étudiant connecté, changement de mot de passe, question de sécurité.
// Sur le même objet que le UIDocument de MonCompte.uxml. NavigationEtudiant appelle Rafraichir().
public class MonCompteController : MonoBehaviour
{
    private static readonly string[] ChampsMotDePasse = { "ChampAncienMotDePasse", "ChampNouveauMotDePasse", "ChampConfirmerMotDePasse" };

    private readonly EtudiantAuthService authEtudiant = new EtudiantAuthService();
    private VisualElement racine;
    private bool motsDePasseVisibles;

    public void Rafraichir()
    {
        if (racine == null)
        {
            racine = GetComponent<UIDocument>().rootVisualElement;
            racine.Q<Button>("BoutonChangerMotDePasse").clicked += ChangerMotDePasse;
            racine.Q<Button>("BoutonVoirMotDePasse").clicked += () =>
            {
                motsDePasseVisibles = !motsDePasseVisibles;
                AppliquerVisibilite();
            };
        }

        string prenom = SessionEtudiant.Prenom ?? "";
        string nom = SessionEtudiant.Nom ?? "";
        string nomComplet = (prenom + " " + nom).Trim();
        // Les deux lettres dans le rond (première lettre du prénom + du nom)
        string initiales = (prenom.Length > 0 ? prenom.Substring(0, 1) : "") + (nom.Length > 0 ? nom.Substring(0, 1) : "");

        Ecrire("AvatarInitiales", initiales == "" ? "?" : initiales.ToUpper());
        Ecrire("CompteNom", nomComplet == "" ? "Student" : nomComplet);
        Ecrire("ComptePrenom", prenom == "" ? "-" : prenom);
        Ecrire("CompteNomFamille", nom == "" ? "-" : nom);
        Ecrire("CompteCourriel", string.IsNullOrEmpty(SessionEtudiant.Courriel) ? "-" : SessionEtudiant.Courriel);
        Ecrire("CompteId", SessionEtudiant.Id.ToString());
        Ecrire("CompteEntrevues", TentativeService.Compter(SessionEtudiant.Id).ToString());
        // Le mot de passe actuel n'est jamais affiché en clair
        Ecrire("CompteMotDePasse", "********");

        // On repart avec les mots de passe cachés et le formulaire vide
        motsDePasseVisibles = false;
        ViderFormulaire();
        AppliquerVisibilite();

        // Section "Security question" (sert à récupérer un mot de passe oublié)
        RecuperationMotDePasse.AjouterSectionCompte(racine);
    }

    // Montre ou cache ce qu'on tape dans les 3 champs
    private void AppliquerVisibilite()
    {
        foreach (string nom in ChampsMotDePasse)
            racine.Q<TextField>(nom).isPasswordField = !motsDePasseVisibles;
        racine.Q<Button>("BoutonVoirMotDePasse").text = motsDePasseVisibles ? "Hide passwords" : "Show passwords";
    }

    private void ChangerMotDePasse()
    {
        string ancien = racine.Q<TextField>(ChampsMotDePasse[0]).value;
        string nouveau = racine.Q<TextField>(ChampsMotDePasse[1]).value;
        string confirmation = racine.Q<TextField>(ChampsMotDePasse[2]).value;

        string erreur;
        if (ancien == "" || nouveau == "" || confirmation == "")
            erreur = "Please fill in all fields.";
        else if (nouveau != confirmation)
            erreur = "The new passwords do not match.";
        else if (nouveau == ancien)
            erreur = "The new password must be different from the current one.";
        else
            erreur = authEtudiant.ChangerMotDePasse(SessionEtudiant.Id, ancien, nouveau); // vérifie aussi la longueur

        if (erreur != null)
        {
            AfficherMessage(erreur, true);
            return;
        }
        ViderFormulaire();
        AfficherMessage("Password updated.", false);
    }

    private void ViderFormulaire()
    {
        foreach (string nom in ChampsMotDePasse)
            racine.Q<TextField>(nom).value = "";
        AfficherMessage("", false);
    }

    private void AfficherMessage(string texte, bool erreur)
    {
        Label message = racine.Q<Label>("MessageMotDePasse");
        message.text = texte;
        message.style.color = erreur ? new Color(0.75f, 0.22f, 0.17f) : new Color(0.15f, 0.6f, 0.3f);
    }

    private void Ecrire(string nomElement, string texte) => racine.Q<Label>(nomElement).text = texte;
}

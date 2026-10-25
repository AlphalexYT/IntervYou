// Garde en mémoire l'étudiant connecté pendant toute la session de jeu.
// Accessible partout (static) : la connexion la remplit, les écrans la lisent.
public static class SessionEtudiant
{
    public static int Id;
    public static string Prenom;
    public static string Nom;
    public static string Courriel;   // rempli par NavigationEtudiant après la connexion
    public static string MotDePasse; // gardé en mémoire seulement (pour la page My Account)
    public static bool EstConnecte;

    public static void Ouvrir(int id, string prenom, string nom)
    {
        Id = id;
        Prenom = prenom;
        Nom = nom;
        EstConnecte = true;
    }

    public static void Fermer()
    {
        Id = 0;
        Prenom = "";
        Nom = "";
        Courriel = "";
        MotDePasse = "";
        EstConnecte = false;
    }
}
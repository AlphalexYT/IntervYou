// Rows of the database used by several teacher screens.

public class S_Enseignant
{
    public int IdEnseignant;
    public string Prenom;
    public string Nom;
    public string Courriel;
    public string DateCreation;
}

public class S_Niveau
{
    public int IdNiveau;
    public string Nom;
    public string Description;
    public int Ordre;
}

public class S_Questionnaire
{
    public int IdQuestionnaire;
    public string Titre;
    public string Description;
    public int IdNiveau;
}

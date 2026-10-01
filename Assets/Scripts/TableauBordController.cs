using UnityEngine;
using UnityEngine.UIElements;
using Microsoft.Data.Sqlite;

// À attacher sur le MÊME objet que le UIDocument du tableau de bord.
// NavigationEtudiant appelle Rafraichir() quand on arrive sur cet écran.
public class TableauBordController : MonoBehaviour
{
    private UIDocument document;

    private void Awake()
    {
        document = GetComponent<UIDocument>();
    }

    public void Rafraichir()
    {
        var racine = document.rootVisualElement;

        // 1. Le vrai prénom de l'étudiant connecté
        Label titre = racine.Q<Label>("TitreBonjour");
        if (titre != null)
            titre.text = "Bonjour, " + SessionEtudiant.Prenom;

        // 2. Nombre de tentatives de cet étudiant
        int nbTentatives = CompterTentatives(SessionEtudiant.Id);

        Label statEntrevues = racine.Q<Label>("StatEntrevues");
        if (statEntrevues != null)
            statEntrevues.text = nbTentatives.ToString();

        // Pas encore de calcul de score -> on laisse un tiret
        Label statScore = racine.Q<Label>("StatScore");
        if (statScore != null)
            statScore.text = "—";

        // 3. Liste des pratiques : on vide les fausses lignes.
        // Si l'étudiant n'a rien fait, on affiche un message.
        VisualElement liste = racine.Q<VisualElement>("ListePratiques");
        if (liste != null)
        {
            liste.Clear();

            if (nbTentatives == 0)
            {
                Label vide = new Label("Aucune pratique pour l'instant. Va dans « Salle d'attente » pour commencer.");
                vide.AddToClassList("cellule");
                liste.Add(vide);
            }
        }
    }

    private int CompterTentatives(int idEtudiant)
    {
        try
        {
            string chemin = System.IO.Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
            using (var connection = new SqliteConnection("Data Source=" + chemin))
            {
                connection.Open();
                var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM Tentative WHERE idEtudiant = @id;";
                command.Parameters.AddWithValue("@id", idEtudiant);
                return (int)(long)command.ExecuteScalar();
            }
        }
        catch
        {
            // Table Tentative pas encore prête -> on affiche 0 sans planter
            return 0;
        }
    }
}

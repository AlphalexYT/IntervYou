using UnityEngine;
using UnityEngine.UIElements;
using System.Collections.Generic;

// Ce script remplit la salle d'attente avec les vraies questions
// tirées de la base de données (via QuestionService).
// À attacher à l'objet EcranSalleAttente.
public class SalleAttenteControler : MonoBehaviour
{
    // Quel questionnaire on affiche.
    // 1 = "General Interview" (niveau débutant), déjà présent dans la base.
    public int idQuestionnaire = 1;

    private QuestionService questionService;

    private void OnEnable()
    {
        questionService = new QuestionService();

        // On récupère la racine de CET écran (la salle d'attente)
        var racine = GetComponent<UIDocument>().rootVisualElement;

        // On trouve le conteneur vide défini dans le UXML
        VisualElement liste = racine.Q<VisualElement>("ListeQuestions");
        if (liste == null) return;

        // On vide le conteneur au cas où
        liste.Clear();

        // On demande à la base les vraies questions de ce questionnaire
        List<S_Questions> questions =
            questionService.GetQuestionsByQuestionnaire(idQuestionnaire);

        // Pour chaque question, on crée une ligne à l'écran
        foreach (S_Questions q in questions)
        {
            VisualElement ligne = new VisualElement();
            ligne.AddToClassList("ligne");

            Label texte = new Label(q.Ordre + ". " + q.Texte);
            texte.AddToClassList("cellule");

            ligne.Add(texte);
            liste.Add(ligne);
        }

        // Message de secours si rien n'est trouvé
        if (questions.Count == 0)
        {
            Label vide = new Label(
                "Aucune question trouvée. Vérifie que l'objet DatabaseManager est bien dans la scène.");
            vide.AddToClassList("cellule");
            liste.Add(vide);
        }
    }
}

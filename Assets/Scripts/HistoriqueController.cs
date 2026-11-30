using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

// Page "History" : les tentatives de l'étudiant connecté (date, heures, devoir, durée, score ou état).
// Sur le même objet que le UIDocument de Historique.uxml. NavigationEtudiant appelle Rafraichir().
public class HistoriqueController : MonoBehaviour
{
    private readonly TentativeService service = new TentativeService();

    public void Rafraichir()
    {
        VisualElement liste = GetComponent<UIDocument>().rootVisualElement.Q("ListeTentatives");
        liste.Clear();

        var tentatives = service.Lister(SessionEtudiant.Id);
        foreach (TentativeAffichee t in tentatives)
            liste.Add(CreerLigne(t));

        if (tentatives.Count == 0)
        {
            Label vide = new Label("No attempts yet. Start an interview from the Waiting Room.");
            vide.AddToClassList("cellule");
            vide.style.paddingTop = 14;
            liste.Add(vide);
        }
    }

    private static VisualElement CreerLigne(TentativeAffichee t)
    {
        // La date est enregistrée à la FIN de l'entrevue : le début = fin - durée
        string date = t.Date;
        string heures = "";
        if (DateTime.TryParseExact(t.Date, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fin))
        {
            date = fin.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
            heures = fin.AddSeconds(-t.DureeSecondes).ToString("HH:mm") + " - " + fin.ToString("HH:mm");
        }

        var ligne = new VisualElement();
        ligne.AddToClassList("ligne");
        ligne.Add(Cellule(date, 20));
        ligne.Add(Cellule(heures, 20));
        ligne.Add(Cellule(t.Questionnaire, 28));
        ligne.Add(Cellule((t.DureeSecondes / 60).ToString("00") + ":" + (t.DureeSecondes % 60).ToString("00"), 15));
        // Score de l'enseignant s'il existe, sinon : envoyée (en attente de note) ou simple pratique
        ligne.Add(Cellule(t.Score > 0 ? Mathf.RoundToInt(t.Score) + " %" : t.EstRemise ? "Sent - pending" : "Practice (not sent)", 17));
        return ligne;
    }

    private static Label Cellule(string texte, float largeurPourcent)
    {
        var cellule = new Label(texte);
        cellule.AddToClassList("cellule");
        cellule.style.width = Length.Percent(largeurPourcent);
        return cellule;
    }
}

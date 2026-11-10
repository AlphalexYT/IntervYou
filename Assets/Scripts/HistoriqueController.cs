using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Remplit la page "History" avec les tentatives de l'étudiant connecté
// (date, heure, durée, questionnaire, score).
// À mettre sur le MÊME objet que le UIDocument de Historique.uxml.
// NavigationEtudiant appelle Rafraichir() quand on arrive sur cet écran.
public class HistoriqueController : MonoBehaviour
{
    private UIDocument document;
    private TentativeService service;

    private void Awake()
    {
        document = GetComponent<UIDocument>();
    }

    public void Rafraichir()
    {
        if (document == null) document = GetComponent<UIDocument>();
        if (document == null || document.rootVisualElement == null) return;
        if (service == null) service = new TentativeService();

        VisualElement liste = document.rootVisualElement.Q<VisualElement>("ListeTentatives");
        if (liste == null) return;

        liste.Clear();

        List<TentativeAffichee> tentatives = service.Lister(SessionEtudiant.Id);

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

    private VisualElement CreerLigne(TentativeAffichee t)
    {
        var ligne = new VisualElement();
        ligne.AddToClassList("ligne");

        // La date est enregistrée à la FIN de l'entrevue : le début = fin - durée
        string date = t.Date;
        string heures = "";
        System.DateTime fin;
        if (System.DateTime.TryParseExact(t.Date, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out fin))
        {
            System.DateTime debut = fin.AddSeconds(-t.DureeSecondes);
            date = fin.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
            heures = debut.ToString("HH:mm") + " - " + fin.ToString("HH:mm");
        }

        ligne.Add(Cellule(date, 20));
        ligne.Add(Cellule(heures, 20));
        ligne.Add(Cellule(t.Questionnaire, 28));
        ligne.Add(Cellule(FormaterDuree(t.DureeSecondes), 15));
        // Score de l'enseignant s'il existe, sinon : envoyée (en attente de note) ou simple pratique
        ligne.Add(Cellule(t.Score > 0 ? Mathf.RoundToInt(t.Score) + " %" : t.EstRemise ? "Sent - pending" : "Practice (not sent)", 17));

        return ligne;
    }

    private Label Cellule(string texte, float largeurPourcent)
    {
        var cellule = new Label(texte);
        cellule.AddToClassList("cellule");
        cellule.style.width = Length.Percent(largeurPourcent);
        return cellule;
    }

    private string FormaterDuree(int secondes)
    {
        return (secondes / 60).ToString("00") + ":" + (secondes % 60).ToString("00");
    }
}
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

// Remplit la page "History" avec les vraies tentatives de l'étudiant connecté.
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
        AfficherMessage("", false);
        Recharger();
    }

    private void Recharger()
    {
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
        ligne.style.alignItems = Align.FlexStart;

        ligne.Add(Cellule(t.Date, 18));
        ligne.Add(Cellule(t.Questionnaire, 27));
        ligne.Add(Cellule(FormaterDuree(t.DureeSecondes), 10));
        ligne.Add(Cellule(t.Score > 0 ? Mathf.RoundToInt(t.Score) + " %" : "Pending", 10));

        var zoneVideo = new VisualElement();
        zoneVideo.style.width = Length.Percent(35);
        AfficherVideo(zoneVideo, t);
        ligne.Add(zoneVideo);

        return ligne;
    }

    // Nom de la vidéo + boutons Play / Rename
    private void AfficherVideo(VisualElement zone, TentativeAffichee t)
    {
        zone.Clear();

        if (string.IsNullOrEmpty(t.VideoPath) || !File.Exists(t.VideoPath))
        {
            Label aucune = new Label("No video");
            aucune.AddToClassList("cellule");
            aucune.style.color = new Color(0.5f, 0.53f, 0.58f);
            zone.Add(aucune);
            return;
        }

        string nom = Path.GetFileNameWithoutExtension(t.VideoPath);

        Label labelNom = new Label(nom);
        labelNom.AddToClassList("cellule");
        labelNom.style.whiteSpace = WhiteSpace.Normal;
        labelNom.style.marginBottom = 6;

        var boutons = new VisualElement();
        boutons.style.flexDirection = FlexDirection.Row;
        boutons.Add(PetitBouton("Play", () => Ouvrir(t.VideoPath)));
        boutons.Add(PetitBouton("Rename", () => AfficherRenommer(zone, t, nom)));
        boutons.Add(PetitBouton("Delete", () => AfficherSupprimer(zone, t)));

        zone.Add(labelNom);
        zone.Add(boutons);
    }

    // Remplace le nom par un champ de texte
    private void AfficherRenommer(VisualElement zone, TentativeAffichee t, string nomActuel)
    {
        zone.Clear();

        var champ = new TextField();
        champ.value = nomActuel;
        champ.AddToClassList("champ");
        champ.style.height = 32;
        champ.style.marginBottom = 6;

        var boutons = new VisualElement();
        boutons.style.flexDirection = FlexDirection.Row;

        boutons.Add(PetitBouton("Save", () =>
        {
            string erreur = service.RenommerVideo(t.Id, champ.value);
            if (erreur != "")
            {
                AfficherMessage(erreur, true);
                return;
            }

            Recharger();
            AfficherMessage("Video renamed.", false);
        }));

        boutons.Add(PetitBouton("Cancel", () =>
        {
            AfficherMessage("", false);
            AfficherVideo(zone, t);
        }));

        zone.Add(champ);
        zone.Add(boutons);
    }

    // Demande confirmation avant de supprimer
    private void AfficherSupprimer(VisualElement zone, TentativeAffichee t)
    {
        zone.Clear();

        Label question = new Label("Delete this video?");
        question.AddToClassList("cellule");
        question.style.marginBottom = 6;

        var boutons = new VisualElement();
        boutons.style.flexDirection = FlexDirection.Row;

        boutons.Add(PetitBouton("Yes, delete", () =>
        {
            string erreur = service.SupprimerVideo(t.Id);
            if (erreur != "")
            {
                AfficherMessage(erreur, true);
                AfficherVideo(zone, t);
                return;
            }

            Recharger();
            AfficherMessage("Video deleted.", false);
        }));

        boutons.Add(PetitBouton("Cancel", () =>
        {
            AfficherMessage("", false);
            AfficherVideo(zone, t);
        }));

        zone.Add(question);
        zone.Add(boutons);
    }

    // Ouvre la vidéo avec le lecteur par défaut de l'ordinateur
    private void Ouvrir(string chemin)
    {
        if (!File.Exists(chemin))
        {
            AfficherMessage("The video file was not found.", true);
            return;
        }

        Application.OpenURL("file:///" + chemin.Replace("\\", "/"));
    }

    private Button PetitBouton(string texte, System.Action action)
    {
        var bouton = new Button(action);
        bouton.text = texte;
        bouton.AddToClassList("bouton-secondaire");
        bouton.AddToClassList("bouton-petit");
        return bouton;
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

    private void AfficherMessage(string texte, bool erreur)
    {
        if (document == null || document.rootVisualElement == null) return;

        Label message = document.rootVisualElement.Q<Label>("MessageHistorique");
        if (message == null) return;

        message.text = texte;
        message.style.color = erreur ? new Color(0.75f, 0.22f, 0.17f) : new Color(0.15f, 0.6f, 0.3f);
    }
}
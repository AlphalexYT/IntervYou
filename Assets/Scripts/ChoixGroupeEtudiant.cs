using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;

// Groupe choisi par l'étudiant pour un devoir.
// L'enseignant exporte les groupes du niveau avec le devoir ; après l'import, l'étudiant choisit le sien
// (modifiable depuis le tableau de bord). Le choix part avec l'export : à l'import, l'enseignant
// n'a plus à placer l'étudiant dans un groupe.
// Gardé par étudiant ET par devoir (les devoirs importés sont partagés par tous les comptes du PC).
public static class ChoixGroupeEtudiant
{
    private static string Connexion => "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    private static void AssurerTable(SqliteConnection c)
    {
        using (SqliteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS ChoixGroupeEtudiant(
                idEtudiant INTEGER NOT NULL,
                nomDevoir TEXT NOT NULL,
                idGroupe INTEGER NOT NULL,
                nomGroupe TEXT NOT NULL,
                PRIMARY KEY(idEtudiant, nomDevoir));";
            cmd.ExecuteNonQuery();
        }
    }

    // Groupes exportés avec le devoir (sans doublon)
    public static List<GroupeJson> GroupesDe(DevoirImporte devoir)
    {
        var groupes = new List<GroupeJson>();
        if (devoir == null || devoir.Catalogues == null) return groupes;
        foreach (CatalogueJson c in devoir.Catalogues)
        {
            if (c == null || c.Groupes == null) continue;
            foreach (GroupeJson g in c.Groupes)
                if (g != null && !string.IsNullOrWhiteSpace(g.Nom) && !groupes.Exists(x => x.IdGroupe == g.IdGroupe))
                    groupes.Add(g);
        }
        return groupes;
    }

    // Groupe choisi par l'étudiant connecté pour ce devoir (null si aucun choix)
    public static GroupeJson Lire(int idEtudiant, DevoirImporte devoir)
    {
        if (idEtudiant <= 0 || devoir == null || string.IsNullOrEmpty(devoir.NomDevoir)) return null;
        try
        {
            using (var c = new SqliteConnection(Connexion))
            {
                c.Open();
                AssurerTable(c);
                using (SqliteCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = "SELECT idGroupe, nomGroupe FROM ChoixGroupeEtudiant WHERE idEtudiant=@e AND nomDevoir=@d;";
                    cmd.Parameters.AddWithValue("@e", idEtudiant);
                    cmd.Parameters.AddWithValue("@d", devoir.NomDevoir);
                    using (SqliteDataReader r = cmd.ExecuteReader())
                        if (r.Read()) return new GroupeJson { IdGroupe = r.GetInt32(0), Nom = r.GetString(1) };
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GROUPE] Choix de groupe illisible : " + e.Message);
        }
        return null;
    }

    public static bool Enregistrer(int idEtudiant, DevoirImporte devoir, GroupeJson groupe)
    {
        if (idEtudiant <= 0 || devoir == null || groupe == null) return false;
        try
        {
            using (var c = new SqliteConnection(Connexion))
            {
                c.Open();
                AssurerTable(c);
                using (SqliteCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = @"INSERT INTO ChoixGroupeEtudiant(idEtudiant, nomDevoir, idGroupe, nomGroupe) VALUES(@e, @d, @g, @n)
                        ON CONFLICT(idEtudiant, nomDevoir) DO UPDATE SET idGroupe=excluded.idGroupe, nomGroupe=excluded.nomGroupe;";
                    cmd.Parameters.AddWithValue("@e", idEtudiant);
                    cmd.Parameters.AddWithValue("@d", devoir.NomDevoir);
                    cmd.Parameters.AddWithValue("@g", groupe.IdGroupe);
                    cmd.Parameters.AddWithValue("@n", groupe.Nom);
                    cmd.ExecuteNonQuery();
                }
            }
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GROUPE] Choix de groupe non enregistré : " + e.Message);
            return false;
        }
    }

    // ---------------- Fenêtre "Which group are you in?" ----------------

    // Ouvre la fenêtre de choix par-dessus l'écran (racine). apresChoix est appelé quand un groupe est choisi.
    public static void OuvrirFenetre(VisualElement racine, DevoirImporte devoir, Action<GroupeJson> apresChoix, Action plusTard = null)
    {
        List<GroupeJson> groupes = GroupesDe(devoir);
        if (racine == null || groupes.Count == 0) return;
        GroupeJson actuel = Lire(SessionEtudiant.Id, devoir);

        VisualElement ancien = racine.Q<VisualElement>("FenetreChoixGroupe");
        ancien?.RemoveFromHierarchy();

        var voile = new VisualElement { name = "FenetreChoixGroupe" };
        voile.style.position = Position.Absolute;
        voile.style.left = 0; voile.style.top = 0; voile.style.right = 0; voile.style.bottom = 0;
        voile.style.backgroundColor = new Color(0.06f, 0.10f, 0.18f, 0.92f);
        voile.style.alignItems = Align.Center;
        voile.style.justifyContent = Justify.Center;

        var carte = new VisualElement();
        carte.style.backgroundColor = Color.white;
        carte.style.width = 500;
        carte.style.maxWidth = Length.Percent(92);
        carte.style.paddingTop = 24; carte.style.paddingBottom = 20;
        carte.style.paddingLeft = 26; carte.style.paddingRight = 26;
        Arrondir(carte, 14);

        var titre = new Label("Which group are you in?");
        titre.style.fontSize = 22;
        titre.style.unityFontStyleAndWeight = FontStyle.Bold;
        titre.style.color = new Color(0.11f, 0.22f, 0.42f);
        carte.Add(titre);

        string niveau = "";
        foreach (CatalogueJson c in devoir.Catalogues) if (c != null && !string.IsNullOrEmpty(c.NomNiveau)) { niveau = c.NomNiveau; break; }
        var texte = new Label("Your teacher created these groups" + (niveau == "" ? "" : " for " + niveau)
            + ". Choose yours: your teacher will receive your interview in this group. You can change it later from the Dashboard.");
        texte.style.fontSize = 14;
        texte.style.whiteSpace = WhiteSpace.Normal;
        texte.style.color = new Color(0.20f, 0.23f, 0.30f);
        texte.style.marginTop = 4; texte.style.marginBottom = 14;
        carte.Add(texte);

        foreach (GroupeJson g in groupes)
        {
            GroupeJson choisi = g;
            bool estActuel = actuel != null && actuel.IdGroupe == g.IdGroupe;
            var bouton = new Button(() =>
            {
                if (Enregistrer(SessionEtudiant.Id, devoir, choisi))
                {
                    voile.RemoveFromHierarchy();
                    apresChoix?.Invoke(choisi);
                }
            }) { name = "BoutonGroupe_" + g.IdGroupe, text = g.Nom + (estActuel ? "   (current)" : "") };
            bouton.style.height = 44;
            bouton.style.fontSize = 16;
            bouton.style.marginLeft = 0; bouton.style.marginRight = 0; bouton.style.marginBottom = 8;
            bouton.style.unityTextAlign = TextAnchor.MiddleLeft;
            bouton.style.paddingLeft = 16;
            bouton.style.backgroundColor = estActuel ? new Color(0.11f, 0.22f, 0.42f) : new Color(0.93f, 0.95f, 0.98f);
            bouton.style.color = estActuel ? Color.white : new Color(0.11f, 0.22f, 0.42f);
            bouton.style.borderTopWidth = 1; bouton.style.borderBottomWidth = 1; bouton.style.borderLeftWidth = 1; bouton.style.borderRightWidth = 1;
            Color bord = new Color(0.78f, 0.82f, 0.88f);
            bouton.style.borderTopColor = bord; bouton.style.borderBottomColor = bord; bouton.style.borderLeftColor = bord; bouton.style.borderRightColor = bord;
            Arrondir(bouton, 8);
            carte.Add(bouton);
        }

        var plusTardBouton = new Button(() => { voile.RemoveFromHierarchy(); plusTard?.Invoke(); })
            { name = "BoutonGroupePlusTard", text = actuel != null ? "Keep my group" : "Choose later" };
        plusTardBouton.AddToClassList("bouton-secondaire");
        plusTardBouton.style.alignSelf = Align.FlexEnd;
        plusTardBouton.style.marginTop = 6;
        carte.Add(plusTardBouton);

        voile.Add(carte);
        racine.Add(voile);
        voile.BringToFront();
    }

    private static void Arrondir(VisualElement e, float r)
    {
        e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
        e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
    }
}

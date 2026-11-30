using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;

// Une ligne de la liste "History"
public class TentativeAffichee
{
    public int Id;
    public string Date;
    public string Questionnaire;
    public int DureeSecondes;
    public float Score;
    public bool EstRemise;   // envoyée à l'enseignant (zip exporté)
}

// Résumé d'une tentative pour le zip envoyé à l'enseignant (sans la vidéo)
public class TentativeResume
{
    public int Id;
    public string DateTentative;
    public int DureeSecondes;
    public int NbMotsCles;
    public int PointsMotsCles;
    public bool EstRemise;
}

// Enregistre et lit les tentatives de l'étudiant (table Tentative).
public class TentativeService
{
    // Sans les clés étrangères : le questionnaire du devoir importé n'existe pas forcément
    // dans la base de ce PC (il vient de la base de l'enseignant).
    // OFF est écrit explicitement : les connexions sont réutilisées (pool) et une connexion
    // ouverte avant par Db.Open() garde foreign_keys = ON.
    private static SqliteConnection Ouvrir()
    {
        var connection = new SqliteConnection(Db.ConnectionString);
        connection.Open();
        connection.Exec("PRAGMA foreign_keys = OFF;");
        return connection;
    }

    // Crée une tentative. Retourne son id (0 si ça n'a pas marché).
    public int Enregistrer(int idEtudiant, int idQuestionnaire, int dureeSecondes, string videoPath, string nomDevoir,
        int nbMotsCles, int pointsMotsCles)
    {
        try
        {
            using (SqliteConnection db = Ouvrir())
            {
                db.Exec(@"INSERT INTO Tentative(idEtudiant, idQuestionnaire, dateTentative, dureeSecondes, videoPath, nomDevoir,
                                                nbMotsCles, pointsMotsCles, estRemise)
                          VALUES(@etudiant, @questionnaire, @date, @duree, @video, @devoir, @nbMots, @points, 0)",
                    "@etudiant", idEtudiant, "@questionnaire", idQuestionnaire, "@date", DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    "@duree", dureeSecondes, "@video", string.IsNullOrEmpty(videoPath) ? null : videoPath,
                    "@devoir", string.IsNullOrEmpty(nomDevoir) ? null : nomDevoir, "@nbMots", nbMotsCles, "@points", pointsMotsCles);
                return db.LastId();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TENTATIVE] Impossible d'enregistrer : " + e.Message);
            return 0;
        }
    }

    // Marque la tentative comme remise (zip envoyé à l'enseignant)
    public void MarquerRemise(int idTentative)
    {
        if (idTentative <= 0) return;
        using (SqliteConnection db = Ouvrir())
            db.Exec("UPDATE Tentative SET estRemise = 1 WHERE idTentative = @id", "@id", idTentative);
    }

    // Toutes les tentatives d'un étudiant pour UN devoir (la plus ancienne en premier)
    public List<TentativeResume> ListerPourDevoir(int idEtudiant, string nomDevoir)
    {
        if (string.IsNullOrEmpty(nomDevoir)) return new List<TentativeResume>();
        using (SqliteConnection db = Ouvrir())
            return db.Rows(@"SELECT idTentative, substr(dateTentative, 1, 16), dureeSecondes, nbMotsCles, pointsMotsCles, estRemise
                             FROM Tentative WHERE idEtudiant = @id AND nomDevoir = @devoir ORDER BY idTentative",
                r => new TentativeResume
                {
                    Id = r.Int(0), DateTentative = r.Str(1), DureeSecondes = r.Int(2),
                    NbMotsCles = r.Int(3), PointsMotsCles = r.Int(4), EstRemise = r.Int(5) != 0
                },
                "@id", idEtudiant, "@devoir", nomDevoir);
    }

    // Toutes les tentatives d'un étudiant, la plus récente en premier (page History)
    public List<TentativeAffichee> Lister(int idEtudiant)
    {
        using (SqliteConnection db = Ouvrir())
            return db.Rows(@"SELECT t.idTentative, t.dateTentative, t.dureeSecondes, t.score,
                                    COALESCE(t.nomDevoir, q.titre, 'Interview'), t.estRemise
                             FROM Tentative t LEFT JOIN Questionnaire q ON q.idQuestionnaire = t.idQuestionnaire
                             WHERE t.idEtudiant = @id ORDER BY t.idTentative DESC",
                r => new TentativeAffichee
                {
                    Id = r.Int(0), Date = r.Str(1), DureeSecondes = r.Int(2), Score = (float)r.Dbl(3),
                    Questionnaire = r.Str(4), EstRemise = r.Int(5) != 0
                },
                "@id", idEtudiant);
    }

    // Nombre d'entrevues faites (tableau de bord et My Account)
    public static int Compter(int idEtudiant)
    {
        using (SqliteConnection db = Ouvrir())
            return (int)db.Number("SELECT COUNT(*) FROM Tentative WHERE idEtudiant = @id", "@id", idEtudiant);
    }

    // Enlève les caractères interdits dans un nom de fichier (et le ".mp4" s'il est tapé)
    public static string NettoyerNom(string nom)
    {
        if (string.IsNullOrWhiteSpace(nom)) return "";

        foreach (char c in Path.GetInvalidFileNameChars())
            nom = nom.Replace(c.ToString(), "");

        nom = nom.Trim();
        if (nom.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            nom = nom.Substring(0, nom.Length - 4).Trim();
        nom = nom.TrimEnd('.');
        if (nom.Length > 80)
            nom = nom.Substring(0, 80).Trim();
        return nom;
    }
}

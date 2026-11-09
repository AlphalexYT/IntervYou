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
    public string VideoPath;
}

// Enregistre et lit les tentatives (table Tentative) + renomme les vidéos.
public class TentativeService
{
    private string connectionString;

    public TentativeService()
    {
        string chemin = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = "Data Source=" + chemin;
        AjouterColonneNomDevoir();
    }

    // Ajoute la colonne "nomDevoir" (nom du fichier du devoir) si elle n'existe pas encore.
    // Les anciennes tentatives gardent le nom du questionnaire de la base.
    private void AjouterColonneNomDevoir()
    {
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                var verif = connection.CreateCommand();
                verif.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Tentative') WHERE name = 'nomDevoir';";
                if ((long)verif.ExecuteScalar() > 0) return;

                var ajout = connection.CreateCommand();
                ajout.CommandText = "ALTER TABLE Tentative ADD COLUMN nomDevoir TEXT;";
                ajout.ExecuteNonQuery();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TENTATIVE] Colonne nomDevoir impossible à ajouter : " + e.Message);
        }
    }

    // Ancienne version (sans nom de devoir) : toujours utilisable
    public int Enregistrer(int idEtudiant, int idQuestionnaire, int dureeSecondes, string videoPath)
    {
        return Enregistrer(idEtudiant, idQuestionnaire, dureeSecondes, videoPath, null);
    }

    // Crée une tentative. Retourne son id (0 si ça n'a pas marché).
    public int Enregistrer(int idEtudiant, int idQuestionnaire, int dureeSecondes, string videoPath, string nomDevoir)
    {
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                var command = connection.CreateCommand();
                command.CommandText = @"
                    INSERT INTO Tentative (idEtudiant, idQuestionnaire, dateTentative, dureeSecondes, videoPath, nomDevoir)
                    VALUES (@etudiant, @questionnaire, @date, @duree, @video, @devoir);";
                command.Parameters.AddWithValue("@etudiant", idEtudiant);
                command.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                command.Parameters.AddWithValue("@date", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                command.Parameters.AddWithValue("@duree", dureeSecondes);
                command.Parameters.AddWithValue("@video", string.IsNullOrEmpty(videoPath) ? (object)DBNull.Value : videoPath);
                command.Parameters.AddWithValue("@devoir", string.IsNullOrEmpty(nomDevoir) ? (object)DBNull.Value : nomDevoir);
                command.ExecuteNonQuery();

                var idCmd = connection.CreateCommand();
                idCmd.CommandText = "SELECT last_insert_rowid();";
                return (int)(long)idCmd.ExecuteScalar();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TENTATIVE] Impossible d'enregistrer : " + e.Message);
            return 0;
        }
    }

    // Quand la vidéo est enfin prête, on l'ajoute à la tentative
    public void DefinirVideo(int idTentative, string videoPath)
    {
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                var command = connection.CreateCommand();
                command.CommandText = "UPDATE Tentative SET videoPath = @video WHERE idTentative = @id;";
                command.Parameters.AddWithValue("@video", videoPath);
                command.Parameters.AddWithValue("@id", idTentative);
                command.ExecuteNonQuery();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TENTATIVE] Impossible d'ajouter la vidéo : " + e.Message);
        }
    }

    // Toutes les tentatives d'un étudiant, la plus récente en premier
    public List<TentativeAffichee> Lister(int idEtudiant)
    {
        var resultats = new List<TentativeAffichee>();

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                var command = connection.CreateCommand();
                command.CommandText = @"
                    SELECT t.idTentative, t.dateTentative, t.dureeSecondes, t.score, t.videoPath,
                           COALESCE(t.nomDevoir, q.titre, 'Interview')
                    FROM Tentative t
                    LEFT JOIN Questionnaire q ON q.idQuestionnaire = t.idQuestionnaire
                    WHERE t.idEtudiant = @id
                    ORDER BY t.idTentative DESC;";
                command.Parameters.AddWithValue("@id", idEtudiant);

                using (var lecteur = command.ExecuteReader())
                {
                    while (lecteur.Read())
                    {
                        resultats.Add(new TentativeAffichee
                        {
                            Id = lecteur.GetInt32(0),
                            Date = lecteur.IsDBNull(1) ? "" : lecteur.GetString(1),
                            DureeSecondes = lecteur.IsDBNull(2) ? 0 : lecteur.GetInt32(2),
                            Score = lecteur.IsDBNull(3) ? 0f : (float)lecteur.GetDouble(3),
                            VideoPath = lecteur.IsDBNull(4) ? "" : lecteur.GetString(4),
                            Questionnaire = lecteur.GetString(5)
                        });
                    }
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TENTATIVE] Impossible de lire les tentatives : " + e.Message);
        }

        return resultats;
    }

    // Renomme le fichier vidéo ET met à jour la base. Retourne "" si ok, sinon l'erreur.
    public string RenommerVideo(int idTentative, string nouveauNom)
    {
        nouveauNom = NettoyerNom(nouveauNom);
        if (nouveauNom == "")
            return "Please enter a name for the video.";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                var lecture = connection.CreateCommand();
                lecture.CommandText = "SELECT videoPath FROM Tentative WHERE idTentative = @id;";
                lecture.Parameters.AddWithValue("@id", idTentative);
                object valeur = lecture.ExecuteScalar();

                string ancienChemin = (valeur == null || valeur == DBNull.Value) ? "" : (string)valeur;
                if (ancienChemin == "" || !File.Exists(ancienChemin))
                    return "The video file was not found.";

                string nouveauChemin = Path.Combine(Path.GetDirectoryName(ancienChemin), nouveauNom + ".mp4");

                // Même nom : rien à faire
                if (string.Equals(nouveauChemin, ancienChemin, StringComparison.OrdinalIgnoreCase))
                    return "";

                if (File.Exists(nouveauChemin))
                    return "A video with this name already exists.";

                File.Move(ancienChemin, nouveauChemin);

                var maj = connection.CreateCommand();
                maj.CommandText = "UPDATE Tentative SET videoPath = @video WHERE idTentative = @id;";
                maj.Parameters.AddWithValue("@video", nouveauChemin);
                maj.Parameters.AddWithValue("@id", idTentative);
                maj.ExecuteNonQuery();

                return "";
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TENTATIVE] Renommage impossible : " + e.Message);
            return "Could not rename the video. Is it open in a video player?";
        }
    }

    // Supprime le fichier vidéo et l'enlève de la tentative (la tentative reste dans l'historique)
    public string SupprimerVideo(int idTentative)
    {
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                var lecture = connection.CreateCommand();
                lecture.CommandText = "SELECT videoPath FROM Tentative WHERE idTentative = @id;";
                lecture.Parameters.AddWithValue("@id", idTentative);
                object valeur = lecture.ExecuteScalar();

                string chemin = (valeur == null || valeur == DBNull.Value) ? "" : (string)valeur;
                if (chemin != "" && File.Exists(chemin))
                    File.Delete(chemin);

                var maj = connection.CreateCommand();
                maj.CommandText = "UPDATE Tentative SET videoPath = NULL WHERE idTentative = @id;";
                maj.Parameters.AddWithValue("@id", idTentative);
                maj.ExecuteNonQuery();

                return "";
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TENTATIVE] Suppression impossible : " + e.Message);
            return "Could not delete the video. Is it open in a video player?";
        }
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
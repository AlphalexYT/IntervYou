using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Microsoft.Data.Sqlite;

[Serializable]
public class S_Glossaire
{
    public int idGlossaire;
    public string nom;
    public string description;
}

[Serializable]
public class S_MotGlossaire
{
    public int idMotGlossaire;
    public string mot;
    public string definition;
    public int idGlossaire;
}

public class GlossaryService
{
    private string connectionString;

    public GlossaryService()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";
    }

    // Récupère tous les glossaires (les catégories de dictionnaires)
    public List<S_Glossaire> GetGlossaires()
    {
        List<S_Glossaire> list = new List<S_Glossaire>();
        string sql = "SELECT idGlossaire, nom, description FROM Glossaire;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = sql;
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            list.Add(new S_Glossaire
                            {
                                idGlossaire = reader.GetInt32(0),
                                nom = reader.GetString(1),
                                description = reader.IsDBNull(2) ? "" : reader.GetString(2)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[GLOSSARY SQL] Erreur GetGlossaires : {ex.Message}");
        }
        return list;
    }

    // Récupère tous les mots d'un glossaire précis
    public List<S_MotGlossaire> GetMotsDuGlossaire(int idGlossaire)
    {
        List<S_MotGlossaire> list = new List<S_MotGlossaire>();
        string sql = "SELECT idMotGlossaire, mot, definition, idGlossaire FROM MotGlossaire WHERE idGlossaire = @idGlossaire;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = sql;
                    cmd.Parameters.AddWithValue("@idGlossaire", idGlossaire);
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            list.Add(new S_MotGlossaire
                            {
                                idMotGlossaire = reader.GetInt32(0),
                                mot = reader.GetString(1),
                                definition = reader.GetString(2),
                                idGlossaire = reader.GetInt32(3)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[GLOSSARY SQL] Erreur GetMots : {ex.Message}");
        }
        return list;
    }

    // Ajoute un nouveau mot technique au dictionnaire
    public bool AddMotGlossaire(string mot, string definition, int idGlossaire)
    {
        string sql = "INSERT INTO MotGlossaire (mot, definition, idGlossaire) VALUES (@mot, @definition, @idGlossaire);";
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = sql;
                    cmd.Parameters.AddWithValue("@mot", mot);
                    cmd.Parameters.AddWithValue("@definition", definition);
                    cmd.Parameters.AddWithValue("@idGlossaire", idGlossaire);
                    return cmd.ExecuteNonQuery() > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[GLOSSARY SQL] Erreur AddMot : {ex.Message}");
            return false;
        }
    }

    // Supprime un mot du dictionnaire
    public bool DeleteMotGlossaire(int idMotGlossaire)
    {
        string sql = "DELETE FROM MotGlossaire WHERE idMotGlossaire = @id;";
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = sql;
                    cmd.Parameters.AddWithValue("@id", idMotGlossaire);
                    return cmd.ExecuteNonQuery() > 0;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[GLOSSARY SQL] Erreur DeleteMot : {ex.Message}");
            return false;
        }
    }
}

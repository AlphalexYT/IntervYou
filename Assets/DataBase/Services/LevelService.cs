using Microsoft.Data.Sqlite;
using UnityEngine;
using System.IO;
using System.Collections.Generic;

public class LevelService
{
    private string connectionString;

    public LevelService()
    {
        string dbPath = Path.Combine(
            Application.persistentDataPath,
            "InterviewSimulator.db"
        );

        connectionString = $"Data Source={dbPath}";
    }

    public List<S_Niveau> GetLevels()
    {
        List<S_Niveau> levels = new();

        using (var connection =
            new SqliteConnection(connectionString))
        {
            connection.Open();

            string sql =
                "SELECT * FROM Niveau ORDER BY ordre";

            using (var command =
                connection.CreateCommand())
            {
                command.CommandText = sql;

                using (var reader =
                    command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        levels.Add(new S_Niveau
                        {
                            IdNiveau = reader.GetInt32(0),
                            Nom = reader.GetString(1),
                            Description = reader.GetString(2),
                            Ordre = reader.GetInt32(3)
                        });
                    }

                    Debug.Log(connectionString);
                }
            }
        }

        return levels;
    }
}
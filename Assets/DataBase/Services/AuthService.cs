using Microsoft.Data.Sqlite;
using UnityEngine;
using System.IO;

public class AuthService : MonoBehaviour
{
    private string connectionString;

    public AuthService()
    {
        string dbPath = Path.Combine(
            Application.persistentDataPath,
            "InterviewSimulator.db"
        );

        connectionString = $"Data Source={dbPath}";
    }

    public bool Authenticate(
        string courriel,
        string motDePasse
    )
    {
        using (var connection =
               new SqliteConnection(connectionString))
        {
            connection.Open();

            string sql = @"
                SELECT COUNT(*)
                FROM Enseignant
                WHERE courriel = @courriel
                AND motDePasseHash = @motDePasse;
            ";

            using (var command =
                   connection.CreateCommand())
            {
                command.CommandText = sql;

                command.Parameters.AddWithValue(
                    "@courriel",
                    courriel
                );

                command.Parameters.AddWithValue(
                    "@motDePasse",
                    motDePasse
                );

                long count =
                    (long)command.ExecuteScalar();

                return count > 0;
            }
        }
    }
}
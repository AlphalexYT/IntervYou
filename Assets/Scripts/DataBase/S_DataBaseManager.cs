using UnityEngine;
using Microsoft.Data.Sqlite;
using System.IO;

public class DatabaseManager : MonoBehaviour
{
    void Start()
    {
        string dbPath = Path.Combine(
            Application.persistentDataPath,
            "InterviewSimulator.db"
        );

        string connectionString = $"Data Source={dbPath}";

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            string createTable = @"
                CREATE TABLE IF NOT EXISTS Etudiant (
                    idEtudiant INTEGER PRIMARY KEY AUTOINCREMENT,
                    prenom TEXT NOT NULL,
                    nom TEXT NOT NULL,
                    courriel TEXT UNIQUE,
                    motDePasseHash TEXT,
                    dateDerniereConnexion TEXT,
                    actif INTEGER DEFAULT 1,
                    dateCreation TEXT
                );
            ";

            var command = connection.CreateCommand();
            command.CommandText = createTable;
            command.ExecuteNonQuery();

            var insertCommand = connection.CreateCommand();

            insertCommand.CommandText = @"
INSERT INTO Etudiant
(
    prenom,
    nom,
    courriel,
    motDePasseHash,
    dateDerniereConnexion,
    actif,
    dateCreation
)
VALUES
(
    'Parfait',
    'AKAKPO',
    'parfait@test.com',
    'HASH123',
    '2026-09-18',
    1,
    '2026-09-18'
);
";

            insertCommand.ExecuteNonQuery();

            Debug.Log("Étudiant ajouté");

            var selectCommand = connection.CreateCommand();

            selectCommand.CommandText =
                "SELECT prenom, nom FROM Etudiant";

            using (var reader = selectCommand.ExecuteReader())
            {
                while (reader.Read())
                {
                    string prenom = reader.GetString(0);
                    string nom = reader.GetString(1);

                    Debug.Log($"Etudiant : {prenom} {nom}");
                }
            }

            Debug.Log("Table Etudiant créée");

            connection.Close();
        }
    }
}
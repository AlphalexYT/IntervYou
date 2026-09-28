using Microsoft.Data.Sqlite;
using System.Collections.Generic;
using UnityEngine;
using System.IO;

public class QuestionnaireService
{
    private string connectionString;

    public QuestionnaireService()
    {
        string dbPath =
            Path.Combine(
                Application.persistentDataPath,
                "InterviewSimulator.db"
            );

        connectionString =
            $"Data Source={dbPath}";
    }

    public List<S_Questionnaire>
        GetQuestionnairesByLevel(
            int idNiveau)
    {
        List<S_Questionnaire> list =
            new();

        using (var connection =
            new SqliteConnection(
                connectionString))
        {
            connection.Open();

            string sql =
                @"SELECT *
                  FROM Questionnaire
                  WHERE idNiveau = @idNiveau";

            using (var command =
                connection.CreateCommand())
            {
                command.CommandText = sql;

                command.Parameters.AddWithValue(
                    "@idNiveau",
                    idNiveau);

                using (var reader =
                    command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(
                            new S_Questionnaire
                            {
                                IdQuestionnaire =
                                    reader.GetInt32(0),

                                Titre =
                                    reader.GetString(1),

                                Description =
                                    reader.GetString(2),

                                IdNiveau =
                                    reader.GetInt32(3)
                            });
                    }
                }
            }
        }

        return list;
    }
}
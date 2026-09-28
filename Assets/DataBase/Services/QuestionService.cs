using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Microsoft.Data.Sqlite;


public class QuestionService
{
    private string connectionString;

    public QuestionService()
    {
        string dbPath =
            Path.Combine(
                Application.persistentDataPath,
                "InterviewSimulator.db"
            );

        connectionString =
            $"Data Source={dbPath}";
    }

    public List<S_Questions> GetQuestionsByQuestionnaire(
        int idQuestionnaire
    )
    {
        List<S_Questions> questions = new();

        using var connection =
            new SqliteConnection(connectionString);

        connection.Open();

        string sql =
            @"SELECT *
              FROM Question
              WHERE idQuestionnaire=@id";

        using var command =
            connection.CreateCommand();

        command.CommandText = sql;

        command.Parameters.AddWithValue(
            "@id",
            idQuestionnaire
        );

        using var reader =
            command.ExecuteReader();

        while (reader.Read())
        {
            questions.Add(
                new S_Questions
                {
                  

                   
                        IdQuestion = reader.GetInt32(0),
                        Texte = reader.GetString(1),
                        Ordre = reader.GetInt32(2),
                        IdQuestionnaire = reader.GetInt32(3)
                   

                    //IdQuestionnaire =
                    // reader.GetInt32(2)
                }
            );
        }

        return questions;
    }
}
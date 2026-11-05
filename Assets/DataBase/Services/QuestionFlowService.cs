using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;

// Raw rows of one questionnaire's interview flow, read from the database without any interpretation.
public sealed class FlowQuestion
{
    public int IdQuestion;
    public string Text;
    public int Order;
    public string QuestionType;
}

public sealed class FlowTrigger
{
    public int IdTrigger;
    public string Keyword;
    public int Points;
    public int IdSourceQuestion;
    public int? IdDestinationQuestion;

    // True when the source question belongs to another questionnaire (the trigger targets a question of this one).
    public bool IsExternalSource;
}

public sealed class QuestionFlowData
{
    public int IdQuestionnaire;
    public readonly List<FlowQuestion> Questions = new List<FlowQuestion>();
    public readonly List<FlowTrigger> Triggers = new List<FlowTrigger>();
}

/// <summary>
/// Read-only loading of a questionnaire's complete flow (questions + triggers) in two queries,
/// restricted to the authenticated teacher. Nothing is written to the database.
/// </summary>
public class QuestionFlowService
{
    // Mode=ReadOnly: this service can never write to, or create, the database file.
    // A missing database makes Open() throw instead of silently creating an empty file.
    private readonly string connectionString =
        "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db") + ";Mode=ReadOnly";

    public QuestionFlowData LoadQuestionnaireFlow(int idQuestionnaire)
    {
        QuestionFlowData data = new QuestionFlowData { IdQuestionnaire = idQuestionnaire };
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || idQuestionnaire <= 0)
            return data;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();

            // Ownership guard for both queries: a questionnaire of another teacher returns no data at all.
            using (SqliteCommand ownership = connection.CreateCommand())
            {
                ownership.CommandText = @"
                    SELECT COUNT(*)
                    FROM Questionnaire quiz
                    JOIN Niveau n ON n.idNiveau = quiz.idNiveau
                    WHERE quiz.idQuestionnaire = @questionnaire AND n.idEnseignant = @teacher;";
                ownership.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                ownership.Parameters.AddWithValue("@teacher", teacherId);
                if (Convert.ToInt32(ownership.ExecuteScalar()) != 1)
                    return data;
            }

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"
                    SELECT q.idQuestion, q.texte, q.ordre, COALESCE(q.typeQuestion, @mainType)
                    FROM Question q
                    JOIN Questionnaire quiz ON quiz.idQuestionnaire = q.idQuestionnaire
                    JOIN Niveau n ON n.idNiveau = quiz.idNiveau
                    WHERE q.idQuestionnaire = @questionnaire AND n.idEnseignant = @teacher
                    ORDER BY q.ordre, q.idQuestion;";
                command.Parameters.AddWithValue("@mainType", QuestionFlowAnalyzer.MainQuestionType);
                command.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                command.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        data.Questions.Add(new FlowQuestion
                        {
                            IdQuestion = reader.GetInt32(0),
                            Text = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            Order = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                            QuestionType = reader.IsDBNull(3) ? QuestionFlowAnalyzer.MainQuestionType : reader.GetString(3)
                        });
                    }
                }
            }

            // Triggers whose source is in this questionnaire, plus triggers from elsewhere that point into it
            // (the latter are only loaded so the analyzer can report them).
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"
                    SELECT d.idDeclencheur, d.motCle, d.points, d.idQuestionSource, d.idQuestionDestination,
                           CASE WHEN source.idQuestionnaire = @questionnaire THEN 0 ELSE 1 END
                    FROM Declencheur d
                    JOIN Question source ON source.idQuestion = d.idQuestionSource
                    JOIN Questionnaire sourceQuiz ON sourceQuiz.idQuestionnaire = source.idQuestionnaire
                    JOIN Niveau sourceLevel ON sourceLevel.idNiveau = sourceQuiz.idNiveau
                    LEFT JOIN Question destination ON destination.idQuestion = d.idQuestionDestination
                    WHERE sourceLevel.idEnseignant = @teacher
                      AND (source.idQuestionnaire = @questionnaire OR destination.idQuestionnaire = @questionnaire)
                    ORDER BY d.idDeclencheur;";
                command.Parameters.AddWithValue("@questionnaire", idQuestionnaire);
                command.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        data.Triggers.Add(new FlowTrigger
                        {
                            IdTrigger = reader.GetInt32(0),
                            Keyword = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            Points = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                            IdSourceQuestion = reader.GetInt32(3),
                            IdDestinationQuestion = reader.IsDBNull(4) ? (int?)null : reader.GetInt32(4),
                            IsExternalSource = Convert.ToInt32(reader.GetValue(5)) == 1
                        });
                    }
                }
            }
        }

        return data;
    }

    public QuestionFlowTree LoadAndAnalyze(int idQuestionnaire)
    {
        return QuestionFlowAnalyzer.Analyze(LoadQuestionnaireFlow(idQuestionnaire));
    }
}

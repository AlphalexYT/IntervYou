using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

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
    private readonly string connectionString = "Data Source=" +
        Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    public List<S_Glossaire> GetGlossaires()
    {
        List<S_Glossaire> glossaries = new List<S_Glossaire>();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return glossaries;

        const string sql = @"
            SELECT idGlossaire, nom, description
            FROM Glossaire
            WHERE idEnseignant = @teacher
            ORDER BY idGlossaire;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        glossaries.Add(new S_Glossaire
                        {
                            idGlossaire = reader.GetInt32(0),
                            nom = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2)
                        });
                    }
                }
            }
        }

        return glossaries;
    }

    public List<S_MotGlossaire> GetMotsDuGlossaire(int glossaryId)
    {
        List<S_MotGlossaire> terms = new List<S_MotGlossaire>();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || glossaryId <= 0)
            return terms;

        const string sql = @"
            SELECT m.idMotGlossaire, m.mot, m.definition, m.idGlossaire
            FROM MotGlossaire m
            JOIN Glossaire g ON g.idGlossaire = m.idGlossaire
            WHERE m.idGlossaire = @glossary AND g.idEnseignant = @teacher
            ORDER BY m.mot COLLATE NOCASE;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            ReplaceLegacyGlossaryDemoTerm(connection, glossaryId, teacherId);
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@glossary", glossaryId);
                command.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        terms.Add(new S_MotGlossaire
                        {
                            idMotGlossaire = reader.GetInt32(0),
                            mot = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            definition = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                            idGlossaire = reader.GetInt32(3)
                        });
                    }
                }
            }
        }

        return terms;
    }

    private static void ReplaceLegacyGlossaryDemoTerm(SqliteConnection connection, int glossaryId, int teacherId)
    {
        using (SqliteTransaction transaction = connection.BeginTransaction())
        {
            using (SqliteCommand update = connection.CreateCommand())
            {
                update.Transaction = transaction;
                update.CommandText = @"
                    UPDATE MotGlossaire
                    SET mot = @word, definition = @definition
                    WHERE idGlossaire = @glossary
                      AND lower(mot) IN ('fxbnkgvfx', 'fxcbnkgvfx')
                      AND lower(definition) = 'kjdfxv'
                      AND EXISTS (
                          SELECT 1 FROM Glossaire g
                          WHERE g.idGlossaire = MotGlossaire.idGlossaire
                            AND g.idEnseignant = @teacher)
                      AND NOT EXISTS (
                          SELECT 1 FROM MotGlossaire existing
                          WHERE existing.idGlossaire = MotGlossaire.idGlossaire
                            AND lower(existing.mot) = lower(@word));";
                update.Parameters.AddWithValue("@word", "Idiom");
                update.Parameters.AddWithValue("@definition", "An expression whose meaning is not predictable from the usual meanings of its constituent words.");
                update.Parameters.AddWithValue("@glossary", glossaryId);
                update.Parameters.AddWithValue("@teacher", teacherId);
                update.ExecuteNonQuery();
            }

            using (SqliteCommand removeDuplicateDemo = connection.CreateCommand())
            {
                removeDuplicateDemo.Transaction = transaction;
                removeDuplicateDemo.CommandText = @"
                    DELETE FROM MotGlossaire
                    WHERE idGlossaire = @glossary
                      AND lower(mot) IN ('fxbnkgvfx', 'fxcbnkgvfx')
                      AND lower(definition) = 'kjdfxv'
                      AND EXISTS (
                          SELECT 1 FROM Glossaire g
                          WHERE g.idGlossaire = MotGlossaire.idGlossaire
                            AND g.idEnseignant = @teacher)
                      AND EXISTS (
                          SELECT 1 FROM MotGlossaire existing
                          WHERE existing.idGlossaire = MotGlossaire.idGlossaire
                            AND lower(existing.mot) = 'idiom');";
                removeDuplicateDemo.Parameters.AddWithValue("@glossary", glossaryId);
                removeDuplicateDemo.Parameters.AddWithValue("@teacher", teacherId);
                removeDuplicateDemo.ExecuteNonQuery();
            }

            transaction.Commit();
        }
    }
    public bool AddMotGlossaireForCurrentTeacher(string word, string definition)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || string.IsNullOrWhiteSpace(word) || string.IsNullOrWhiteSpace(definition))
            return false;

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteTransaction transaction = connection.BeginTransaction())
            {
                int glossaryId;
                using (SqliteCommand findGlossary = connection.CreateCommand())
                {
                    findGlossary.Transaction = transaction;
                    findGlossary.CommandText = @"
                        SELECT idGlossaire
                        FROM Glossaire
                        WHERE idEnseignant = @teacher
                        ORDER BY idGlossaire
                        LIMIT 1;";
                    findGlossary.Parameters.AddWithValue("@teacher", teacherId);
                    object value = findGlossary.ExecuteScalar();
                    glossaryId = value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value);
                }

                if (glossaryId == 0)
                {
                    using (SqliteCommand createGlossary = connection.CreateCommand())
                    {
                        createGlossary.Transaction = transaction;
                        createGlossary.CommandText = @"
                            INSERT INTO Glossaire(nom, description, idEnseignant)
                            VALUES('My glossary', 'Teacher vocabulary', @teacher);
                            SELECT last_insert_rowid();";
                        createGlossary.Parameters.AddWithValue("@teacher", teacherId);
                        glossaryId = Convert.ToInt32(createGlossary.ExecuteScalar());
                    }
                }

                using (SqliteCommand insertTerm = connection.CreateCommand())
                {
                    insertTerm.Transaction = transaction;
                    insertTerm.CommandText = @"
                        INSERT INTO MotGlossaire(mot, definition, idGlossaire)
                        SELECT @word, @definition, idGlossaire
                        FROM Glossaire
                        WHERE idGlossaire = @glossary AND idEnseignant = @teacher;";
                    insertTerm.Parameters.AddWithValue("@word", word.Trim());
                    insertTerm.Parameters.AddWithValue("@definition", definition.Trim());
                    insertTerm.Parameters.AddWithValue("@glossary", glossaryId);
                    insertTerm.Parameters.AddWithValue("@teacher", teacherId);

                    if (insertTerm.ExecuteNonQuery() != 1)
                        return false;
                }

                transaction.Commit();
                return true;
            }
        }
    }

    public bool AddMotGlossaire(string word, string definition, int glossaryId)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || glossaryId <= 0 ||
            string.IsNullOrWhiteSpace(word) || string.IsNullOrWhiteSpace(definition))
            return false;

        const string sql = @"
            INSERT INTO MotGlossaire(mot, definition, idGlossaire)
            SELECT @word, @definition, idGlossaire
            FROM Glossaire
            WHERE idGlossaire = @glossary AND idEnseignant = @teacher;";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@word", word.Trim());
                command.Parameters.AddWithValue("@definition", definition.Trim());
                command.Parameters.AddWithValue("@glossary", glossaryId);
                command.Parameters.AddWithValue("@teacher", teacherId);
                return command.ExecuteNonQuery() == 1;
            }
        }
    }

    public bool DeleteMotGlossaire(int termId)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || termId <= 0)
            return false;

        const string sql = @"
            DELETE FROM MotGlossaire
            WHERE idMotGlossaire = @term
              AND EXISTS (
                  SELECT 1
                  FROM Glossaire g
                  WHERE g.idGlossaire = MotGlossaire.idGlossaire
                    AND g.idEnseignant = @teacher);";

        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@term", termId);
                command.Parameters.AddWithValue("@teacher", teacherId);
                return command.ExecuteNonQuery() == 1;
            }
        }
    }
}
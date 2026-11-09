using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;

public sealed class StudentGroup
{
    public int Id;
    public string Name;
    public int LevelId;
    public int MemberCount;
}

public sealed class GroupEditResult
{
    public bool Success;
    public string Error;
    public int GroupId;
    public static GroupEditResult Fail(string error) => new GroupEditResult { Success = false, Error = error };
    public static GroupEditResult Ok(int groupId = 0) => new GroupEditResult { Success = true, GroupId = groupId };
}

/// <summary>
/// Teacher-defined student groups inside a level (for example one group per class schedule).
/// Interviews stay shared by the whole level; groups only organize students for grading.
/// Stored in two dedicated tables (Groupe, MembreGroupe) created on demand; no existing table is modified.
/// A student belongs to at most one group per level of a teacher. Deleting a group never deletes results:
/// its students simply have no group anymore. Every operation checks that the level belongs to the signed-in teacher.
/// </summary>
public class StudentGroupService
{
    public const int MaxNameLength = 60;

    private readonly string connectionString;

    public StudentGroupService()
    {
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
    }

    /// <summary>Creates the group tables when missing (idempotent, never touches existing data).</summary>
    public static void EnsureSchema(SqliteConnection connection, SqliteTransaction transaction = null)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = @"
                CREATE TABLE IF NOT EXISTS Groupe(
                    idGroupe INTEGER PRIMARY KEY AUTOINCREMENT,
                    nom TEXT NOT NULL,
                    idNiveau INTEGER NOT NULL REFERENCES Niveau(idNiveau),
                    idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));
                CREATE TABLE IF NOT EXISTS MembreGroupe(
                    idGroupe INTEGER NOT NULL REFERENCES Groupe(idGroupe),
                    idEtudiant INTEGER NOT NULL REFERENCES Etudiant(idEtudiant),
                    PRIMARY KEY(idGroupe, idEtudiant));
                CREATE INDEX IF NOT EXISTS IX_Groupe_Niveau ON Groupe(idEnseignant, idNiveau);
                CREATE INDEX IF NOT EXISTS IX_MembreGroupe_Etudiant ON MembreGroupe(idEtudiant);";
            command.ExecuteNonQuery();
        }
    }

    // ---------------- Reading ----------------

    public List<StudentGroup> GetGroups(int levelId)
    {
        List<StudentGroup> groups = new List<StudentGroup>();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || levelId <= 0)
            return groups;

        using (SqliteConnection connection = Open())
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = @"
                SELECT g.idGroupe, g.nom, g.idNiveau, (SELECT COUNT(*) FROM MembreGroupe m WHERE m.idGroupe = g.idGroupe)
                FROM Groupe g
                WHERE g.idNiveau = @level AND g.idEnseignant = @teacher
                ORDER BY g.nom COLLATE NOCASE, g.idGroupe;";
            command.Parameters.AddWithValue("@level", levelId);
            command.Parameters.AddWithValue("@teacher", teacherId);
            using (SqliteDataReader reader = command.ExecuteReader())
                while (reader.Read())
                    groups.Add(new StudentGroup
                    {
                        Id = reader.GetInt32(0),
                        Name = reader.GetString(1),
                        LevelId = reader.GetInt32(2),
                        MemberCount = reader.GetInt32(3)
                    });
        }
        return groups;
    }

    /// <summary>Group of each student (student id -> group id) in this teacher's level.</summary>
    public Dictionary<int, int> GetMemberships(int levelId)
    {
        Dictionary<int, int> memberships = new Dictionary<int, int>();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || levelId <= 0)
            return memberships;

        using (SqliteConnection connection = Open())
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = @"
                SELECT m.idEtudiant, m.idGroupe
                FROM MembreGroupe m JOIN Groupe g ON g.idGroupe = m.idGroupe
                WHERE g.idNiveau = @level AND g.idEnseignant = @teacher;";
            command.Parameters.AddWithValue("@level", levelId);
            command.Parameters.AddWithValue("@teacher", teacherId);
            using (SqliteDataReader reader = command.ExecuteReader())
                while (reader.Read())
                    memberships[reader.GetInt32(0)] = reader.GetInt32(1);
        }
        return memberships;
    }

    /// <summary>Name of the group of the student who made this submission, or an empty string.</summary>
    public string GetGroupNameForSubmission(int evaluationId)
    {
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0 || evaluationId <= 0)
            return string.Empty;

        using (SqliteConnection connection = Open())
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = @"
                SELECT g.nom
                FROM EvaluationEtudiant e
                JOIN Etudiant s ON s.idEtudiant = COALESCE(e.idEtudiant,
                     (SELECT x.idEtudiant FROM Etudiant x WHERE lower(x.courriel) = lower(e.courrielEtudiant)))
                JOIN MembreGroupe m ON m.idEtudiant = s.idEtudiant
                JOIN Groupe g ON g.idGroupe = m.idGroupe AND g.idNiveau = e.idNiveau AND g.idEnseignant = e.idEnseignant
                WHERE e.idEvaluation = @id AND e.idEnseignant = @teacher
                LIMIT 1;";
            command.Parameters.AddWithValue("@id", evaluationId);
            command.Parameters.AddWithValue("@teacher", teacherId);
            object value = command.ExecuteScalar();
            return value == null || value is DBNull ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
    }

    // ---------------- Writing ----------------

    public GroupEditResult CreateGroup(int levelId, string name)
    {
        string clean = (name ?? string.Empty).Trim();
        string error = ValidateName(clean);
        if (error != null)
            return GroupEditResult.Fail(error);

        return Run(tx =>
        {
            if (!LevelBelongsToTeacher(tx, levelId))
                return GroupEditResult.Fail("This level is not available.");
            if (NameExists(tx, levelId, clean, 0))
                return GroupEditResult.Fail("A group named “" + clean + "” already exists in this level.");
            using (SqliteCommand command = Command(tx, "INSERT INTO Groupe(nom, idNiveau, idEnseignant) VALUES(@name, @level, @teacher); SELECT last_insert_rowid();"))
            {
                command.Parameters.AddWithValue("@name", clean);
                command.Parameters.AddWithValue("@level", levelId);
                return GroupEditResult.Ok(Convert.ToInt32(command.ExecuteScalar()));
            }
        });
    }

    public GroupEditResult RenameGroup(int groupId, string name)
    {
        string clean = (name ?? string.Empty).Trim();
        string error = ValidateName(clean);
        if (error != null)
            return GroupEditResult.Fail(error);

        return Run(tx =>
        {
            int levelId = GroupLevel(tx, groupId);
            if (levelId <= 0)
                return GroupEditResult.Fail("This group is no longer available.");
            if (NameExists(tx, levelId, clean, groupId))
                return GroupEditResult.Fail("A group named “" + clean + "” already exists in this level.");
            using (SqliteCommand command = Command(tx, "UPDATE Groupe SET nom = @name WHERE idGroupe = @id AND idEnseignant = @teacher;"))
            {
                command.Parameters.AddWithValue("@name", clean);
                command.Parameters.AddWithValue("@id", groupId);
                command.ExecuteNonQuery();
            }
            return GroupEditResult.Ok(groupId);
        });
    }

    /// <summary>Deletes the group only; its students simply have no group anymore. No result is touched.</summary>
    public GroupEditResult DeleteGroup(int groupId)
    {
        return Run(tx =>
        {
            if (GroupLevel(tx, groupId) <= 0)
                return GroupEditResult.Fail("This group is no longer available.");
            using (SqliteCommand command = Command(tx, "DELETE FROM MembreGroupe WHERE idGroupe = @id;"))
            {
                command.Parameters.AddWithValue("@id", groupId);
                command.ExecuteNonQuery();
            }
            using (SqliteCommand command = Command(tx, "DELETE FROM Groupe WHERE idGroupe = @id AND idEnseignant = @teacher;"))
            {
                command.Parameters.AddWithValue("@id", groupId);
                command.ExecuteNonQuery();
            }
            return GroupEditResult.Ok(groupId);
        });
    }

    /// <summary>
    /// Puts the students in the group (groupId 0 = no group). A student leaves any other group of the same level.
    /// Only students known in this teacher's level (registered there or with a submission there) can be assigned.
    /// </summary>
    public GroupEditResult AssignStudents(int levelId, ICollection<int> studentIds, int groupId)
    {
        if (studentIds == null || studentIds.Count == 0)
            return GroupEditResult.Fail("Select at least one student.");

        return Run(tx =>
        {
            if (!LevelBelongsToTeacher(tx, levelId))
                return GroupEditResult.Fail("This level is not available.");
            if (groupId > 0 && GroupLevel(tx, groupId) != levelId)
                return GroupEditResult.Fail("This group is no longer available.");

            foreach (int studentId in studentIds)
            {
                using (SqliteCommand known = Command(tx, @"
                    SELECT 1 FROM Etudiant s
                    WHERE s.idEtudiant = @student
                      AND ((s.idEnseignant = @teacher AND s.idNiveau_Actuel = @level)
                        OR EXISTS (SELECT 1 FROM EvaluationEtudiant e
                                   WHERE e.idEnseignant = @teacher AND e.idNiveau = @level
                                     AND (e.idEtudiant = s.idEtudiant OR lower(e.courrielEtudiant) = lower(s.courriel))))
                    LIMIT 1;"))
                {
                    known.Parameters.AddWithValue("@student", studentId);
                    known.Parameters.AddWithValue("@level", levelId);
                    if (known.ExecuteScalar() == null)
                        return GroupEditResult.Fail("A selected student is not part of this level.");
                }

                using (SqliteCommand leave = Command(tx, @"
                    DELETE FROM MembreGroupe
                    WHERE idEtudiant = @student
                      AND idGroupe IN (SELECT idGroupe FROM Groupe WHERE idNiveau = @level AND idEnseignant = @teacher);"))
                {
                    leave.Parameters.AddWithValue("@student", studentId);
                    leave.Parameters.AddWithValue("@level", levelId);
                    leave.ExecuteNonQuery();
                }

                if (groupId > 0)
                {
                    using (SqliteCommand join = Command(tx, "INSERT INTO MembreGroupe(idGroupe, idEtudiant) VALUES(@group, @student);"))
                    {
                        join.Parameters.AddWithValue("@group", groupId);
                        join.Parameters.AddWithValue("@student", studentId);
                        join.ExecuteNonQuery();
                    }
                }
            }
            return GroupEditResult.Ok(groupId);
        });
    }

    // ---------------- Helpers ----------------

    private static string ValidateName(string name)
    {
        if (name.Length == 0)
            return "Enter a group name.";
        if (name.Length > MaxNameLength)
            return "The group name is too long (" + MaxNameLength + " characters maximum).";
        return null;
    }

    private SqliteConnection Open()
    {
        SqliteConnection connection = new SqliteConnection(connectionString);
        connection.OpenWithForeignKeys();
        EnsureSchema(connection);
        return connection;
    }

    private GroupEditResult Run(Func<SqliteTransaction, GroupEditResult> work)
    {
        if (TeacherSession.CurrentTeacherId <= 0)
            return GroupEditResult.Fail("Sign in again to manage groups.");
        try
        {
            using (SqliteConnection connection = Open())
            using (SqliteTransaction transaction = connection.BeginTransaction())
            {
                GroupEditResult result = work(transaction);
                if (result.Success)
                    transaction.Commit();
                else
                    transaction.Rollback();
                return result;
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[GROUPS] " + exception.Message);
            return GroupEditResult.Fail("The change could not be saved. Your data was not modified.");
        }
    }

    private static SqliteCommand Command(SqliteTransaction tx, string sql)
    {
        SqliteCommand command = tx.Connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        if (sql.IndexOf("@teacher", StringComparison.Ordinal) >= 0)
            command.Parameters.AddWithValue("@teacher", TeacherSession.CurrentTeacherId);
        return command;
    }

    private static bool LevelBelongsToTeacher(SqliteTransaction tx, int levelId)
    {
        using (SqliteCommand command = Command(tx, "SELECT 1 FROM Niveau WHERE idNiveau = @level AND idEnseignant = @teacher;"))
        {
            command.Parameters.AddWithValue("@level", levelId);
            return command.ExecuteScalar() != null;
        }
    }

    private static int GroupLevel(SqliteTransaction tx, int groupId)
    {
        using (SqliteCommand command = Command(tx, "SELECT idNiveau FROM Groupe WHERE idGroupe = @id AND idEnseignant = @teacher;"))
        {
            command.Parameters.AddWithValue("@id", groupId);
            object value = command.ExecuteScalar();
            return value == null ? 0 : Convert.ToInt32(value);
        }
    }

    private static bool NameExists(SqliteTransaction tx, int levelId, string name, int exceptGroupId)
    {
        using (SqliteCommand command = Command(tx, @"SELECT 1 FROM Groupe
            WHERE idNiveau = @level AND idEnseignant = @teacher AND lower(nom) = lower(@name) AND idGroupe <> @except;"))
        {
            command.Parameters.AddWithValue("@level", levelId);
            command.Parameters.AddWithValue("@name", name);
            command.Parameters.AddWithValue("@except", exceptGroupId);
            return command.ExecuteScalar() != null;
        }
    }
}

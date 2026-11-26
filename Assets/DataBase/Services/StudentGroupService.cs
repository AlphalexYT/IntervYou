using System.Collections.Generic;
using Microsoft.Data.Sqlite;

public class StudentGroup
{
    public int Id;
    public string Name;
    public int LevelId;
    public int MemberCount;
}

// Groups of students inside a level (for example one group per class schedule), tables Groupe and MembreGroupe.
// A student is in at most one group per level. Deleting a group never deletes results.
// Methods that change something return null when it worked, otherwise the message to show.
public class StudentGroupService
{
    public const int MaxNameLength = 60;

    public List<StudentGroup> GetGroups(int levelId)
    {
        using (SqliteConnection db = Db.Open())
            return db.Rows(@"SELECT idGroupe, nom, idNiveau, (SELECT COUNT(*) FROM MembreGroupe m WHERE m.idGroupe = g.idGroupe)
                             FROM Groupe g WHERE idNiveau=@level AND idEnseignant=@teacher ORDER BY nom COLLATE NOCASE",
                r => new StudentGroup { Id = r.Int(0), Name = r.Str(1), LevelId = r.Int(2), MemberCount = r.Int(3) },
                "@level", levelId, "@teacher", TeacherSession.CurrentTeacherId);
    }

    // Group of each student of the level: student id -> group id.
    public Dictionary<int, int> GetMemberships(int levelId)
    {
        var memberships = new Dictionary<int, int>();
        using (SqliteConnection db = Db.Open())
            foreach (int[] row in db.Rows(@"SELECT m.idEtudiant, m.idGroupe FROM MembreGroupe m JOIN Groupe g ON g.idGroupe = m.idGroupe
                                           WHERE g.idNiveau=@level AND g.idEnseignant=@teacher",
                         r => new[] { r.Int(0), r.Int(1) }, "@level", levelId, "@teacher", TeacherSession.CurrentTeacherId))
                memberships[row[0]] = row[1];
        return memberships;
    }

    // Name of the group of the student who made this submission ("" when none).
    public string GetGroupNameForSubmission(int evaluationId)
    {
        using (SqliteConnection db = Db.Open())
            return db.Text(@"SELECT g.nom FROM EvaluationEtudiant e
                             JOIN MembreGroupe m ON m.idEtudiant = e.idEtudiant
                             JOIN Groupe g ON g.idGroupe = m.idGroupe AND g.idNiveau = e.idNiveau
                             WHERE e.idEvaluation=@id AND e.idEnseignant=@teacher",
                "@id", evaluationId, "@teacher", TeacherSession.CurrentTeacherId) ?? "";
    }

    public string CreateGroup(int levelId, string name, out int groupId)
    {
        groupId = 0;
        string error = CheckName(levelId, name, 0);
        if (error != null)
            return error;
        using (SqliteConnection db = Db.Open())
        {
            db.Exec("INSERT INTO Groupe(nom, idNiveau, idEnseignant) VALUES(@name, @level, @teacher)",
                "@name", name.Trim(), "@level", levelId, "@teacher", TeacherSession.CurrentTeacherId);
            groupId = db.LastId();
        }
        return null;
    }

    public string RenameGroup(StudentGroup group, string name)
    {
        string error = CheckName(group.LevelId, name, group.Id);
        if (error != null)
            return error;
        using (SqliteConnection db = Db.Open())
            db.Exec("UPDATE Groupe SET nom=@name WHERE idGroupe=@id AND idEnseignant=@teacher",
                "@name", name.Trim(), "@id", group.Id, "@teacher", TeacherSession.CurrentTeacherId);
        return null;
    }

    // The students of the group simply have no group anymore.
    public void DeleteGroup(int groupId)
    {
        using (SqliteConnection db = Db.Open())
            db.Transaction(() =>
            {
                db.Exec("DELETE FROM MembreGroupe WHERE idGroupe=@id", "@id", groupId);
                db.Exec("DELETE FROM Groupe WHERE idGroupe=@id AND idEnseignant=@teacher", "@id", groupId, "@teacher", TeacherSession.CurrentTeacherId);
            });
    }

    // Puts the students in the group (groupId 0 = no group).
    public void AssignStudents(int levelId, ICollection<int> studentIds, int groupId)
    {
        using (SqliteConnection db = Db.Open())
            db.Transaction(() =>
            {
                foreach (int studentId in studentIds)
                    PutInGroup(db, levelId, studentId, groupId);
            });
    }

    // A student leaves their group of this level, then joins groupId (if > 0).
    public static void PutInGroup(SqliteConnection db, int levelId, int studentId, int groupId)
    {
        db.Exec("DELETE FROM MembreGroupe WHERE idEtudiant=@student AND idGroupe IN (SELECT idGroupe FROM Groupe WHERE idNiveau=@level)",
            "@student", studentId, "@level", levelId);
        if (groupId > 0)
            db.Exec("INSERT INTO MembreGroupe(idGroupe, idEtudiant) VALUES(@group, @student)", "@group", groupId, "@student", studentId);
    }

    private static string CheckName(int levelId, string name, int exceptGroupId)
    {
        name = (name ?? "").Trim();
        if (name == "")
            return "Enter a group name.";
        if (name.Length > MaxNameLength)
            return "The group name is too long (" + MaxNameLength + " characters maximum).";
        using (SqliteConnection db = Db.Open())
            if (db.Number("SELECT COUNT(*) FROM Groupe WHERE idNiveau=@level AND lower(nom)=lower(@name) AND idGroupe<>@except",
                    "@level", levelId, "@name", name, "@except", exceptGroupId) > 0)
                return "A group named “" + name + "” already exists in this level.";
        return null;
    }
}

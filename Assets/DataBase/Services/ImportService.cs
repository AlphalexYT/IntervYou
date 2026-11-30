using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using UnityEngine;

// One .zip of the chosen folder, read without importing anything (review step).
public class ImportCandidate
{
    public string ZipPath;
    public string FileName;
    public S_StudentMetadata Student;
    public string Email => Student != null ? Student.Courriel.Trim() : "";
    public string FullName => Student != null ? (Student.Prenom + " " + Student.Nom).Trim() : FileName;
    public int LevelId;
    public string LevelName;
    public int QuestionnaireId;
    public string QuestionnaireTitle;
    public bool IsNewStudent;
    public bool HasGraded;            // a graded submission exists (it is kept, the new one is added)
    public bool HasUngraded;          // an ungraded submission exists (imported again only if Replace is ticked)
    public string CurrentGroupName;   // group of the student in this level (null = none)
    public bool HasGroup => CurrentGroupName != null;
    public int ChosenGroupId;         // group chosen by the student, if it still exists in the level
    public string ChosenGroupName;
    public bool GroupConflict => ChosenGroupId > 0 && HasGroup && CurrentGroupName != ChosenGroupName;
    public string Error;              // null when the file can be imported

    // Teacher's choices in the review table
    public bool Include = true;
    public bool Replace;
    public bool MoveToChosenGroup;    // only when the student chose another group than the one they are in

    public bool WillBeImported => Error == null && Include && (!HasUngraded || Replace);
}

public class ImportResult
{
    public int Imported, NewStudents, Replaced, PlacedInGroup, Skipped;
    public List<string> Problems = new List<string>();   // "file — reason"
}

// Import of the students' .zip files (Teams assignment folder). Rules:
//  - the level and the questionnaire must exist in the teacher's workspace (nothing is created automatically);
//  - a graded submission is never replaced; an ungraded one is replaced only when the teacher ticks it;
//  - the student goes into the group they chose (or the one the teacher picks) only if they have no group yet.
public class ImportService
{
    private static string VideoFolder => Path.Combine(Application.persistentDataPath, "ImportedStudentVideos");

    public List<ImportCandidate> Scan(string folder)
    {
        var candidates = new List<ImportCandidate>();
        var seen = new HashSet<string>();
        string[] zips = Directory.GetFiles(folder, "*.zip", SearchOption.AllDirectories);
        Array.Sort(zips);
        foreach (string zip in zips)
        {
            ImportCandidate c = Check(zip);
            if (c.Error == null && !seen.Add(c.Email.ToLowerInvariant() + "|" + c.LevelId))
                c.Error = "Another file of this student is already in the folder. Only one is imported.";
            candidates.Add(c);
        }
        return candidates;
    }

    private ImportCandidate Check(string zipPath)
    {
        ImportCandidate c = new ImportCandidate { ZipPath = zipPath, FileName = Path.GetFileName(zipPath) };
        try
        {
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                c.Student = ReadStudentInfo(zip);
                if (FindVideo(zip) == null)
                    throw new InvalidDataException("The ZIP has no interview video (student_recording.mp4).");
            }

            int teacher = TeacherSession.CurrentTeacherId;
            using (SqliteConnection db = Db.Open())
            {
                c.LevelName = db.Text("SELECT nom FROM Niveau WHERE idNiveau=@id AND idEnseignant=@teacher", "@id", c.Student.IdNiveau, "@teacher", teacher);
                if (c.LevelName == null)
                    throw new InvalidDataException("This exam was not exported from your workspace (unknown level).");
                c.LevelId = c.Student.IdNiveau;

                c.QuestionnaireId = (int)db.Number(@"SELECT idQuestionnaire FROM Questionnaire WHERE idNiveau=@level
                        AND (idQuestionnaire=@id OR lower(titre)=lower(@title)) ORDER BY idQuestionnaire=@id DESC LIMIT 1",
                    "@level", c.LevelId, "@id", c.Student.IdQuestionnaire, "@title", c.Student.NameQuestionnaire ?? "");
                if (c.QuestionnaireId == 0)
                    throw new InvalidDataException("The questionnaire of this submission no longer exists in " + c.LevelName + ".");
                c.QuestionnaireTitle = db.Text("SELECT titre FROM Questionnaire WHERE idQuestionnaire=@id", "@id", c.QuestionnaireId);

                int studentId = (int)db.Number("SELECT idEtudiant FROM Etudiant WHERE lower(courriel)=lower(@email)", "@email", c.Email);
                int owner = (int)db.Number("SELECT COALESCE(idEnseignant,0) FROM Etudiant WHERE idEtudiant=@id", "@id", studentId);
                if (owner != 0 && owner != teacher)
                    throw new InvalidDataException("This student belongs to another teacher's workspace.");
                c.IsNewStudent = studentId == 0;
                c.CurrentGroupName = db.Text(@"SELECT g.nom FROM MembreGroupe m JOIN Groupe g ON g.idGroupe=m.idGroupe
                                               WHERE m.idEtudiant=@s AND g.idNiveau=@level", "@s", studentId, "@level", c.LevelId);
                c.ChosenGroupId = (int)db.Number("SELECT idGroupe FROM Groupe WHERE idGroupe=@g AND idNiveau=@level",
                    "@g", c.Student.IdGroupe, "@level", c.LevelId);
                c.ChosenGroupName = db.Text("SELECT nom FROM Groupe WHERE idGroupe=@g", "@g", c.ChosenGroupId);

                string submissions = "SELECT COUNT(*) FROM EvaluationEtudiant WHERE lower(courrielEtudiant)=lower(@email) AND idNiveau=@level AND estCorrige=@graded";
                c.HasGraded = db.Number(submissions, "@email", c.Email, "@level", c.LevelId, "@graded", 1) > 0;
                c.HasUngraded = db.Number(submissions, "@email", c.Email, "@level", c.LevelId, "@graded", 0) > 0;
            }
        }
        catch (Exception exception)
        {
            c.Error = exception is InvalidDataException ? exception.Message : "This file is not a valid Interv_You submission.";
        }
        return c;
    }

    // groupByLevel: group given by the teacher to students who chose none (level id -> group id).
    public ImportResult Import(List<ImportCandidate> candidates, Dictionary<int, int> groupByLevel)
    {
        ImportResult result = new ImportResult();
        Directory.CreateDirectory(VideoFolder);
        foreach (ImportCandidate c in candidates)
        {
            if (!c.WillBeImported)
            {
                if (c.Error == null)
                    result.Skipped++;
                continue;
            }
            string video = Path.Combine(VideoFolder, Guid.NewGuid().ToString("N") + ".mp4");
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(c.ZipPath))
                    FindVideo(zip).ExtractToFile(video);
                using (SqliteConnection db = Db.Open())
                    db.Transaction(() => Save(db, c, video, groupByLevel, result));
                result.Imported++;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (File.Exists(video))
                    File.Delete(video);
                result.Problems.Add(c.FileName + " — " + exception.Message);
            }
        }
        return result;
    }

    private static void Save(SqliteConnection db, ImportCandidate c, string video, Dictionary<int, int> groupByLevel, ImportResult result)
    {
        int teacher = TeacherSession.CurrentTeacherId;
        S_StudentMetadata s = c.Student;

        if (c.HasUngraded && c.Replace)
            result.Replaced += ReplaceUngraded(db, c.Email, c.LevelId);

        int studentId = (int)db.Number("SELECT idEtudiant FROM Etudiant WHERE lower(courriel)=lower(@email)", "@email", c.Email);
        if (studentId == 0)
        {
            db.Exec("INSERT INTO Etudiant(prenom, nom, courriel, idEnseignant, idNiveau_Actuel) VALUES(@first, @last, @email, @teacher, @level)",
                "@first", s.Prenom ?? "", "@last", s.Nom ?? "", "@email", c.Email, "@teacher", teacher, "@level", c.LevelId);
            studentId = db.LastId();
            result.NewStudents++;
        }
        else
            db.Exec("UPDATE Etudiant SET idEnseignant=@teacher, idNiveau_Actuel=COALESCE(idNiveau_Actuel, @level) WHERE idEtudiant=@id",
                "@teacher", teacher, "@level", c.LevelId, "@id", studentId);

        // Group: the one the student chose, otherwise the one the teacher picked, only if the student has none
        // (or if the teacher ticked "Move to" for a student who chose another group).
        int group = c.ChosenGroupId > 0 ? c.ChosenGroupId : groupByLevel.TryGetValue(c.LevelId, out int picked) ? picked : 0;
        if (group > 0 && (!c.HasGroup || (c.GroupConflict && c.MoveToChosenGroup)))
        {
            StudentGroupService.PutInGroup(db, c.LevelId, studentId, group);
            result.PlacedInGroup++;
        }

        db.Exec(@"INSERT INTO EvaluationEtudiant(nomEtudiant, prenomEtudiant, courrielEtudiant, idNiveau, idQuestionnaire,
                      cheminVideo, dateSoumission, idEnseignant, idEtudiant, detailsEntrevue)
                  VALUES(@last, @first, @email, @level, @quiz, @video, @date, @teacher, @student, @details)",
            "@last", s.Nom ?? "", "@first", s.Prenom ?? "", "@email", c.Email, "@level", c.LevelId, "@quiz", c.QuestionnaireId,
            "@video", video, "@date", s.DateSession, "@teacher", teacher, "@student", studentId, "@details", S_DetailsEntrevue.VersJson(s));
        int evaluationId = db.LastId();

        // Keywords detected during the interview (only for questions of this questionnaire)
        foreach (S_TriggerLog trigger in s.TriggersDetectes ?? new List<S_TriggerLog>())
            db.Exec(@"INSERT INTO TriggersDeclenchesEtudiant(idEvaluation, idQuestion, motCleDetecte, pointsGagnes)
                      SELECT @eval, idQuestion, @keyword, @points FROM Question WHERE idQuestion=@question AND idQuestionnaire=@quiz",
                "@eval", evaluationId, "@keyword", trigger.MotCle ?? "", "@points", trigger.Points,
                "@question", trigger.IdQuestion, "@quiz", c.QuestionnaireId);
    }

    // Deletes the ungraded submissions of the student in the level (and their video files). Returns how many.
    private static int ReplaceUngraded(SqliteConnection db, string email, int levelId)
    {
        var old = db.Rows("SELECT idEvaluation, cheminVideo FROM EvaluationEtudiant WHERE lower(courrielEtudiant)=lower(@email) AND idNiveau=@level AND estCorrige=0",
            r => new { Id = r.Int(0), Video = r.Str(1) }, "@email", email, "@level", levelId);
        foreach (var submission in old)
        {
            db.Exec("DELETE FROM TriggersDeclenchesEtudiant WHERE idEvaluation=@id", "@id", submission.Id);
            db.Exec("DELETE FROM EvaluationEtudiant WHERE idEvaluation=@id", "@id", submission.Id);
            if (submission.Video.StartsWith(VideoFolder) && File.Exists(submission.Video))
                File.Delete(submission.Video);
        }
        return old.Count;
    }

    private static S_StudentMetadata ReadStudentInfo(ZipArchive zip)
    {
        foreach (ZipArchiveEntry entry in zip.Entries)
            if (entry.Name.Equals("student_info.json", StringComparison.OrdinalIgnoreCase))
                using (StreamReader reader = new StreamReader(entry.Open()))
                {
                    S_StudentMetadata info = JsonUtility.FromJson<S_StudentMetadata>(reader.ReadToEnd());
                    if (string.IsNullOrWhiteSpace(info.Courriel) || info.IdNiveau <= 0 || info.IdQuestionnaire <= 0)
                        throw new InvalidDataException("student_info.json is incomplete (e-mail, level or questionnaire missing).");
                    return info;
                }
        throw new InvalidDataException("Not an Interv_You submission: student_info.json is missing.");
    }

    private static ZipArchiveEntry FindVideo(ZipArchive zip)
    {
        foreach (ZipArchiveEntry entry in zip.Entries)
            if (entry.Name.Equals("student_recording.mp4", StringComparison.OrdinalIgnoreCase))
                return entry;
        return null;
    }
}

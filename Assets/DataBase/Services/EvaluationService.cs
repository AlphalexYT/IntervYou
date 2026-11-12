using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

public class EvaluationRecord { public int IdEvaluation; public string NomComplet; public bool EstCorrige; }
public sealed class EvaluationSubmissionCounts
{
    public static readonly EvaluationSubmissionCounts Empty = new EvaluationSubmissionCounts();
    public int TotalCount;
    public int PendingCount;
}
public sealed class ImportFileIssue { public string FilePath; public Exception Exception; }
public sealed class DuplicateSubmissionInfo
{
    public int EvaluationId;
    public int LevelId;
    public string StudentName;
    public string LevelName;
}
public sealed class ImportBatchResult
{
    public int AttemptedCount;
    public int ImportedCount;
    public int CreatedStudentsCount;
    public int ReplacedSubmissionCount;
    public int SkippedDuplicateCount;
    public int GroupAssignedCount;
    public int ChosenGroupCount;             // placed in the group the student chose
    public int GroupMovedCount;              // moved to the student's group because the teacher ticked it
    public readonly List<ImportFileIssue> Failures = new List<ImportFileIssue>();
    public readonly List<ImportFileIssue> Warnings = new List<ImportFileIssue>();
}
[Serializable]
public class S_StudentMetadata
{
    public string Nom;
    public string Prenom;
    public string Courriel;
    public int IdNiveau;
    public string NomNiveau;
    public string NameNiveau;
    public string LevelName;
    public int IdQuestionnaire;
    public string NameQuestionnaire;
    public string DateSession;
    public List<S_TriggerLog> TriggersDetectes;

    // Groupe choisi par l'étudiant parmi ceux exportés avec le devoir (0 / vide : aucun choix)
    public int IdGroupe;
    public string NomGroupe;

    // Format 2 de l'export étudiant (absent des anciens fichiers : listes vides, durée 0)
    public int DureeSecondes;
    public List<S_QuestionPosee> QuestionsPosees;
    public List<S_TentativeEtudiant> Tentatives;
}

[Serializable] public class S_QuestionPosee { public int IdQuestion; public string Texte; public bool EstSuivi; public string Reponse; public int NbRepetitions; public float SecondeDebut; }
[Serializable] public class S_TentativeEtudiant { public string DateTentative; public int DureeSecondes; public int NbMotsCles; public int PointsMotsCles; public bool EstRemise; }

/// <summary>Interview details kept with a submission and shown on the grading page (questions panel).</summary>
[Serializable]
public class S_DetailsEntrevue
{
    public int DureeSecondes;
    public int NbTentatives;          // attempts at this assignment, the submitted one included
    public List<S_QuestionPosee> Questions = new List<S_QuestionPosee>();

    public static string VersJson(S_StudentMetadata m)
    {
        if (m == null || ((m.QuestionsPosees == null || m.QuestionsPosees.Count == 0) && m.DureeSecondes <= 0))
            return null;   // ancien format : rien à garder
        var d = new S_DetailsEntrevue
        {
            DureeSecondes = m.DureeSecondes,
            NbTentatives = m.Tentatives != null ? m.Tentatives.Count : 0
        };
        if (m.QuestionsPosees != null)
            foreach (S_QuestionPosee q in m.QuestionsPosees)
                if (q != null && !string.IsNullOrWhiteSpace(q.Texte)) d.Questions.Add(q);
        return UnityEngine.JsonUtility.ToJson(d);
    }

    public static S_DetailsEntrevue DepuisJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return UnityEngine.JsonUtility.FromJson<S_DetailsEntrevue>(json); }
        catch { return null; }
    }
}
[Serializable] public class S_TriggerLog { public int IdQuestion; public string MotCle; public int Points; }

public enum ImportCandidateStatus { Ready, PendingDuplicate, Error }

/// <summary>One ZIP found in the chosen folder, analysed without writing anything (import review step).</summary>
public sealed class ImportCandidate
{
    public string ZipPath;
    public string DisplayName;              // path relative to the chosen folder
    public string FirstName;
    public string LastName;
    public string Email;
    public int LevelId;
    public string LevelName;
    public string QuestionnaireTitle;
    public string SubmittedAt;
    public bool IsNewStudent;
    public string CurrentGroupName;          // group of the student in this level, if any
    public int ChosenGroupId;                // teacher group matching the student's choice (0 = none / not found)
    public string ChosenGroupName;           // name of the group the student chose
    public bool ChosenGroupMissing;          // the student chose a group that no longer exists in this level
    public bool ChosenGroupConflict => ChosenGroupId > 0 && !string.IsNullOrEmpty(CurrentGroupName)
                                       && !string.Equals(CurrentGroupName, ChosenGroupName, StringComparison.OrdinalIgnoreCase);
    public bool HasGradedSubmission;         // a graded submission exists: it is kept, the new one is added
    public ImportCandidateStatus Status;
    public string Error;

    // Teacher decisions (review step).
    public bool Include = true;
    public bool ReplacePending;              // only for PendingDuplicate: replace the ungraded submission
    public bool MoveToChosenGroup;           // only for ChosenGroupConflict: move the student to the group they chose

    public string FullName => ((FirstName ?? string.Empty) + " " + (LastName ?? string.Empty)).Trim();
    public bool WillBeImported => Include && Status != ImportCandidateStatus.Error &&
                                  (Status != ImportCandidateStatus.PendingDuplicate || ReplacePending);
}

public class EvaluationService
{
    private readonly string connectionString;
    private readonly string videoStorageDir;
    private readonly string temporaryCacheDir;

    private sealed class PendingEvaluationRecord
    {
        public int Id;
        public string VideoPath;
    }

    public EvaluationService()
    {
        connectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        videoStorageDir = Path.Combine(Application.persistentDataPath, "ImportedStudentVideos");
        temporaryCacheDir = Application.temporaryCachePath;
        if (!Directory.Exists(videoStorageDir)) Directory.CreateDirectory(videoStorageDir);
    }

    public ImportBatchResult ImportStudentZips(string[] zipPaths, int teacherId,
        Func<DuplicateSubmissionInfo, bool> confirmDuplicate)
    {
        ImportBatchResult result = new ImportBatchResult();
        if (zipPaths == null) return result;
        result.AttemptedCount = zipPaths.Length;
        if (teacherId <= 0)
        {
            result.Failures.Add(new ImportFileIssue { Exception = new InvalidOperationException("The active teacher session is invalid.") });
            return result;
        }

        foreach (string zipPath in zipPaths)
            ImportOne(zipPath, teacherId, confirmDuplicate, 0, false, result);
        return result;
    }

    // Imports one ZIP (same rules as before). confirmDuplicate decides whether a pending (ungraded)
    // submission of the same student in the same level is replaced; graded submissions are never replaced.
    // groupIdForUngrouped > 0 puts the student in that group when they have no group in the level yet.
    private void ImportOne(string zipPath, int teacherId, Func<DuplicateSubmissionInfo, bool> confirmDuplicate,
        int groupIdForUngrouped, bool moveToChosenGroup, ImportBatchResult result)
    {
        string temp = null;
        string savedVideo = null;
        bool studentCreated = false;
        int replacedCount = 0;
        List<string> legacyVideosToDelete = new List<string>();
        string displayPath = GetDisplayPath(zipPath);
        try
        {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
                throw new FileNotFoundException("The ZIP file could not be found.", zipPath);
            temp = Path.Combine(temporaryCacheDir, "Submission_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            ZipFile.ExtractToDirectory(zipPath, temp);
            S_StudentMetadata metadata = ReadStudentMetadata(temp);
            string sourceVideo = FindRecordingFile(temp);
            if (metadata == null || string.IsNullOrWhiteSpace(metadata.Courriel) || metadata.IdNiveau <= 0 || metadata.IdQuestionnaire <= 0)
                throw new InvalidDataException("Submission metadata must include a student email and positive level and questionnaire IDs.");

            DuplicateSubmissionInfo duplicate = FindPendingDuplicate(teacherId, metadata);
            if (duplicate != null)
            {
                if (confirmDuplicate == null)
                    throw new InvalidOperationException("A duplicate submission needs a teacher confirmation, but no confirmation handler is available.");
                if (!confirmDuplicate(duplicate))
                {
                    result.SkippedDuplicateCount++;
                    return;
                }
            }

            savedVideo = Path.Combine(videoStorageDir, Guid.NewGuid().ToString("N") + ".mp4");
            File.Copy(sourceVideo, savedVideo, false);
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction tx = connection.BeginTransaction())
                {
                    int levelId;
                    int questionnaireId;
                    EnsureTeacherAssignment(connection, tx, teacherId, metadata, out levelId, out questionnaireId);
                    if (duplicate != null)
                    {
                        if (duplicate.LevelId != levelId)
                            throw new InvalidOperationException("The target level changed while waiting for duplicate confirmation. Import the file again.");
                        legacyVideosToDelete = DeletePendingDuplicates(
                            connection, tx, teacherId, levelId, metadata.Courriel, out replacedCount);
                    }
                    int studentId = UpsertStudent(connection, tx, teacherId, levelId, metadata, out studentCreated);
                    // 1. Le groupe choisi par l'étudiant (s'il n'a pas encore de groupe ; sinon seulement si l'enseignant l'a demandé)
                    int chosenGroup = ResolveChosenGroup(connection, tx, teacherId, levelId, metadata.IdGroupe, metadata.NomGroupe, out _);
                    if (chosenGroup > 0)
                    {
                        if (AssignGroupIfNone(connection, tx, teacherId, levelId, studentId, chosenGroup))
                        {
                            result.GroupAssignedCount++;
                            result.ChosenGroupCount++;
                        }
                        else if (moveToChosenGroup && MoveToGroup(connection, tx, teacherId, levelId, studentId, chosenGroup))
                        {
                            result.GroupMovedCount++;
                        }
                    }
                    // 2. Sinon, le groupe choisi par l'enseignant pour ceux qui n'en ont pas
                    if (groupIdForUngrouped > 0 && AssignGroupIfNone(connection, tx, teacherId, levelId, studentId, groupIdForUngrouped))
                        result.GroupAssignedCount++;
                    int evaluationId;
                    using (SqliteCommand insert = connection.CreateCommand())
                    {
                        insert.Transaction = tx;
                        AssurerColonneDetails(connection, tx);
                        insert.CommandText = @"INSERT INTO EvaluationEtudiant(nomEtudiant, prenomEtudiant, courrielEtudiant, idNiveau, idQuestionnaire,
                            cheminVideo, dateSoumission, idEnseignant, idEtudiant, detailsEntrevue)
                            VALUES(@last, @first, @email, @level, @quiz, @video, @date, @teacher, @student, @details);
                            SELECT last_insert_rowid();";
                        string details = S_DetailsEntrevue.VersJson(metadata);
                        insert.Parameters.AddWithValue("@details", details == null ? (object)DBNull.Value : details);
                        insert.Parameters.AddWithValue("@last", metadata.Nom ?? string.Empty); insert.Parameters.AddWithValue("@first", metadata.Prenom ?? string.Empty);
                        insert.Parameters.AddWithValue("@email", metadata.Courriel.Trim()); insert.Parameters.AddWithValue("@level", levelId);
                        insert.Parameters.AddWithValue("@quiz", questionnaireId); insert.Parameters.AddWithValue("@video", savedVideo);
                        insert.Parameters.AddWithValue("@date", string.IsNullOrWhiteSpace(metadata.DateSession) ? (object)DBNull.Value : metadata.DateSession); insert.Parameters.AddWithValue("@teacher", teacherId);
                        insert.Parameters.AddWithValue("@student", studentId); evaluationId = Convert.ToInt32(insert.ExecuteScalar());
                    }
                    if (metadata.TriggersDetectes != null)
                    {
                        foreach (S_TriggerLog trigger in metadata.TriggersDetectes)
                        {
                            if (trigger == null || trigger.IdQuestion <= 0) continue;
                            using (SqliteCommand validateQuestion = connection.CreateCommand())
                            {
                                validateQuestion.Transaction = tx;
                                validateQuestion.CommandText = @"SELECT COUNT(*) FROM Question q JOIN Questionnaire quiz ON quiz.idQuestionnaire=q.idQuestionnaire
                                    JOIN Niveau n ON n.idNiveau=quiz.idNiveau WHERE q.idQuestion=@question AND quiz.idQuestionnaire=@quiz AND n.idEnseignant=@teacher;";
                                validateQuestion.Parameters.AddWithValue("@question", trigger.IdQuestion); validateQuestion.Parameters.AddWithValue("@quiz", questionnaireId);
                                validateQuestion.Parameters.AddWithValue("@teacher", teacherId);
                                if (Convert.ToInt32(validateQuestion.ExecuteScalar()) == 0) continue;
                            }
                            using (SqliteCommand triggerInsert = connection.CreateCommand())
                            {
                                triggerInsert.Transaction = tx;
                                triggerInsert.CommandText = "INSERT INTO TriggersDeclenchesEtudiant(idEvaluation, idQuestion, motCleDetecte, pointsGagnes) VALUES(@eval, @question, @keyword, @points);";
                                triggerInsert.Parameters.AddWithValue("@eval", evaluationId); triggerInsert.Parameters.AddWithValue("@question", trigger.IdQuestion);
                                triggerInsert.Parameters.AddWithValue("@keyword", trigger.MotCle ?? string.Empty); triggerInsert.Parameters.AddWithValue("@points", trigger.Points);
                                triggerInsert.ExecuteNonQuery();
                            }
                        }
                    }
                    tx.Commit();
                }
            }
            result.ImportedCount++;
            if (studentCreated) result.CreatedStudentsCount++;
            result.ReplacedSubmissionCount += replacedCount;
            savedVideo = null;
            foreach (string legacyVideoPath in legacyVideosToDelete)
                TryDeleteLegacyVideo(legacyVideoPath, displayPath, result);
        }
        catch (Exception ex)
        {
            result.Failures.Add(new ImportFileIssue { FilePath = displayPath, Exception = ex });
            TryDeleteFile(savedVideo, displayPath, result);
        }
        finally { TryDeleteDirectory(temp, displayPath, result); }
    }

    // Colonne ajoutée pour le format 2 de l'export étudiant (questions, réponses, moments dans la vidéo).
    // Les anciennes bases n'ont pas cette colonne : on l'ajoute, sans toucher aux données existantes.
    public static void AssurerColonneDetails(SqliteConnection connection, SqliteTransaction tx)
    {
        using (SqliteCommand check = connection.CreateCommand())
        {
            check.Transaction = tx;
            check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('EvaluationEtudiant') WHERE name = 'detailsEntrevue';";
            if (Convert.ToInt64(check.ExecuteScalar()) > 0) return;
        }
        using (SqliteCommand alter = connection.CreateCommand())
        {
            alter.Transaction = tx;
            alter.CommandText = "ALTER TABLE EvaluationEtudiant ADD COLUMN detailsEntrevue TEXT;";
            alter.ExecuteNonQuery();
        }
    }

    private DuplicateSubmissionInfo FindPendingDuplicate(int teacherId, S_StudentMetadata metadata)
    {
        using (SqliteConnection connection = new SqliteConnection(connectionString))
        {
            connection.OpenWithForeignKeys();
            int levelId;
            string levelName;
            if (!TryFindTeacherLevelForImport(connection, teacherId, metadata, out levelId, out levelName))
                return null;

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT e.idEvaluation,e.prenomEtudiant,e.nomEtudiant,n.nom
                    FROM EvaluationEtudiant e
                    JOIN Niveau n ON n.idNiveau=e.idNiveau
                    WHERE lower(trim(COALESCE(e.courrielEtudiant,'')))=lower(@email)
                      AND e.idNiveau=@level AND e.estCorrige=0
                      AND e.idEnseignant=@teacher AND n.idEnseignant=@teacher
                    ORDER BY e.idEvaluation DESC LIMIT 1;";
                command.Parameters.AddWithValue("@email", metadata.Courriel.Trim());
                command.Parameters.AddWithValue("@level", levelId);
                command.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = command.ExecuteReader())
                {
                    if (!reader.Read())
                        return null;

                    string existingName = JoinStudentName(
                        reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                        reader.IsDBNull(2) ? string.Empty : reader.GetString(2));
                    string incomingName = JoinStudentName(metadata.Prenom, metadata.Nom);
                    return new DuplicateSubmissionInfo
                    {
                        EvaluationId = reader.GetInt32(0),
                        LevelId = levelId,
                        StudentName = string.IsNullOrWhiteSpace(existingName)
                            ? (string.IsNullOrWhiteSpace(incomingName) ? metadata.Courriel.Trim() : incomingName)
                            : existingName,
                        LevelName = reader.IsDBNull(3) ? levelName : reader.GetString(3)
                    };
                }
            }
        }
    }

    private static bool TryFindTeacherLevelForImport(SqliteConnection connection, int teacherId,
        S_StudentMetadata metadata, out int levelId, out string levelName)
    {
        int canonicalOrder = GetCanonicalLevelOrder(metadata);
        if (canonicalOrder > 0 && FindCanonicalTeacherLevel(
                connection, null, teacherId, canonicalOrder, out levelId, out levelName))
            return true;

        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = @"SELECT idNiveau,nom FROM Niveau
                WHERE idNiveau=@level AND idEnseignant=@teacher LIMIT 1;";
            command.Parameters.AddWithValue("@level", metadata.IdNiveau);
            command.Parameters.AddWithValue("@teacher", teacherId);
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                if (reader.Read())
                {
                    string ownedName = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                    if (!IsLegacyImportedLevel(ownedName))
                    {
                        levelId = reader.GetInt32(0);
                        levelName = string.IsNullOrWhiteSpace(ownedName) ? "this proficiency level" : ownedName;
                        return true;
                    }
                }
            }
        }

        // Older archives can contain a source database ID rather than a level name.
        // Map unknown foreign IDs to the highest official proficiency band instead of
        // creating a visible "Imported level N" card.
        if (canonicalOrder <= 0 && !HasExplicitLevelName(metadata) && metadata.IdNiveau > 3)
            return FindCanonicalTeacherLevel(connection, null, teacherId, 3, out levelId, out levelName);

        levelId = 0;
        levelName = null;
        return false;
    }

    private static bool FindCanonicalTeacherLevel(SqliteConnection connection, SqliteTransaction tx,
        int teacherId, int order, out int levelId, out string levelName)
    {
        string canonicalName = GetCanonicalLevelName(order);
        using (SqliteCommand command = connection.CreateCommand())
        {
            if (tx != null)
                command.Transaction = tx;
            command.CommandText = @"SELECT idNiveau,nom FROM Niveau
                WHERE idEnseignant=@teacher AND ordre=@order
                  AND lower(trim(nom))=lower(@name)
                ORDER BY idNiveau LIMIT 1;";
            command.Parameters.AddWithValue("@teacher", teacherId);
            command.Parameters.AddWithValue("@order", order);
            command.Parameters.AddWithValue("@name", canonicalName);
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                if (reader.Read())
                {
                    levelId = reader.GetInt32(0);
                    levelName = reader.IsDBNull(1) ? canonicalName : reader.GetString(1);
                    return true;
                }
            }
        }

        levelId = 0;
        levelName = null;
        return false;
    }

    private static int GetCanonicalLevelOrder(S_StudentMetadata metadata)
    {
        if (metadata == null)
            return 0;

        string levelName = FirstNonEmpty(metadata.NomNiveau, metadata.NameNiveau, metadata.LevelName);
        if (!string.IsNullOrWhiteSpace(levelName))
        {
            int namedOrder = GetCanonicalLevelOrder(levelName);
            if (namedOrder > 0)
                return namedOrder;
            return 0;
        }

        return metadata.IdNiveau >= 1 && metadata.IdNiveau <= 3 ? metadata.IdNiveau : 0;
    }

    private static int GetCanonicalLevelOrder(string levelName)
    {
        string value = (levelName ?? string.Empty).Trim().ToLowerInvariant();
        value = value.Replace("_", " ").Replace("-", " ");

        if (value.Contains("beginner") || value.Contains("basic") || value == "level 1" ||
            value == "l1" || value == "a1" || value == "a2")
            return 1;
        if (value.Contains("intermediate") || value.Contains("developing") || value == "level 2" ||
            value == "l2" || value == "b1" || value == "b2")
            return 2;
        if (value.Contains("advanced") || value.Contains("expert") || value.Contains("proficient") ||
            value == "level 3" || value == "level 4" || value == "l3" || value == "l4" ||
            value == "c1" || value == "c2")
            return 3;

        return 0;
    }

    private static string GetCanonicalLevelName(int order)
    {
        switch (order)
        {
            case 1: return "Beginner ESL";
            case 2: return "Intermediate ESL";
            default: return "Advanced ESL";
        }
    }

    private static string GetCanonicalLevelDescription(int order)
    {
        switch (order)
        {
            case 1: return "College ESL proficiency level for beginner learners.";
            case 2: return "College ESL proficiency level for intermediate learners.";
            default: return "College ESL proficiency level for advanced learners.";
        }
    }

    private static string FirstNonEmpty(params string[] values)
    {
        if (values == null)
            return null;
        foreach (string value in values)
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        return null;
    }

    private static bool HasExplicitLevelName(S_StudentMetadata metadata)
    {
        return metadata != null && !string.IsNullOrWhiteSpace(
            FirstNonEmpty(metadata.NomNiveau, metadata.NameNiveau, metadata.LevelName));
    }

    private static bool IsLegacyImportedLevel(string name)
    {
        return !string.IsNullOrWhiteSpace(name) &&
            name.Trim().StartsWith("Imported level ", StringComparison.OrdinalIgnoreCase);
    }

    private static string JoinStudentName(string firstName, string lastName)
    {
        string first = (firstName ?? string.Empty).Trim();
        string last = (lastName ?? string.Empty).Trim();
        return (first + " " + last).Trim();
    }

    private static List<string> DeletePendingDuplicates(SqliteConnection connection, SqliteTransaction tx,
        int teacherId, int levelId, string email, out int deletedCount)
    {
        deletedCount = 0;
        List<PendingEvaluationRecord> records = new List<PendingEvaluationRecord>();
        using (SqliteCommand find = connection.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = @"SELECT idEvaluation,cheminVideo FROM EvaluationEtudiant
                WHERE lower(trim(COALESCE(courrielEtudiant,'')))=lower(@email)
                  AND idNiveau=@level AND estCorrige=0 AND idEnseignant=@teacher
                ORDER BY idEvaluation;";
            find.Parameters.AddWithValue("@email", email.Trim());
            find.Parameters.AddWithValue("@level", levelId);
            find.Parameters.AddWithValue("@teacher", teacherId);
            using (SqliteDataReader reader = find.ExecuteReader())
            {
                while (reader.Read())
                {
                    records.Add(new PendingEvaluationRecord
                    {
                        Id = reader.GetInt32(0),
                        VideoPath = reader.IsDBNull(1) ? string.Empty : reader.GetString(1)
                    });
                }
            }
        }

        List<string> removedVideoPaths = new List<string>();
        foreach (PendingEvaluationRecord record in records)
        {
            using (SqliteCommand deleteTriggers = connection.CreateCommand())
            {
                deleteTriggers.Transaction = tx;
                deleteTriggers.CommandText = "DELETE FROM TriggersDeclenchesEtudiant WHERE idEvaluation=@evaluation;";
                deleteTriggers.Parameters.AddWithValue("@evaluation", record.Id);
                deleteTriggers.ExecuteNonQuery();
            }

            using (SqliteCommand deleteEvaluation = connection.CreateCommand())
            {
                deleteEvaluation.Transaction = tx;
                deleteEvaluation.CommandText = @"DELETE FROM EvaluationEtudiant
                    WHERE idEvaluation=@evaluation AND idEnseignant=@teacher AND idNiveau=@level
                      AND estCorrige=0 AND lower(trim(COALESCE(courrielEtudiant,'')))=lower(@email);";
                deleteEvaluation.Parameters.AddWithValue("@evaluation", record.Id);
                deleteEvaluation.Parameters.AddWithValue("@teacher", teacherId);
                deleteEvaluation.Parameters.AddWithValue("@level", levelId);
                deleteEvaluation.Parameters.AddWithValue("@email", email.Trim());
                if (deleteEvaluation.ExecuteNonQuery() == 1)
                {
                    deletedCount++;
                    if (!string.IsNullOrWhiteSpace(record.VideoPath))
                        removedVideoPaths.Add(record.VideoPath);
                }
            }
        }

        List<string> safeToDelete = new List<string>();
        HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in removedVideoPaths)
        {
            if (!seenPaths.Add(path))
                continue;

            using (SqliteCommand references = connection.CreateCommand())
            {
                references.Transaction = tx;
                references.CommandText = "SELECT COUNT(*) FROM EvaluationEtudiant WHERE cheminVideo=@path;";
                references.Parameters.AddWithValue("@path", path);
                if (Convert.ToInt32(references.ExecuteScalar()) == 0)
                    safeToDelete.Add(path);
            }
        }

        return safeToDelete;
    }

    private static S_StudentMetadata ReadStudentMetadata(string extractionRoot)
    {
        string[] extractedFiles = Directory.GetFiles(extractionRoot, "*", SearchOption.AllDirectories);
        List<string> candidates = new List<string>();
        foreach (string path in extractedFiles)
        {
            if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                continue;
            string name = Path.GetFileName(path);
            if (name.StartsWith("._", StringComparison.Ordinal) ||
                path.IndexOf(Path.DirectorySeparatorChar + "__MACOSX" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                continue;
            candidates.Add(path);
        }

        candidates.Sort((left, right) =>
        {
            bool leftPreferred = string.Equals(Path.GetFileName(left), "student_info.json", StringComparison.OrdinalIgnoreCase);
            bool rightPreferred = string.Equals(Path.GetFileName(right), "student_info.json", StringComparison.OrdinalIgnoreCase);
            if (leftPreferred == rightPreferred) return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
            return leftPreferred ? -1 : 1;
        });

        if (candidates.Count == 0)
            throw new InvalidDataException("The ZIP contains no usable .json metadata file. Include student_info.json anywhere in the archive.");

        List<Exception> parseErrors = new List<Exception>();
        foreach (string path in candidates)
        {
            try
            {
                S_StudentMetadata metadata = JsonUtility.FromJson<S_StudentMetadata>(File.ReadAllText(path));
                if (metadata != null && !string.IsNullOrWhiteSpace(metadata.Courriel) &&
                    metadata.IdNiveau > 0 && metadata.IdQuestionnaire > 0)
                    return metadata;

                parseErrors.Add(new InvalidDataException(
                    Path.GetFileName(path) + " does not contain Courriel, IdNiveau and IdQuestionnaire values."));
            }
            catch (Exception exception)
            {
                parseErrors.Add(new InvalidDataException("Could not parse " + Path.GetFileName(path) + ".", exception));
            }
        }

        string message = "No valid student metadata was found in the ZIP's JSON files. " +
            "A JSON file must contain a student email and positive IdNiveau and IdQuestionnaire values.";
        Exception inner = parseErrors.Count == 1 ? parseErrors[0] : new AggregateException(parseErrors);
        throw new InvalidDataException(message, inner);
    }

    private static string FindRecordingFile(string extractionRoot)
    {
        string[] extractedFiles = Directory.GetFiles(extractionRoot, "*", SearchOption.AllDirectories);
        List<string> candidates = new List<string>();
        foreach (string path in extractedFiles)
        {
            if (!string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase))
                continue;
            string name = Path.GetFileName(path);
            if (!name.StartsWith("._", StringComparison.Ordinal) &&
                path.IndexOf(Path.DirectorySeparatorChar + "__MACOSX" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) < 0)
                candidates.Add(path);
        }

        foreach (string path in candidates)
            if (string.Equals(Path.GetFileName(path), "student_recording.mp4", StringComparison.OrdinalIgnoreCase))
                return path;

        if (candidates.Count == 1)
            return candidates[0];
        if (candidates.Count == 0)
            throw new InvalidDataException("The ZIP does not contain a student_recording.mp4 or another MP4 video file.");

        throw new InvalidDataException("The ZIP contains multiple MP4 files but none is named student_recording.mp4. Rename the submitted recording to avoid ambiguity.");
    }

    private static int UpsertStudent(SqliteConnection connection, SqliteTransaction tx, int teacherId,
        int levelId, S_StudentMetadata metadata, out bool created)
    {
        created = false;
        string email = metadata.Courriel.Trim();
        int studentId = 0;
        int? existingTeacherId = null;
        int? existingLevelId = null;

        using (SqliteCommand find = connection.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = @"SELECT idEtudiant,idEnseignant,idNiveau_Actuel FROM Etudiant
                WHERE lower(courriel)=lower(@email) ORDER BY idEtudiant LIMIT 2;";
            find.Parameters.AddWithValue("@email", email);
            using (SqliteDataReader reader = find.ExecuteReader())
            {
                if (reader.Read())
                {
                    studentId = reader.GetInt32(0);
                    existingTeacherId = reader.IsDBNull(1) ? (int?)null : reader.GetInt32(1);
                    existingLevelId = reader.IsDBNull(2) ? (int?)null : reader.GetInt32(2);
                    if (reader.Read())
                        throw new InvalidDataException("Multiple student records match the email address " + email + ". Resolve the duplicate records before importing.");
                }
            }
        }

        if (studentId == 0)
        {
            using (SqliteCommand insert = connection.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText = @"INSERT INTO Etudiant(prenom,nom,courriel,idEnseignant,idNiveau_Actuel)
                    VALUES(@first,@last,@email,@teacher,@level);
                    SELECT last_insert_rowid();";
                insert.Parameters.AddWithValue("@first", metadata.Prenom ?? string.Empty);
                insert.Parameters.AddWithValue("@last", metadata.Nom ?? string.Empty);
                insert.Parameters.AddWithValue("@email", email);
                insert.Parameters.AddWithValue("@teacher", teacherId);
                insert.Parameters.AddWithValue("@level", levelId);
                studentId = Convert.ToInt32(insert.ExecuteScalar());
            }
            created = true;
            return studentId;
        }

        if (existingTeacherId.HasValue && existingTeacherId.Value != 0 && existingTeacherId.Value != teacherId)
            throw new InvalidDataException("This student email is already assigned to another teacher workspace and cannot be imported here.");

        bool assignLevel = !existingTeacherId.HasValue || existingTeacherId.Value == 0 || !existingLevelId.HasValue;
        if (!assignLevel)
        {
            using (SqliteCommand verifyLevel = connection.CreateCommand())
            {
                verifyLevel.Transaction = tx;
                verifyLevel.CommandText = "SELECT COUNT(*) FROM Niveau WHERE idNiveau=@level AND idEnseignant=@teacher;";
                verifyLevel.Parameters.AddWithValue("@level", existingLevelId.Value);
                verifyLevel.Parameters.AddWithValue("@teacher", teacherId);
                assignLevel = Convert.ToInt32(verifyLevel.ExecuteScalar()) != 1;
            }
        }

        using (SqliteCommand update = connection.CreateCommand())
        {
            update.Transaction = tx;
            update.CommandText = @"UPDATE Etudiant
                SET prenom=CASE WHEN trim(COALESCE(prenom,''))='' THEN @first ELSE prenom END,
                    nom=CASE WHEN trim(COALESCE(nom,''))='' THEN @last ELSE nom END,
                    idEnseignant=@teacher,
                    idNiveau_Actuel=CASE WHEN @assignLevel=1 THEN @level ELSE idNiveau_Actuel END
                WHERE idEtudiant=@student AND (idEnseignant IS NULL OR idEnseignant=0 OR idEnseignant=@teacher);";
            update.Parameters.AddWithValue("@first", metadata.Prenom ?? string.Empty);
            update.Parameters.AddWithValue("@last", metadata.Nom ?? string.Empty);
            update.Parameters.AddWithValue("@teacher", teacherId);
            update.Parameters.AddWithValue("@level", levelId);
            update.Parameters.AddWithValue("@assignLevel", assignLevel ? 1 : 0);
            update.Parameters.AddWithValue("@student", studentId);
            if (update.ExecuteNonQuery() != 1)
                throw new InvalidDataException("The existing student could not be assigned to this teacher's level.");
        }

        return studentId;
    }

    private static void EnsureTeacherAssignment(SqliteConnection connection, SqliteTransaction tx, int teacherId,
        S_StudentMetadata metadata, out int levelId, out int questionnaireId)
    {
        int canonicalOrder = GetCanonicalLevelOrder(metadata);
        if (canonicalOrder <= 0)
        {
            using (SqliteCommand exact = connection.CreateCommand())
            {
                exact.Transaction = tx;
                exact.CommandText = @"SELECT n.idNiveau, q.idQuestionnaire
                    FROM Questionnaire q
                    JOIN Niveau n ON n.idNiveau = q.idNiveau
                    WHERE q.idQuestionnaire = @quiz AND n.idNiveau = @level
                      AND n.idEnseignant = @teacher
                      AND lower(trim(n.nom)) NOT LIKE 'imported level %'
                    LIMIT 1;";
                exact.Parameters.AddWithValue("@quiz", metadata.IdQuestionnaire);
                exact.Parameters.AddWithValue("@level", metadata.IdNiveau);
                exact.Parameters.AddWithValue("@teacher", teacherId);
                using (SqliteDataReader reader = exact.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        levelId = reader.GetInt32(0);
                        questionnaireId = reader.GetInt32(1);
                        return;
                    }
                }
            }
        }

        levelId = canonicalOrder > 0
            ? FindOrCreateCanonicalTeacherLevel(connection, tx, teacherId, canonicalOrder)
            : 0;

        if (levelId <= 0 && canonicalOrder <= 0)
        {
            levelId = FindOwnedLevel(connection, tx, teacherId, metadata.IdNiveau);
            if (levelId <= 0 && !HasExplicitLevelName(metadata) && metadata.IdNiveau > 3)
            {
                canonicalOrder = 3;
                levelId = FindOrCreateCanonicalTeacherLevel(connection, tx, teacherId, canonicalOrder);
                Debug.LogWarning("[EVALUATION IMPORT] Source level " + metadata.IdNiveau +
                    " has no proficiency name; it was mapped to Advanced ESL.");
            }
        }

        if (levelId <= 0)
            throw new InvalidDataException(
                "The submission level could not be matched to this teacher's proficiency levels. " +
                "Include NomNiveau as Beginner ESL, Intermediate ESL, or Advanced ESL in the metadata.");

        questionnaireId = FindTeacherQuestionnaire(
            connection, tx, teacherId, levelId, metadata.IdQuestionnaire, metadata.NameQuestionnaire);

        if (questionnaireId <= 0)
        {
            string requestedTitle = string.IsNullOrWhiteSpace(metadata.NameQuestionnaire)
                ? "source questionnaire " + metadata.IdQuestionnaire
                : "'" + metadata.NameQuestionnaire.Trim() + "'";
            throw new InvalidDataException(
                "No teacher questionnaire matches " + requestedTitle + " at this level. " +
                "Create the questionnaire first, then import the submission again. " +
                "No questionnaire was created automatically.");
        }
    }

    private static int FindTeacherQuestionnaire(SqliteConnection connection, SqliteTransaction tx,
        int teacherId, int levelId, int sourceQuestionnaireId, string questionnaireTitle)
    {
        if (sourceQuestionnaireId > 0)
        {
            using (SqliteCommand exact = connection.CreateCommand())
            {
                exact.Transaction = tx;
                exact.CommandText = @"SELECT q.idQuestionnaire
                    FROM Questionnaire q
                    JOIN Niveau n ON n.idNiveau = q.idNiveau
                    WHERE q.idQuestionnaire = @quiz AND q.idNiveau = @level
                      AND n.idEnseignant = @teacher
                    LIMIT 1;";
                exact.Parameters.AddWithValue("@quiz", sourceQuestionnaireId);
                exact.Parameters.AddWithValue("@level", levelId);
                exact.Parameters.AddWithValue("@teacher", teacherId);
                object value = exact.ExecuteScalar();
                if (value != null && value != DBNull.Value)
                    return Convert.ToInt32(value);
            }
        }

        if (string.IsNullOrWhiteSpace(questionnaireTitle))
            return 0;

        using (SqliteCommand byTitle = connection.CreateCommand())
        {
            byTitle.Transaction = tx;
            byTitle.CommandText = @"SELECT q.idQuestionnaire
                FROM Questionnaire q
                JOIN Niveau n ON n.idNiveau = q.idNiveau
                WHERE q.idNiveau = @level
                  AND n.idEnseignant = @teacher
                  AND lower(trim(q.titre)) = lower(trim(@title))
                ORDER BY q.idQuestionnaire
                LIMIT 1;";
            byTitle.Parameters.AddWithValue("@level", levelId);
            byTitle.Parameters.AddWithValue("@teacher", teacherId);
            byTitle.Parameters.AddWithValue("@title", questionnaireTitle.Trim());
            object value = byTitle.ExecuteScalar();
            return value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value);
        }
    }
    private static int FindOwnedLevel(SqliteConnection connection, SqliteTransaction tx, int teacherId, int sourceLevelId)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = @"SELECT idNiveau FROM Niveau WHERE idNiveau=@level AND idEnseignant=@teacher
                AND lower(trim(nom)) NOT LIKE 'imported level %' LIMIT 1;";
            command.Parameters.AddWithValue("@level", sourceLevelId); command.Parameters.AddWithValue("@teacher", teacherId);
            object value = command.ExecuteScalar();
            return value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value);
        }
    }

    private static int FindOrCreateCanonicalTeacherLevel(SqliteConnection connection, SqliteTransaction tx,
        int teacherId, int order)
    {
        int levelId;
        string levelName;
        if (FindCanonicalTeacherLevel(connection, tx, teacherId, order, out levelId, out levelName))
            return levelId;

        using (SqliteCommand create = connection.CreateCommand())
        {
            create.Transaction = tx;
            create.CommandText = @"INSERT INTO Niveau(nom,description,ordre,idEnseignant)
                SELECT @name,@description,@order,@teacher
                WHERE NOT EXISTS (SELECT 1 FROM Niveau WHERE idEnseignant=@teacher AND ordre=@order AND lower(trim(nom))=lower(@name));";
            create.Parameters.AddWithValue("@name", GetCanonicalLevelName(order));
            create.Parameters.AddWithValue("@description", GetCanonicalLevelDescription(order));
            create.Parameters.AddWithValue("@order", order);
            create.Parameters.AddWithValue("@teacher", teacherId);
            create.ExecuteNonQuery();
        }

        return FindCanonicalTeacherLevel(connection, tx, teacherId, order, out levelId, out levelName)
            ? levelId
            : 0;
    }

    private static string GetDisplayPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "(unknown ZIP path)";
        try { return Path.GetFullPath(path); } catch { return path; }
    }

    private void TryDeleteLegacyVideo(string path, string zipPath, ImportBatchResult result)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            string managedRoot = Path.GetFullPath(videoStorageDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            if (!fullPath.StartsWith(managedRoot, StringComparison.OrdinalIgnoreCase))
            {
                result.Warnings.Add(new ImportFileIssue
                {
                    FilePath = zipPath,
                    Exception = new IOException("A replaced video was left on disk because its path is outside the managed video folder: " + fullPath)
                });
                return;
            }

            if (File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch (Exception exception)
        {
            result.Warnings.Add(new ImportFileIssue
            {
                FilePath = zipPath,
                Exception = new IOException("The replaced video could not be removed from disk.", exception)
            });
        }
    }

    private static void TryDeleteFile(string path, string zipPath, ImportBatchResult result)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        try { File.Delete(path); }
        catch (Exception ex) { result.Warnings.Add(new ImportFileIssue { FilePath = zipPath, Exception = new IOException("Failed to remove a staged video after import failure.", ex) }); }
    }

    private static void TryDeleteDirectory(string path, string zipPath, ImportBatchResult result)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        try { Directory.Delete(path, true); }
        catch (Exception ex) { result.Warnings.Add(new ImportFileIssue { FilePath = zipPath, Exception = new IOException("Temporary ZIP extraction files could not be fully removed.", ex) }); }
    }

    // ---------------- Review-then-import (scan writes nothing) ----------------

    /// <summary>
    /// Lists the ZIP files of the folder and its sub-folders and analyses each one without writing anything:
    /// student, level, questionnaire, existing submissions and group. The checks reuse the import rules inside
    /// a transaction that is always rolled back.
    /// </summary>
    public List<ImportCandidate> ScanFolder(string folder, int teacherId)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new DirectoryNotFoundException("The selected folder could not be found.");

        List<string> zips = new List<string>();
        foreach (string path in Directory.GetFiles(folder, "*.zip", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(path).StartsWith("._", StringComparison.Ordinal) ||
                path.IndexOf(Path.DirectorySeparatorChar + "__MACOSX" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                continue;
            zips.Add(path);
        }
        zips.Sort(StringComparer.OrdinalIgnoreCase);

        List<ImportCandidate> candidates = new List<ImportCandidate>();
        Dictionary<string, string> seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string zip in zips)
        {
            ImportCandidate candidate = ScanOne(zip, folder, teacherId);
            if (candidate.Status != ImportCandidateStatus.Error)
            {
                string key = candidate.Email.Trim() + "|" + candidate.LevelId;
                if (seen.TryGetValue(key, out string firstFile))
                {
                    candidate.Status = ImportCandidateStatus.Error;
                    candidate.Include = false;
                    candidate.Error = "This student already has a file in this folder (" + firstFile + "). Only one submission per student is imported.";
                }
                else
                {
                    seen[key] = candidate.DisplayName;
                }
            }
            candidates.Add(candidate);
        }
        return candidates;
    }

    private ImportCandidate ScanOne(string zipPath, string root, int teacherId)
    {
        ImportCandidate candidate = new ImportCandidate { ZipPath = zipPath, DisplayName = RelativeName(root, zipPath) };
        try
        {
            if (teacherId <= 0)
                throw new InvalidOperationException("Sign in again before importing submissions.");

            S_StudentMetadata metadata;
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                metadata = ReadStudentMetadata(archive);
                CheckRecordingEntry(archive);
            }
            candidate.FirstName = (metadata.Prenom ?? string.Empty).Trim();
            candidate.LastName = (metadata.Nom ?? string.Empty).Trim();
            candidate.Email = metadata.Courriel.Trim();
            candidate.SubmittedAt = metadata.DateSession;
            candidate.QuestionnaireTitle = metadata.NameQuestionnaire;

            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys();
                using (SqliteTransaction tx = connection.BeginTransaction())
                {
                    try
                    {
                        EnsureTeacherAssignment(connection, tx, teacherId, metadata, out int levelId, out int questionnaireId);
                        candidate.LevelId = levelId;
                        candidate.LevelName = ScalarText(connection, tx, "SELECT nom FROM Niveau WHERE idNiveau=@a;", levelId, 0);
                        candidate.QuestionnaireTitle = ScalarText(connection, tx, "SELECT titre FROM Questionnaire WHERE idQuestionnaire=@a;", questionnaireId, 0);
                        candidate.ChosenGroupId = ResolveChosenGroup(connection, tx, teacherId, levelId, metadata.IdGroupe, metadata.NomGroupe, out string chosenName);
                        candidate.ChosenGroupName = candidate.ChosenGroupId > 0 ? chosenName : (metadata.NomGroupe ?? string.Empty).Trim();
                        candidate.ChosenGroupMissing = candidate.ChosenGroupId == 0 && !string.IsNullOrWhiteSpace(metadata.NomGroupe);

                        using (SqliteCommand find = connection.CreateCommand())
                        {
                            find.Transaction = tx;
                            find.CommandText = "SELECT idEtudiant, idEnseignant FROM Etudiant WHERE lower(courriel)=lower(@email) ORDER BY idEtudiant LIMIT 2;";
                            find.Parameters.AddWithValue("@email", candidate.Email);
                            using (SqliteDataReader reader = find.ExecuteReader())
                            {
                                if (!reader.Read())
                                {
                                    candidate.IsNewStudent = true;
                                }
                                else
                                {
                                    int studentId = reader.GetInt32(0);
                                    int owner = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
                                    if (reader.Read())
                                        throw new InvalidDataException("Several student records use the e-mail " + candidate.Email + ". Resolve the duplicate records before importing.");
                                    if (owner != 0 && owner != teacherId)
                                        throw new InvalidDataException("This student e-mail belongs to another teacher workspace and cannot be imported here.");
                                    candidate.CurrentGroupName = CurrentGroupName(connection, tx, teacherId, levelId, studentId);
                                }
                            }
                        }

                        candidate.HasGradedSubmission = CountSubmissions(connection, tx, teacherId, levelId, candidate.Email, true) > 0;
                        candidate.Status = CountSubmissions(connection, tx, teacherId, levelId, candidate.Email, false) > 0
                            ? ImportCandidateStatus.PendingDuplicate
                            : ImportCandidateStatus.Ready;
                    }
                    finally
                    {
                        tx.Rollback(); // the scan never writes
                    }
                }
            }
        }
        catch (Exception exception)
        {
            candidate.Status = ImportCandidateStatus.Error;
            candidate.Include = false;
            candidate.Error = FriendlyImportError(exception);
        }
        return candidate;
    }

    /// <summary>
    /// Imports the reviewed files the teacher kept. Pending (ungraded) submissions are replaced only where the
    /// teacher chose so; graded submissions are never replaced. groupByLevel gives, per level, the group for
    /// students who have no group in that level yet (students who already have one keep it).
    /// </summary>
    public ImportBatchResult ImportCandidates(IList<ImportCandidate> candidates, int teacherId,
        IDictionary<int, int> groupByLevel, Action<int, int> onProgress)
    {
        ImportBatchResult result = new ImportBatchResult();
        if (candidates == null)
            return result;
        if (teacherId <= 0)
        {
            result.Failures.Add(new ImportFileIssue { Exception = new InvalidOperationException("Sign in again before importing submissions.") });
            return result;
        }

        List<ImportCandidate> work = new List<ImportCandidate>();
        foreach (ImportCandidate candidate in candidates)
        {
            if (candidate == null)
                continue;
            if (candidate.WillBeImported)
                work.Add(candidate);
            else if (candidate.Status != ImportCandidateStatus.Error)
                result.SkippedDuplicateCount++;
        }

        result.AttemptedCount = work.Count;
        for (int i = 0; i < work.Count; i++)
        {
            ImportCandidate candidate = work[i];
            int groupId = groupByLevel != null && groupByLevel.TryGetValue(candidate.LevelId, out int chosen) ? chosen : 0;
            bool replace = candidate.ReplacePending;
            ImportOne(candidate.ZipPath, teacherId, info => replace, groupId, candidate.MoveToChosenGroup && candidate.ChosenGroupConflict, result);
            onProgress?.Invoke(i + 1, work.Count);
        }
        return result;
    }

    // Groupe de l'enseignant qui correspond au choix de l'étudiant : même identifiant dans ce niveau,
    // sinon même nom (le groupe a pu être recréé). 0 si aucun.
    private static int ResolveChosenGroup(SqliteConnection connection, SqliteTransaction tx, int teacherId, int levelId,
        int groupId, string groupName, out string resolvedName)
    {
        resolvedName = string.Empty;
        if (levelId <= 0 || (groupId <= 0 && string.IsNullOrWhiteSpace(groupName)))
            return 0;
        StudentGroupService.EnsureSchema(connection, tx);
        using (SqliteCommand byId = connection.CreateCommand())
        {
            byId.Transaction = tx;
            byId.CommandText = "SELECT nom FROM Groupe WHERE idGroupe=@group AND idNiveau=@level AND idEnseignant=@teacher;";
            byId.Parameters.AddWithValue("@group", groupId);
            byId.Parameters.AddWithValue("@level", levelId);
            byId.Parameters.AddWithValue("@teacher", teacherId);
            object name = groupId > 0 ? byId.ExecuteScalar() : null;
            if (name != null && name != DBNull.Value)
            {
                resolvedName = Convert.ToString(name);
                return groupId;
            }
        }
        if (string.IsNullOrWhiteSpace(groupName))
            return 0;
        using (SqliteCommand byName = connection.CreateCommand())
        {
            byName.Transaction = tx;
            byName.CommandText = "SELECT idGroupe, nom FROM Groupe WHERE lower(trim(nom))=lower(trim(@name)) AND idNiveau=@level AND idEnseignant=@teacher ORDER BY idGroupe LIMIT 1;";
            byName.Parameters.AddWithValue("@name", groupName);
            byName.Parameters.AddWithValue("@level", levelId);
            byName.Parameters.AddWithValue("@teacher", teacherId);
            using (SqliteDataReader reader = byName.ExecuteReader())
                if (reader.Read())
                {
                    resolvedName = reader.GetString(1);
                    return reader.GetInt32(0);
                }
        }
        return 0;
    }

    // Déplace l'étudiant dans un autre groupe du même niveau (seulement quand l'enseignant l'a demandé)
    private static bool MoveToGroup(SqliteConnection connection, SqliteTransaction tx, int teacherId, int levelId, int studentId, int groupId)
    {
        using (SqliteCommand leave = connection.CreateCommand())
        {
            leave.Transaction = tx;
            leave.CommandText = @"DELETE FROM MembreGroupe WHERE idEtudiant=@student
                AND idGroupe IN (SELECT idGroupe FROM Groupe WHERE idNiveau=@level AND idEnseignant=@teacher);";
            leave.Parameters.AddWithValue("@student", studentId);
            leave.Parameters.AddWithValue("@level", levelId);
            leave.Parameters.AddWithValue("@teacher", teacherId);
            leave.ExecuteNonQuery();
        }
        return AssignGroupIfNone(connection, tx, teacherId, levelId, studentId, groupId);
    }

    private static bool AssignGroupIfNone(SqliteConnection connection, SqliteTransaction tx, int teacherId,
        int levelId, int studentId, int groupId)
    {
        StudentGroupService.EnsureSchema(connection, tx);
        using (SqliteCommand owned = connection.CreateCommand())
        {
            owned.Transaction = tx;
            owned.CommandText = "SELECT 1 FROM Groupe WHERE idGroupe=@group AND idNiveau=@level AND idEnseignant=@teacher;";
            owned.Parameters.AddWithValue("@group", groupId);
            owned.Parameters.AddWithValue("@level", levelId);
            owned.Parameters.AddWithValue("@teacher", teacherId);
            if (owned.ExecuteScalar() == null)
                return false;
        }
        using (SqliteCommand existing = connection.CreateCommand())
        {
            existing.Transaction = tx;
            existing.CommandText = @"SELECT 1 FROM MembreGroupe m JOIN Groupe g ON g.idGroupe = m.idGroupe
                WHERE m.idEtudiant=@student AND g.idNiveau=@level AND g.idEnseignant=@teacher;";
            existing.Parameters.AddWithValue("@student", studentId);
            existing.Parameters.AddWithValue("@level", levelId);
            existing.Parameters.AddWithValue("@teacher", teacherId);
            if (existing.ExecuteScalar() != null)
                return false; // the student keeps the group the teacher already chose
        }
        using (SqliteCommand insert = connection.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = "INSERT INTO MembreGroupe(idGroupe, idEtudiant) VALUES(@group, @student);";
            insert.Parameters.AddWithValue("@group", groupId);
            insert.Parameters.AddWithValue("@student", studentId);
            insert.ExecuteNonQuery();
        }
        return true;
    }

    private static string CurrentGroupName(SqliteConnection connection, SqliteTransaction tx, int teacherId, int levelId, int studentId)
    {
        using (SqliteCommand probe = connection.CreateCommand())
        {
            probe.Transaction = tx;
            probe.CommandText = "SELECT 1 FROM sqlite_master WHERE type='table' AND name='MembreGroupe';";
            if (probe.ExecuteScalar() == null)
                return null;
        }
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = @"SELECT g.nom FROM MembreGroupe m JOIN Groupe g ON g.idGroupe = m.idGroupe
                WHERE m.idEtudiant=@student AND g.idNiveau=@level AND g.idEnseignant=@teacher LIMIT 1;";
            command.Parameters.AddWithValue("@student", studentId);
            command.Parameters.AddWithValue("@level", levelId);
            command.Parameters.AddWithValue("@teacher", teacherId);
            object value = command.ExecuteScalar();
            return value == null || value == DBNull.Value ? null : Convert.ToString(value);
        }
    }

    private static int CountSubmissions(SqliteConnection connection, SqliteTransaction tx, int teacherId, int levelId, string email, bool graded)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = @"SELECT COUNT(*) FROM EvaluationEtudiant
                WHERE lower(trim(COALESCE(courrielEtudiant,'')))=lower(@email) AND idNiveau=@level
                  AND idEnseignant=@teacher AND estCorrige=@graded;";
            command.Parameters.AddWithValue("@email", email.Trim());
            command.Parameters.AddWithValue("@level", levelId);
            command.Parameters.AddWithValue("@teacher", teacherId);
            command.Parameters.AddWithValue("@graded", graded ? 1 : 0);
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    private static string ScalarText(SqliteConnection connection, SqliteTransaction tx, string sql, int a, int b)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = sql;
            command.Parameters.AddWithValue("@a", a);
            object value = command.ExecuteScalar();
            return value == null || value == DBNull.Value ? string.Empty : Convert.ToString(value);
        }
    }

    // Same rules as ReadStudentMetadata(string), applied to the archive entries without extracting the video.
    private static S_StudentMetadata ReadStudentMetadata(ZipArchive archive)
    {
        List<ZipArchiveEntry> candidates = new List<ZipArchiveEntry>();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (!string.Equals(Path.GetExtension(entry.Name), ".json", StringComparison.OrdinalIgnoreCase))
                continue;
            if (entry.Name.StartsWith("._", StringComparison.Ordinal) ||
                entry.FullName.IndexOf("__MACOSX/", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;
            candidates.Add(entry);
        }
        candidates.Sort((left, right) =>
        {
            bool leftPreferred = string.Equals(left.Name, "student_info.json", StringComparison.OrdinalIgnoreCase);
            bool rightPreferred = string.Equals(right.Name, "student_info.json", StringComparison.OrdinalIgnoreCase);
            if (leftPreferred == rightPreferred) return string.Compare(left.FullName, right.FullName, StringComparison.OrdinalIgnoreCase);
            return leftPreferred ? -1 : 1;
        });
        if (candidates.Count == 0)
            throw new InvalidDataException("Not an Interv_You submission: the ZIP has no student information file.");

        foreach (ZipArchiveEntry entry in candidates)
        {
            try
            {
                string json;
                using (StreamReader reader = new StreamReader(entry.Open()))
                    json = reader.ReadToEnd();
                S_StudentMetadata metadata = JsonUtility.FromJson<S_StudentMetadata>(json);
                if (metadata != null && !string.IsNullOrWhiteSpace(metadata.Courriel) && metadata.IdNiveau > 0 && metadata.IdQuestionnaire > 0)
                    return metadata;
            }
            catch (Exception)
            {
                // try the next JSON file
            }
        }
        throw new InvalidDataException("The student information file is incomplete (e-mail, level or questionnaire missing).");
    }

    private static void CheckRecordingEntry(ZipArchive archive)
    {
        int count = 0;
        bool named = false;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (!string.Equals(Path.GetExtension(entry.Name), ".mp4", StringComparison.OrdinalIgnoreCase) ||
                entry.Name.StartsWith("._", StringComparison.Ordinal) ||
                entry.FullName.IndexOf("__MACOSX/", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;
            count++;
            if (string.Equals(entry.Name, "student_recording.mp4", StringComparison.OrdinalIgnoreCase))
                named = true;
        }
        if (count == 0)
            throw new InvalidDataException("The ZIP has no interview video (student_recording.mp4).");
        if (count > 1 && !named)
            throw new InvalidDataException("The ZIP has several videos and none is named student_recording.mp4.");
    }

    private static string FriendlyImportError(Exception exception)
    {
        Exception error = exception is AggregateException aggregate ? aggregate.GetBaseException() : exception;
        string message = error.Message ?? "Unknown error.";
        if (message.IndexOf("Central Directory", StringComparison.OrdinalIgnoreCase) >= 0 ||
            message.IndexOf("Number of entries", StringComparison.OrdinalIgnoreCase) >= 0)
            return "This file is not a valid ZIP archive.";
        return message;
    }

    private static string RelativeName(string root, string path)
    {
        try
        {
            string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) ? fullPath.Substring(fullRoot.Length) : Path.GetFileName(path);
        }
        catch (Exception)
        {
            return Path.GetFileName(path);
        }
    }


    public Dictionary<int, EvaluationSubmissionCounts> GetSubmissionCountsByLevel()
    {
        Dictionary<int, EvaluationSubmissionCounts> countsByLevel =
            new Dictionary<int, EvaluationSubmissionCounts>();
        int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0)
            return countsByLevel;

        const string sql = @"
            SELECT n.idNiveau,
                   COUNT(e.idEvaluation) AS totalCount,
                   COALESCE(SUM(CASE
                       WHEN e.idEvaluation IS NOT NULL AND COALESCE(e.estCorrige, 0) = 0 THEN 1
                       ELSE 0 END), 0) AS pendingCount
            FROM Niveau n
            LEFT JOIN EvaluationEtudiant e
                ON e.idNiveau = n.idNiveau AND e.idEnseignant = @teacher
            WHERE n.idEnseignant = @teacher
            GROUP BY n.idNiveau
            ORDER BY n.ordre, n.nom;";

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
                        countsByLevel[reader.GetInt32(0)] = new EvaluationSubmissionCounts
                        {
                            TotalCount = Convert.ToInt32(reader.GetValue(1)),
                            PendingCount = Convert.ToInt32(reader.GetValue(2))
                        };
                    }
                }
            }
        }

        return countsByLevel;
    }

    public List<EvaluationRecord> GetEvaluationsByLevel(int idNiveau)
    {
        List<EvaluationRecord> records = new List<EvaluationRecord>(); int teacherId = TeacherSession.CurrentTeacherId;
        if (teacherId <= 0) return records;
        const string sql = @"SELECT e.idEvaluation, e.nomEtudiant, e.prenomEtudiant, e.estCorrige FROM EvaluationEtudiant e
            JOIN Niveau n ON n.idNiveau=e.idNiveau WHERE e.idNiveau=@level AND e.idEnseignant=@teacher AND n.idEnseignant=@teacher;";
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys(); using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = sql; command.Parameters.AddWithValue("@level", idNiveau); command.Parameters.AddWithValue("@teacher", teacherId);
                    using (SqliteDataReader reader = command.ExecuteReader()) while (reader.Read()) records.Add(new EvaluationRecord
                    { IdEvaluation = reader.GetInt32(0), NomComplet = reader.GetString(1) + " " + reader.GetString(2), EstCorrige = reader.GetInt32(3) == 1 });
                }
            }
        }
        catch (Exception ex) { Debug.LogError("[EvaluationService] Could not read submissions: " + ex.Message); }
        return records;
    }

    public bool SaveTeacherGrade(int idEvaluation, double grade, string comment)
    {
        int teacherId = TeacherSession.CurrentTeacherId; if (teacherId <= 0) return false;
        try
        {
            using (SqliteConnection connection = new SqliteConnection(connectionString))
            {
                connection.OpenWithForeignKeys(); using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = @"UPDATE EvaluationEtudiant SET noteAjustee=@grade, commentaireEnseignant=@comment, estCorrige=1
                        WHERE idEvaluation=@id AND idEnseignant=@teacher;";
                    command.Parameters.AddWithValue("@grade", grade); command.Parameters.AddWithValue("@comment", comment ?? string.Empty);
                    command.Parameters.AddWithValue("@id", idEvaluation); command.Parameters.AddWithValue("@teacher", teacherId); return command.ExecuteNonQuery() == 1;
                }
            }
        }
        catch (Exception ex) { Debug.LogError("[EvaluationService] Could not save grade: " + ex.Message); return false; }
    }
}

using System;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using UnityEngine;
using System.IO;

public static class SqliteConnectionSecurity
{
    public static void OpenWithForeignKeys(this SqliteConnection connection)
    {
        connection.Open();
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA foreign_keys = ON;";
            command.ExecuteNonQuery();
            command.CommandText = "PRAGMA foreign_keys;";
            if (Convert.ToInt32(command.ExecuteScalar()) != 1)
                throw new InvalidOperationException("SQLite foreign key enforcement could not be enabled.");
        }
    }
}

public static class TeacherSession
{
    private static int teacherId;
    public static int CurrentTeacherId => teacherId;
    public static bool IsAuthenticated => teacherId > 0;
    public static void Open(int id) { if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id)); teacherId = id; }
    public static void Close() { teacherId = 0; }
}

public static class PasswordSecurity
{
    private const int Iterations = 180000;
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const string Prefix = "pbkdf2-sha256";

    public static string Hash(string password)
    {
        if (password == null) throw new ArgumentNullException(nameof(password));
        byte[] salt = new byte[SaltSize];
        using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
        byte[] hash;
        using (Rfc2898DeriveBytes derive = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256))
            hash = derive.GetBytes(HashSize);
        return Prefix + "$" + Iterations + "$" + Convert.ToBase64String(salt) + "$" + Convert.ToBase64String(hash);
    }

    public static bool Verify(string password, string stored)
    {
        bool needsUpgrade;
        return TryVerify(password, stored, out needsUpgrade);
    }

    public static bool TryVerify(string password, string stored, out bool needsUpgrade)
    {
        needsUpgrade = false;
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(stored)) return false;
        string[] parts = stored.Split('$');
        if (parts.Length == 4 && parts[0] == Prefix)
        {
            int iterations;
            byte[] salt, expected;
            if (!int.TryParse(parts[1], out iterations) || iterations < 10000 || iterations > 2000000) return false;
            try { salt = Convert.FromBase64String(parts[2]); expected = Convert.FromBase64String(parts[3]); }
            catch (FormatException) { return false; }
            byte[] actual;
            using (Rfc2898DeriveBytes derive = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
                actual = derive.GetBytes(expected.Length);
            return FixedTimeEquals(actual, expected);
        }

        bool valid = string.Equals(password, stored, StringComparison.Ordinal);
        if (!valid)
        {
            byte[] digest;
            using (SHA256 sha = SHA256.Create()) digest = sha.ComputeHash(Encoding.UTF8.GetBytes(password));
            string hex = BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant();
            string base64 = Convert.ToBase64String(digest);
            valid = string.Equals(stored, hex, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(stored, base64, StringComparison.Ordinal);
        }
        needsUpgrade = valid;
        return valid;
    }

    private static bool FixedTimeEquals(byte[] left, byte[] right)
    {
        if (left == null || right == null || left.Length != right.Length) return false;
        int difference = 0;
        for (int i = 0; i < left.Length; i++) difference |= left[i] ^ right[i];
        return difference == 0;
    }
}

public static class TenantSchema
{
    // Student attempt tables are written by the student journey. Their violations are reported but do not block start-up.
    private static readonly HashSet<string> NonBlockingForeignKeyTables =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Tentative", "ReponseTentative" };

    private static readonly string ConnectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    public static void Initialize(SqliteConnection connection)
    {
        using (SqliteTransaction tx = connection.BeginTransaction())
        {
            Execute(connection, tx, "PRAGMA defer_foreign_keys = ON;");
            Execute(connection, tx, @"CREATE TABLE IF NOT EXISTS Enseignant (
                idEnseignant INTEGER PRIMARY KEY AUTOINCREMENT, prenom TEXT NOT NULL, nom TEXT NOT NULL,
                courriel TEXT NOT NULL UNIQUE, motDePasseHash TEXT, dateCreation TEXT DEFAULT CURRENT_TIMESTAMP);");
            
            EnsureNiveau(connection, tx);
            EnsureEtudiant(connection, tx);
            EnsureGlossaire(connection, tx);
            CreateBaseTables(connection, tx);
            EnsureQuestionType(connection, tx);
            EnsureDeclencheur(connection, tx);
            EnsureEvaluationEtudiant(connection, tx);
            CreateSubmissionTriggerTable(connection, tx);

            Execute(connection, tx, "DROP TABLE IF EXISTS Activite;");
            Execute(connection, tx, "DROP TABLE IF EXISTS Classe;");
            Execute(connection, tx, "CREATE INDEX IF NOT EXISTS IX_Niveau_Teacher ON Niveau(idEnseignant, ordre);");
            Execute(connection, tx, "CREATE INDEX IF NOT EXISTS IX_Etudiant_TeacherLevel ON Etudiant(idEnseignant, idNiveau_Actuel);");
            Execute(connection, tx, "CREATE INDEX IF NOT EXISTS IX_EvaluationEtudiant_TeacherLevel ON EvaluationEtudiant(idEnseignant, idNiveau);");
            Execute(connection, tx, "CREATE INDEX IF NOT EXISTS IX_Questionnaire_Level ON Questionnaire(idNiveau);");
            Execute(connection, tx, "CREATE INDEX IF NOT EXISTS IX_Question_Questionnaire ON Question(idQuestionnaire, ordre);");
            Execute(connection, tx, "CREATE INDEX IF NOT EXISTS IX_Glossaire_Teacher ON Glossaire(idEnseignant);");
            LogForeignKeyIssues(connection, tx);
            Execute(connection, tx, "PRAGMA defer_foreign_keys = OFF;");
            tx.Commit();
        }
    }

    public static void EnsureTeacherWorkspace(int teacherId)
    {
        if (teacherId <= 0) throw new ArgumentOutOfRangeException(nameof(teacherId));

        string stage = "opening the database connection";
        try
        {
            using (SqliteConnection connection = new SqliteConnection(ConnectionString))
            {
                connection.OpenWithForeignKeys();

                // A scene may expose registration before the database manager has migrated an existing database.
                stage = "initializing the tenant schema";
                Initialize(connection);

                stage = "loading the official level catalog";
                List<OfficialLevelCatalog.LevelDefinition> officialLevels;
                string catalogError;
                if (!OfficialLevelCatalog.TryLoad(out officialLevels, out catalogError))
                {
                    // No default level is invented in code: the workspace simply stays without official levels.
                    Debug.LogError("[TenantSchema] " + catalogError + " Official levels were not provisioned for teacher " + teacherId + ".");
                    return;
                }

                using (SqliteTransaction tx = connection.BeginTransaction())
                {
                    Execute(connection, tx, "PRAGMA defer_foreign_keys = ON;");

                    stage = "migrating legacy starter level names";
                    MigrateLegacyStarterLevelNames(connection, tx, teacherId, officialLevels);

                    stage = "provisioning official levels";
                    ProvisionOfficialLevels(connection, tx, teacherId, officialLevels);

                    stage = "merging legacy imported levels into official proficiency levels";
                    MigrateLegacyImportedLevels(connection, tx, teacherId, officialLevels);

                    stage = "merging legacy fourth-level data into the highest official level";
                    MigrateLegacyLevelFourToHighest(connection, tx, teacherId, officialLevels);


                    stage = "validating and committing the workspace";
                    Execute(connection, tx, "PRAGMA defer_foreign_keys = OFF;");
                    tx.Commit();
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[TenantSchema] Workspace setup failed while " + stage + " for teacher " + teacherId + ":\n" + exception);
            throw;
        }
    }

    // Idempotent: a level is created only when the teacher has no level with the same order and name.
    // Identifiers are generated by SQLite (AUTOINCREMENT).
    private static void ProvisionOfficialLevels(SqliteConnection connection, SqliteTransaction tx, int teacherId,
        List<OfficialLevelCatalog.LevelDefinition> officialLevels)
    {
        foreach (OfficialLevelCatalog.LevelDefinition level in officialLevels)
        {
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.Transaction = tx;
                command.CommandText = @"INSERT INTO Niveau(nom, description, ordre, idEnseignant)
                    SELECT @name, @description, @order, @teacher
                    WHERE NOT EXISTS (SELECT 1 FROM Niveau n
                        WHERE n.idEnseignant = @teacher AND n.ordre = @order AND lower(trim(n.nom)) = lower(@name));";
                command.Parameters.AddWithValue("@name", level.name);
                command.Parameters.AddWithValue("@description", level.description);
                command.Parameters.AddWithValue("@order", level.order);
                command.Parameters.AddWithValue("@teacher", teacherId);
                command.ExecuteNonQuery();
            }
        }
    }

    private static void EnsureNiveau(SqliteConnection c, SqliteTransaction tx)
    {
        if (!TableExists(c, tx, "Niveau"))
        {
            Execute(c, tx, @"CREATE TABLE Niveau(idNiveau INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
                ordre INTEGER NOT NULL, idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));");
            return;
        }
        if (HasColumn(c, tx, "Niveau", "idEnseignant") && ColumnNotNull(c, tx, "Niveau", "idEnseignant") && HasForeignKey(c, tx, "Niveau", "idEnseignant", "Enseignant", "idEnseignant")) return;
        string ownerValue = HasColumn(c, tx, "Niveau", "idEnseignant") ? "src.idEnseignant" : "NULL";
        string validOwner = "EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + ownerValue + ")";
        BlockOrphanedRows(c, tx, "SELECT COUNT(*) FROM Niveau src WHERE NOT " + validOwner + ";", "level(s) in table Niveau have no valid teacher");
        string owner = ownerValue;
        Execute(c, tx, @"CREATE TABLE Niveau_new(idNiveau INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
            ordre INTEGER NOT NULL, idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));");
        Execute(c, tx, "INSERT INTO Niveau_new(idNiveau, nom, description, ordre, idEnseignant) SELECT src.idNiveau, src.nom, src.description, src.ordre, " + owner + " FROM Niveau src;");
        Execute(c, tx, "DROP TABLE Niveau;");
        Execute(c, tx, "ALTER TABLE Niveau_new RENAME TO Niveau;");
    }

    private static void EnsureEtudiant(SqliteConnection c, SqliteTransaction tx)
    {
        if (!TableExists(c, tx, "Etudiant"))
        {
            Execute(c, tx, @"CREATE TABLE Etudiant(idEtudiant INTEGER PRIMARY KEY AUTOINCREMENT, prenom TEXT NOT NULL, nom TEXT NOT NULL,
                courriel TEXT NOT NULL UNIQUE, dateCreation TEXT DEFAULT CURRENT_TIMESTAMP, motDePasseHash TEXT,
                idEnseignant INTEGER REFERENCES Enseignant(idEnseignant), idNiveau_Actuel INTEGER REFERENCES Niveau(idNiveau));");
            return;
        }
        bool rebuild = HasColumn(c, tx, "Etudiant", "idClasse") || !HasColumn(c, tx, "Etudiant", "idEnseignant") || !HasColumn(c, tx, "Etudiant", "idNiveau_Actuel") ||
            !HasForeignKey(c, tx, "Etudiant", "idEnseignant", "Enseignant", "idEnseignant") || !HasForeignKey(c, tx, "Etudiant", "idNiveau_Actuel", "Niveau", "idNiveau");
        if (!rebuild) return;
        // Etudiant.idEnseignant is nullable: a student without a valid teacher stays unassigned (NULL).
        string ownerValue;
        if (HasColumn(c, tx, "Etudiant", "idEnseignant") && TableExists(c, tx, "Classe") && HasColumn(c, tx, "Etudiant", "idClasse")) ownerValue = "COALESCE(e.idEnseignant, c.idEnseignant)";
        else if (HasColumn(c, tx, "Etudiant", "idEnseignant")) ownerValue = "e.idEnseignant";
        else if (HasColumn(c, tx, "Etudiant", "idClasse") && TableExists(c, tx, "Classe")) ownerValue = "c.idEnseignant";
        else ownerValue = "NULL";
        if (!TableExists(c, tx, "Classe")) ownerValue = HasColumn(c, tx, "Etudiant", "idEnseignant") ? "e.idEnseignant" : "NULL";
        string owner = "CASE WHEN EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + ownerValue + ") THEN " + ownerValue + " ELSE NULL END";
        string classJoin = TableExists(c, tx, "Classe") && HasColumn(c, tx, "Etudiant", "idClasse") ? "LEFT JOIN Classe c ON c.idClasse = e.idClasse" : "";
        string level = HasColumn(c, tx, "Etudiant", "idNiveau_Actuel") ? "CASE WHEN EXISTS(SELECT 1 FROM Niveau n WHERE n.idNiveau = e.idNiveau_Actuel AND n.idEnseignant = " + owner + ") THEN e.idNiveau_Actuel ELSE NULL END" : "NULL";
        string date = HasColumn(c, tx, "Etudiant", "dateCreation") ? "e.dateCreation" : "CURRENT_TIMESTAMP";
        string password = HasColumn(c, tx, "Etudiant", "motDePasseHash") ? "e.motDePasseHash" : "NULL";
        string validOwner = owner;
        Execute(c, tx, @"CREATE TABLE Etudiant_new(idEtudiant INTEGER PRIMARY KEY AUTOINCREMENT, prenom TEXT NOT NULL, nom TEXT NOT NULL,
            courriel TEXT NOT NULL UNIQUE, dateCreation TEXT DEFAULT CURRENT_TIMESTAMP, motDePasseHash TEXT,
            idEnseignant INTEGER REFERENCES Enseignant(idEnseignant), idNiveau_Actuel INTEGER REFERENCES Niveau(idNiveau));");
        Execute(c, tx, "INSERT INTO Etudiant_new(idEtudiant, prenom, nom, courriel, dateCreation, motDePasseHash, idEnseignant, idNiveau_Actuel) " +
            "SELECT e.idEtudiant, e.prenom, e.nom, e.courriel, " + date + ", " + password + ", " + validOwner + ", " + level + " FROM Etudiant e " + classJoin + ";");
        Execute(c, tx, "DROP TABLE Etudiant;");
        Execute(c, tx, "ALTER TABLE Etudiant_new RENAME TO Etudiant;");
    }

    private static void EnsureGlossaire(SqliteConnection c, SqliteTransaction tx)
    {
        if (!TableExists(c, tx, "Glossaire"))
        {
            Execute(c, tx, @"CREATE TABLE Glossaire(idGlossaire INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
                idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));");
            return;
        }
        if (HasColumn(c, tx, "Glossaire", "idEnseignant") && ColumnNotNull(c, tx, "Glossaire", "idEnseignant") && HasForeignKey(c, tx, "Glossaire", "idEnseignant", "Enseignant", "idEnseignant")) return;
        string ownerValue = HasColumn(c, tx, "Glossaire", "idEnseignant") ? "src.idEnseignant" : "NULL";
        string validOwner = "EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + ownerValue + ")";
        BlockOrphanedRows(c, tx, "SELECT COUNT(*) FROM Glossaire src WHERE NOT " + validOwner + ";", "glossary(ies) in table Glossaire have no valid teacher");
        string owner = ownerValue;
        Execute(c, tx, @"CREATE TABLE Glossaire_new(idGlossaire INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
            idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));");
        Execute(c, tx, "INSERT INTO Glossaire_new(idGlossaire, nom, description, idEnseignant) SELECT src.idGlossaire, src.nom, src.description, " + owner + " FROM Glossaire src;");
        Execute(c, tx, "DROP TABLE Glossaire;");
        Execute(c, tx, "ALTER TABLE Glossaire_new RENAME TO Glossaire;");
    }

    private static void CreateBaseTables(SqliteConnection c, SqliteTransaction tx)
    {
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS Questionnaire(idQuestionnaire INTEGER PRIMARY KEY AUTOINCREMENT, titre TEXT NOT NULL,
            description TEXT, idNiveau INTEGER NOT NULL REFERENCES Niveau(idNiveau));");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS Question(idQuestion INTEGER PRIMARY KEY AUTOINCREMENT, texte TEXT NOT NULL,
            ordre INTEGER NOT NULL, idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire),
            typeQuestion TEXT DEFAULT 'Principale');");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS QuestionnaireQuestion(idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire),
            idQuestion INTEGER NOT NULL REFERENCES Question(idQuestion), ordreAffichage INTEGER, obligatoire INTEGER DEFAULT 1,
            PRIMARY KEY(idQuestionnaire, idQuestion));");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS MotGlossaire(idMotGlossaire INTEGER PRIMARY KEY AUTOINCREMENT, mot TEXT NOT NULL,
            definition TEXT NOT NULL, idGlossaire INTEGER NOT NULL REFERENCES Glossaire(idGlossaire));");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS QuestionnaireGlossaire(idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire),
            idGlossaire INTEGER NOT NULL REFERENCES Glossaire(idGlossaire), PRIMARY KEY(idQuestionnaire, idGlossaire));");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS MotDeclencheur(idMotDeclencheur INTEGER PRIMARY KEY AUTOINCREMENT, mot TEXT NOT NULL,
            idDeclencheur INTEGER NOT NULL REFERENCES Declencheur(idDeclencheur));");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS Tentative(idTentative INTEGER PRIMARY KEY AUTOINCREMENT, idEtudiant INTEGER NOT NULL REFERENCES Etudiant(idEtudiant),
            idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire), dateTentative TEXT DEFAULT CURRENT_TIMESTAMP,
            dureeSecondes INTEGER DEFAULT 0, score REAL DEFAULT 0, videoPath TEXT, estRemise INTEGER DEFAULT 0);");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS ReponseTentative(idReponse INTEGER PRIMARY KEY AUTOINCREMENT, idTentative INTEGER NOT NULL REFERENCES Tentative(idTentative),
            idQuestion INTEGER NOT NULL REFERENCES Question(idQuestion), texteReponse TEXT, tempsDebut REAL, tempsFin REAL, videoPath TEXT);");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS CritereEvaluation(idCritere INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
            ponderation REAL DEFAULT 0, idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS Evaluation(idEvaluation INTEGER PRIMARY KEY AUTOINCREMENT, idTentative INTEGER NOT NULL REFERENCES Tentative(idTentative),
            idCritere INTEGER NOT NULL REFERENCES CritereEvaluation(idCritere), note REAL DEFAULT 0, commentaire TEXT);");
    }

    // ---------------- Orphaned legacy rows ----------------

    // A legacy rebuild never invents an owner and never drops rows: when rows reference a missing teacher,
    // level or questionnaire, the whole migration is blocked (the transaction is rolled back) and the problem is reported.
    private static void BlockOrphanedRows(SqliteConnection c, SqliteTransaction tx, string orphanCountSql, string problem)
    {
        long orphans = CountRows(c, tx, orphanCountSql);
        if (orphans == 0)
            return;
        throw new InvalidOperationException("[TenantSchema] Database migration blocked: " + orphans + " " + problem +
            ". The database was not modified. Fix or remove these rows manually, then restart the application.");
    }

    private static long CountRows(SqliteConnection c, SqliteTransaction tx, string sql)
    {
        using (SqliteCommand command = c.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = sql;
            return Convert.ToInt64(command.ExecuteScalar());
        }
    }

    private static void EnsureQuestionType(SqliteConnection c, SqliteTransaction tx)
    {
        if (!HasColumn(c, tx, "Question", "typeQuestion"))
            Execute(c, tx, "ALTER TABLE Question ADD COLUMN typeQuestion TEXT DEFAULT 'Principale';");

        Execute(c, tx, "UPDATE Question SET typeQuestion = 'Principale' WHERE typeQuestion IS NULL OR trim(typeQuestion) = '';");
        Execute(c, tx, "CREATE INDEX IF NOT EXISTS IX_Question_Questionnaire_Type ON Question(idQuestionnaire, typeQuestion, ordre);");
    }
    private static void EnsureDeclencheur(SqliteConnection c, SqliteTransaction tx)
    {
        if (!TableExists(c, tx, "Declencheur"))
        {
            Execute(c, tx, @"CREATE TABLE Declencheur(idDeclencheur INTEGER PRIMARY KEY AUTOINCREMENT, idQuestionSource INTEGER NOT NULL REFERENCES Question(idQuestion),
                idQuestionDestination INTEGER REFERENCES Question(idQuestion), motCle TEXT, points INTEGER DEFAULT 0);");
            return;
        }
        if (HasExpectedDeclencheurSchema(c, tx)) return;
        string keyword = HasColumn(c, tx, "Declencheur", "motCle") ? "COALESCE(d.motCle, '')" :
            (TableExists(c, tx, "MotDeclencheur") ? "COALESCE((SELECT group_concat(m.mot, ', ') FROM MotDeclencheur m WHERE m.idDeclencheur = d.idDeclencheur), '')" : "''");
        string points = HasColumn(c, tx, "Declencheur", "points") ? "COALESCE(d.points, 0)" : "0";
        string destination = HasColumn(c, tx, "Declencheur", "idQuestionDestination") ?
            "CASE WHEN EXISTS(SELECT 1 FROM Question q WHERE q.idQuestion = d.idQuestionDestination) THEN d.idQuestionDestination ELSE NULL END" : "NULL";
        Execute(c, tx, @"CREATE TABLE Declencheur_new(idDeclencheur INTEGER PRIMARY KEY AUTOINCREMENT, idQuestionSource INTEGER NOT NULL REFERENCES Question(idQuestion),
            idQuestionDestination INTEGER REFERENCES Question(idQuestion), motCle TEXT, points INTEGER DEFAULT 0);");
        Execute(c, tx, "INSERT INTO Declencheur_new(idDeclencheur, idQuestionSource, idQuestionDestination, motCle, points) " +
            "SELECT d.idDeclencheur, d.idQuestionSource, " + destination + ", " + keyword + ", " + points + " FROM Declencheur d " +
            "WHERE EXISTS(SELECT 1 FROM Question q WHERE q.idQuestion = d.idQuestionSource);");
        Execute(c, tx, "DROP TABLE Declencheur;");
        Execute(c, tx, "ALTER TABLE Declencheur_new RENAME TO Declencheur;");
    }

    private static bool HasExpectedDeclencheurSchema(SqliteConnection c, SqliteTransaction tx)
    {
        string[] names = { "idDeclencheur", "idQuestionSource", "idQuestionDestination", "motCle", "points" };
        string[] types = { "INTEGER", "INTEGER", "INTEGER", "TEXT", "INTEGER" };
        int[] notNull = { 0, 1, 0, 0, 0 };
        int[] primaryKey = { 1, 0, 0, 0, 0 };
        int index = 0;

        using (SqliteCommand command = c.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = "PRAGMA table_info(Declencheur);";
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (index >= names.Length ||
                        !string.Equals(reader.GetString(1), names[index], StringComparison.Ordinal) ||
                        !string.Equals(reader.GetString(2), types[index], StringComparison.OrdinalIgnoreCase) ||
                        Convert.ToInt32(reader.GetValue(3)) != notNull[index] ||
                        Convert.ToInt32(reader.GetValue(5)) != primaryKey[index])
                        return false;
                    if (index == 4 && !string.Equals(reader.IsDBNull(4) ? string.Empty : reader.GetString(4), "0", StringComparison.Ordinal))
                        return false;
                    index++;
                }
            }
        }
        if (index != names.Length)
            return false;

        bool hasAutoIncrement = false;
        using (SqliteCommand command = c.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = "SELECT sql FROM sqlite_master WHERE type='table' AND name='Declencheur';";
            object schema = command.ExecuteScalar();
            hasAutoIncrement = schema != null && schema != DBNull.Value &&
                Convert.ToString(schema).IndexOf("AUTOINCREMENT", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        if (!hasAutoIncrement)
            return false;

        bool hasSourceForeignKey = false;
        bool hasDestinationForeignKey = false;
        using (SqliteCommand command = c.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = "PRAGMA foreign_key_list(Declencheur);";
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    string table = reader.GetString(2);
                    string from = reader.GetString(3);
                    string to = reader.GetString(4);
                    if (table == "Question" && to == "idQuestion" && from == "idQuestionSource") hasSourceForeignKey = true;
                    if (table == "Question" && to == "idQuestion" && from == "idQuestionDestination") hasDestinationForeignKey = true;
                }
            }
        }
        return hasSourceForeignKey && hasDestinationForeignKey;
    }
    private static void EnsureEvaluationEtudiant(SqliteConnection c, SqliteTransaction tx)
    {
        if (!TableExists(c, tx, "EvaluationEtudiant"))
        {
            CreateEvaluationTable(c, tx, "EvaluationEtudiant");
            return;
        }
        if (HasColumn(c, tx, "EvaluationEtudiant", "idEnseignant") && ColumnNotNull(c, tx, "EvaluationEtudiant", "idEnseignant") &&
            HasForeignKey(c, tx, "EvaluationEtudiant", "idEnseignant", "Enseignant", "idEnseignant") &&
            HasForeignKey(c, tx, "EvaluationEtudiant", "idNiveau", "Niveau", "idNiveau") &&
            HasForeignKey(c, tx, "EvaluationEtudiant", "idQuestionnaire", "Questionnaire", "idQuestionnaire") &&
            HasForeignKey(c, tx, "EvaluationEtudiant", "idEtudiant", "Etudiant", "idEtudiant") &&
            HasColumn(c, tx, "EvaluationEtudiant", "idEtudiant") && HasColumn(c, tx, "EvaluationEtudiant", "gradingDetails")) return;
        bool hasOwner = HasColumn(c, tx, "EvaluationEtudiant", "idEnseignant");
        bool hasStudent = HasColumn(c, tx, "EvaluationEtudiant", "idEtudiant");
        bool hasDetails = HasColumn(c, tx, "EvaluationEtudiant", "gradingDetails");
        const string source = " FROM EvaluationEtudiant e LEFT JOIN Etudiant s ON lower(s.courriel) = lower(e.courrielEtudiant)";
        string ownerBase = hasOwner ? "COALESCE(e.idEnseignant, s.idEnseignant)" : "s.idEnseignant";
        string validOwner = "EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + ownerBase + ")";
        string validLevel = "EXISTS(SELECT 1 FROM Niveau n WHERE n.idNiveau = e.idNiveau)";
        string validQuiz = "EXISTS(SELECT 1 FROM Questionnaire q WHERE q.idQuestionnaire = e.idQuestionnaire)";
        BlockOrphanedRows(c, tx, "SELECT COUNT(*)" + source + " WHERE NOT " + validOwner + ";", "evaluation(s) in table EvaluationEtudiant have no valid teacher");
        BlockOrphanedRows(c, tx, "SELECT COUNT(*)" + source + " WHERE NOT " + validLevel + ";", "evaluation(s) in table EvaluationEtudiant have no valid level");
        BlockOrphanedRows(c, tx, "SELECT COUNT(*)" + source + " WHERE NOT " + validQuiz + ";", "evaluation(s) in table EvaluationEtudiant have no valid questionnaire");
        string owner = ownerBase;
        string student = hasStudent ? "CASE WHEN EXISTS(SELECT 1 FROM Etudiant x WHERE x.idEtudiant = e.idEtudiant) THEN e.idEtudiant ELSE s.idEtudiant END" : "s.idEtudiant";
        string level = "e.idNiveau";
        string quiz = "e.idQuestionnaire";
        string details = hasDetails ? "e.gradingDetails" : "NULL";
        Execute(c, tx, @"CREATE TABLE EvaluationEtudiant_new(idEvaluation INTEGER PRIMARY KEY AUTOINCREMENT, nomEtudiant TEXT NOT NULL, prenomEtudiant TEXT NOT NULL,
            courrielEtudiant TEXT, idNiveau INTEGER NOT NULL REFERENCES Niveau(idNiveau), idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire),
            cheminVideo TEXT NOT NULL, noteAjustee REAL DEFAULT 0, commentaireEnseignant TEXT, estCorrige INTEGER DEFAULT 0, dateSoumission TEXT,
            idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant), idEtudiant INTEGER REFERENCES Etudiant(idEtudiant), gradingDetails TEXT);");
        Execute(c, tx, "INSERT INTO EvaluationEtudiant_new(idEvaluation, nomEtudiant, prenomEtudiant, courrielEtudiant, idNiveau, idQuestionnaire, cheminVideo, noteAjustee, commentaireEnseignant, estCorrige, dateSoumission, idEnseignant, idEtudiant, gradingDetails) " +
            "SELECT e.idEvaluation, COALESCE(e.nomEtudiant, ''), COALESCE(e.prenomEtudiant, ''), e.courrielEtudiant, " + level + ", " + quiz + ", COALESCE(e.cheminVideo, ''), " +
            "COALESCE(e.noteAjustee, 0), e.commentaireEnseignant, COALESCE(e.estCorrige, 0), e.dateSoumission, " + owner + ", " + student + ", " + details +
            " FROM EvaluationEtudiant e LEFT JOIN Etudiant s ON lower(s.courriel) = lower(e.courrielEtudiant);");
        Execute(c, tx, "DROP TABLE EvaluationEtudiant;");
        Execute(c, tx, "ALTER TABLE EvaluationEtudiant_new RENAME TO EvaluationEtudiant;");
    }

    private static void CreateEvaluationTable(SqliteConnection c, SqliteTransaction tx, string name)
    {
        Execute(c, tx, "CREATE TABLE " + name + @"(idEvaluation INTEGER PRIMARY KEY AUTOINCREMENT, nomEtudiant TEXT NOT NULL, prenomEtudiant TEXT NOT NULL,
            courrielEtudiant TEXT, idNiveau INTEGER NOT NULL REFERENCES Niveau(idNiveau), idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire),
            cheminVideo TEXT NOT NULL, noteAjustee REAL DEFAULT 0, commentaireEnseignant TEXT, estCorrige INTEGER DEFAULT 0, dateSoumission TEXT,
            idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant), idEtudiant INTEGER REFERENCES Etudiant(idEtudiant), gradingDetails TEXT);");
    }

    private static void CreateSubmissionTriggerTable(SqliteConnection c, SqliteTransaction tx)
    {
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS TriggersDeclenchesEtudiant(idTrack INTEGER PRIMARY KEY AUTOINCREMENT,
            idEvaluation INTEGER NOT NULL REFERENCES EvaluationEtudiant(idEvaluation), idQuestion INTEGER NOT NULL REFERENCES Question(idQuestion),
            motCleDetecte TEXT NOT NULL, pointsGagnes INTEGER NOT NULL);");
    }

    // Renames a teacher's starter levels that still carry a legacy name (declared in the catalog)
    // and keeps the description of official levels in sync with the catalog.
    private static void MigrateLegacyStarterLevelNames(SqliteConnection connection, SqliteTransaction tx, int teacherId,
        List<OfficialLevelCatalog.LevelDefinition> officialLevels)
    {
        foreach (OfficialLevelCatalog.LevelDefinition level in officialLevels)
        {
            List<string> acceptedNames = new List<string> { level.name };
            foreach (string legacyName in level.legacyNames)
                if (!string.IsNullOrWhiteSpace(legacyName))
                    acceptedNames.Add(legacyName.Trim());

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.Transaction = tx;
                List<string> placeholders = new List<string>();
                for (int i = 0; i < acceptedNames.Count; i++)
                {
                    placeholders.Add("@accepted" + i);
                    command.Parameters.AddWithValue("@accepted" + i, acceptedNames[i].ToLowerInvariant());
                }

                command.CommandText = @"UPDATE Niveau SET nom = @name, description = @description
                    WHERE idEnseignant = @teacher AND ordre = @order
                      AND lower(trim(nom)) IN (" + string.Join(",", placeholders) + @")
                      AND (nom <> @name OR COALESCE(description, '') <> @description);";
                command.Parameters.AddWithValue("@name", level.name);
                command.Parameters.AddWithValue("@description", level.description);
                command.Parameters.AddWithValue("@teacher", teacherId);
                command.Parameters.AddWithValue("@order", level.order);
                command.ExecuteNonQuery();
            }
        }
    }

    private sealed class LegacyImportedLevel
    {
        public int Id;
        public int SourceLevelId;
    }

    // Older imports created "Imported level N" rows; their content is merged into the official level of the same order
    // (clamped to the orders defined in the catalog).
    private static void MigrateLegacyImportedLevels(SqliteConnection connection, SqliteTransaction tx, int teacherId,
        List<OfficialLevelCatalog.LevelDefinition> officialLevels)
    {
        List<LegacyImportedLevel> legacyLevels = new List<LegacyImportedLevel>();
        using (SqliteCommand find = connection.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = @"SELECT idNiveau,nom FROM Niveau
                WHERE idEnseignant=@teacher AND nom LIKE 'Imported level %'
                  AND description LIKE 'Automatically created because source level % was not present in this teacher workspace.'
                ORDER BY idNiveau;";
            find.Parameters.AddWithValue("@teacher", teacherId);
            using (SqliteDataReader reader = find.ExecuteReader())
            {
                while (reader.Read())
                {
                    string name = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                    const string prefix = "Imported level ";
                    int sourceLevelId;
                    if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                        int.TryParse(name.Substring(prefix.Length).Trim(), out sourceLevelId))
                    {
                        legacyLevels.Add(new LegacyImportedLevel { Id = reader.GetInt32(0), SourceLevelId = sourceLevelId });
                    }
                }
            }
        }

        if (legacyLevels.Count == 0)
            return;

        int lowestOrder = officialLevels[0].order;
        int highestOrder = officialLevels[officialLevels.Count - 1].order;
        foreach (LegacyImportedLevel legacy in legacyLevels)
        {
            int order = Math.Max(lowestOrder, Math.Min(highestOrder, legacy.SourceLevelId));
            OfficialLevelCatalog.LevelDefinition target = officialLevels.Find(level => level.order == order);
            if (target == null)
                continue;

            int targetLevelId = FindTeacherLevelId(connection, tx, teacherId, target);
            if (targetLevelId > 0 && targetLevelId != legacy.Id)
                MergeLevelInto(connection, tx, teacherId, legacy.Id, targetLevelId);
        }
    }

    // A legacy "Level 4 / Expert" row (order 4) is merged into the highest official level of the catalog.
    private static void MigrateLegacyLevelFourToHighest(SqliteConnection connection, SqliteTransaction tx, int teacherId,
        List<OfficialLevelCatalog.LevelDefinition> officialLevels)
    {
        List<int> legacyLevelIds = new List<int>();
        using (SqliteCommand find = connection.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = @"SELECT idNiveau FROM Niveau
                WHERE idEnseignant=@teacher AND nom='Level 4' AND description='Expert' AND ordre=4;";
            find.Parameters.AddWithValue("@teacher", teacherId);
            using (SqliteDataReader reader = find.ExecuteReader())
                while (reader.Read())
                    legacyLevelIds.Add(reader.GetInt32(0));
        }

        if (legacyLevelIds.Count == 0)
            return;

        OfficialLevelCatalog.LevelDefinition highest = officialLevels[officialLevels.Count - 1];
        int targetLevelId = FindTeacherLevelId(connection, tx, teacherId, highest);
        if (targetLevelId <= 0)
            return;

        foreach (int levelId in legacyLevelIds)
            if (levelId != targetLevelId)
                MergeLevelInto(connection, tx, teacherId, levelId, targetLevelId);
    }

    private static int FindTeacherLevelId(SqliteConnection connection, SqliteTransaction tx, int teacherId,
        OfficialLevelCatalog.LevelDefinition level)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = @"SELECT idNiveau FROM Niveau
                WHERE idEnseignant=@teacher AND ordre=@order AND lower(trim(nom))=lower(@name)
                ORDER BY idNiveau LIMIT 1;";
            command.Parameters.AddWithValue("@teacher", teacherId);
            command.Parameters.AddWithValue("@order", level.order);
            command.Parameters.AddWithValue("@name", level.name);
            object value = command.ExecuteScalar();
            return value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value);
        }
    }

    // Moves the questionnaires, submissions and students of a legacy level to its official level,
    // then removes the legacy level once nothing references it anymore.
    private static void MergeLevelInto(SqliteConnection connection, SqliteTransaction tx, int teacherId, int sourceLevelId, int targetLevelId)
    {
        string[] statements =
        {
            "UPDATE Questionnaire SET idNiveau=@target WHERE idNiveau=@source;",
            "UPDATE EvaluationEtudiant SET idNiveau=@target WHERE idNiveau=@source AND idEnseignant=@teacher;",
            "UPDATE Etudiant SET idNiveau_Actuel=@target WHERE idNiveau_Actuel=@source AND idEnseignant=@teacher;",
            @"DELETE FROM Niveau WHERE idNiveau=@source AND idEnseignant=@teacher
                AND NOT EXISTS (SELECT 1 FROM Questionnaire WHERE idNiveau=@source)
                AND NOT EXISTS (SELECT 1 FROM EvaluationEtudiant WHERE idNiveau=@source)
                AND NOT EXISTS (SELECT 1 FROM Etudiant WHERE idNiveau_Actuel=@source);"
        };

        foreach (string sql in statements)
        {
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.Transaction = tx;
                command.CommandText = sql;
                command.Parameters.AddWithValue("@target", targetLevelId);
                command.Parameters.AddWithValue("@source", sourceLevelId);
                command.Parameters.AddWithValue("@teacher", teacherId);
                command.ExecuteNonQuery();
            }
        }
    }

    private static bool HasForeignKey(SqliteConnection c, SqliteTransaction tx, string table, string fromColumn, string targetTable, string targetColumn)
    {
        using (SqliteCommand command = c.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = "PRAGMA foreign_key_list(" + table + ");";
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(2), targetTable, StringComparison.Ordinal) &&
                        string.Equals(reader.GetString(3), fromColumn, StringComparison.Ordinal) &&
                        string.Equals(reader.GetString(4), targetColumn, StringComparison.Ordinal))
                        return true;
                }
            }
        }
        return false;
    }
    private static bool TableExists(SqliteConnection c, SqliteTransaction tx, string table)
    {
        using (SqliteCommand cmd = c.CreateCommand()) { cmd.Transaction = tx; cmd.CommandText = "SELECT 1 FROM sqlite_master WHERE type='table' AND name=@name;"; cmd.Parameters.AddWithValue("@name", table); return cmd.ExecuteScalar() != null; }
    }
    private static bool HasColumn(SqliteConnection c, SqliteTransaction tx, string table, string column)
    {
        using (SqliteCommand cmd = c.CreateCommand()) { cmd.Transaction = tx; cmd.CommandText = "PRAGMA table_info(" + table + ");"; using (SqliteDataReader r = cmd.ExecuteReader()) while (r.Read()) if (string.Equals(r.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return true; }
        return false;
    }
    private static bool ColumnNotNull(SqliteConnection c, SqliteTransaction tx, string table, string column)
    {
        using (SqliteCommand cmd = c.CreateCommand()) { cmd.Transaction = tx; cmd.CommandText = "PRAGMA table_info(" + table + ");"; using (SqliteDataReader r = cmd.ExecuteReader()) while (r.Read()) if (string.Equals(r.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return Convert.ToInt32(r.GetValue(3)) == 1; }
        return false;
    }
    private static void Execute(SqliteConnection c, SqliteTransaction tx, string sql)
    {
        using (SqliteCommand cmd = c.CreateCommand()) { cmd.Transaction = tx; cmd.CommandText = sql; cmd.ExecuteNonQuery(); }
    }
    private static void LogForeignKeyIssues(SqliteConnection c, SqliteTransaction tx)
    {
        int count = 0;
        using (SqliteCommand command = c.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = "PRAGMA foreign_key_check;";
            using (SqliteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    string table = reader.GetString(0);
                    bool blocking = !NonBlockingForeignKeyTables.Contains(table);
                    if (blocking)
                        count++;
                    string rowId = reader.IsDBNull(1) ? "NULL" : Convert.ToString(reader.GetValue(1));
                    Debug.LogError("[Database] Foreign-key violation" + (blocking ? "" : " (student attempt data, not blocking)") +
                        ": table=" + table + ", rowid=" + rowId + ", parent=" + reader.GetString(2) + ", constraint=" + reader.GetInt32(3) + ".");
                }
            }
        }

        if (count > 0)
            throw new InvalidOperationException("Schema migration found " + count + " foreign-key violation(s); see the preceding table and row details.");
    }
}

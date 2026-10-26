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
    private const int SystemTeacherId = 0;
    private static readonly string ConnectionString = "Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");

    public static void Initialize(SqliteConnection connection)
    {
        using (SqliteTransaction tx = connection.BeginTransaction())
        {
            Execute(connection, tx, "PRAGMA defer_foreign_keys = ON;");
            Execute(connection, tx, @"CREATE TABLE IF NOT EXISTS Enseignant (
                idEnseignant INTEGER PRIMARY KEY AUTOINCREMENT, prenom TEXT NOT NULL, nom TEXT NOT NULL,
                courriel TEXT NOT NULL UNIQUE, motDePasseHash TEXT, dateCreation TEXT DEFAULT CURRENT_TIMESTAMP);");
            Execute(connection, tx, @"INSERT OR IGNORE INTO Enseignant(idEnseignant, prenom, nom, courriel, motDePasseHash)
                VALUES (0, 'System', 'Archive', 'system-archive@intervyou.invalid', NULL);");

            EnsureNiveau(connection, tx);
            EnsureEtudiant(connection, tx);
            EnsureGlossaire(connection, tx);
            CreateBaseTables(connection, tx);
            EnsureArchivePlaceholders(connection, tx);
            EnsureDeclencheur(connection, tx);
            EnsureEvaluationEtudiant(connection, tx);
            CreateSubmissionTriggerTable(connection, tx);
            SeedTemplateData(connection, tx);

            Execute(connection, tx, "DROP TABLE IF EXISTS Activite;");
            Execute(connection, tx, "DROP TABLE IF EXISTS Classe;");
            Execute(connection, tx, "UPDATE Enseignant SET motDePasseHash = NULL WHERE courriel = 'parfait@test.com' AND motDePasseHash = '1234';");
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

                using (SqliteTransaction tx = connection.BeginTransaction())
                {
                    Execute(connection, tx, "PRAGMA defer_foreign_keys = ON;");

                    stage = "migrating legacy starter level names";
                    MigrateLegacyStarterLevelNames(connection, tx, teacherId);

                    stage = "provisioning starter levels";
                    ExecuteTeacherWorkspaceSeed(connection, tx, @"INSERT INTO Niveau(nom, description, ordre, idEnseignant)
                        SELECT t.nom, t.description, t.ordre, @teacher FROM Niveau t
                        WHERE t.idEnseignant = 0 AND t.idNiveau < 0 AND t.ordre BETWEEN 1 AND 3
                        AND NOT EXISTS (SELECT 1 FROM Niveau n WHERE n.idEnseignant = @teacher AND n.nom = t.nom AND n.ordre = t.ordre);", teacherId);

                    stage = "merging legacy imported levels into official proficiency levels";
                    MigrateLegacyImportedLevels(connection, tx, teacherId);

                    stage = "merging legacy fourth-level data into Advanced ESL";
                    MigrateLegacyLevelFourToAdvanced(connection, tx, teacherId);

                    stage = "provisioning starter questionnaires";
                    ExecuteTeacherWorkspaceSeed(connection, tx, @"INSERT INTO Questionnaire(titre, description, idNiveau)
                        SELECT q.titre, q.description, mine.idNiveau
                        FROM Questionnaire q JOIN Niveau template ON template.idNiveau = q.idNiveau AND template.idEnseignant = 0 AND template.idNiveau < 0 AND template.ordre BETWEEN 1 AND 3
                        JOIN Niveau mine ON mine.idEnseignant = @teacher AND mine.nom = template.nom AND mine.ordre = template.ordre
                        WHERE NOT EXISTS (SELECT 1 FROM Questionnaire existing WHERE existing.idNiveau = mine.idNiveau AND existing.titre = q.titre);", teacherId);

                    stage = "provisioning starter questions";
                    ExecuteTeacherWorkspaceSeed(connection, tx, @"INSERT INTO Question(texte, ordre, idQuestionnaire)
                        SELECT source.texte, source.ordre, targetQuiz.idQuestionnaire
                        FROM Question source
                        JOIN Questionnaire sourceQuiz ON sourceQuiz.idQuestionnaire = source.idQuestionnaire
                        JOIN Niveau template ON template.idNiveau = sourceQuiz.idNiveau AND template.idEnseignant = 0 AND template.idNiveau < 0 AND template.ordre BETWEEN 1 AND 3
                        JOIN Niveau mine ON mine.idEnseignant = @teacher AND mine.nom = template.nom AND mine.ordre = template.ordre
                        JOIN Questionnaire targetQuiz ON targetQuiz.idNiveau = mine.idNiveau AND targetQuiz.titre = sourceQuiz.titre
                        WHERE NOT EXISTS (SELECT 1 FROM Question existing WHERE existing.idQuestionnaire = targetQuiz.idQuestionnaire AND existing.texte = source.texte AND existing.ordre = source.ordre);", teacherId);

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

    private static void ExecuteTeacherWorkspaceSeed(SqliteConnection connection, SqliteTransaction tx, string sql, int teacherId)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = sql;
            command.Parameters.AddWithValue("@teacher", teacherId);
            command.ExecuteNonQuery();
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
        string ownerValue = HasColumn(c, tx, "Niveau", "idEnseignant") ? "COALESCE(idEnseignant, 0)" : "0";
        string owner = "CASE WHEN EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + ownerValue + ") THEN " + ownerValue + " ELSE 0 END";
        Execute(c, tx, @"CREATE TABLE Niveau_new(idNiveau INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
            ordre INTEGER NOT NULL, idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));");
        Execute(c, tx, "INSERT INTO Niveau_new(idNiveau, nom, description, ordre, idEnseignant) SELECT idNiveau, nom, description, ordre, " + owner + " FROM Niveau;");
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
        string ownerValue;
        if (HasColumn(c, tx, "Etudiant", "idEnseignant") && TableExists(c, tx, "Classe") && HasColumn(c, tx, "Etudiant", "idClasse")) ownerValue = "COALESCE(e.idEnseignant, c.idEnseignant, 0)";
        else if (HasColumn(c, tx, "Etudiant", "idEnseignant")) ownerValue = "COALESCE(e.idEnseignant, 0)";
        else if (HasColumn(c, tx, "Etudiant", "idClasse") && TableExists(c, tx, "Classe")) ownerValue = "COALESCE(c.idEnseignant, 0)";
        else ownerValue = "0";
        if (!TableExists(c, tx, "Classe")) ownerValue = HasColumn(c, tx, "Etudiant", "idEnseignant") ? "COALESCE(e.idEnseignant, 0)" : "0";
        string owner = "CASE WHEN EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + ownerValue + ") THEN " + ownerValue + " ELSE 0 END";
        string classJoin = TableExists(c, tx, "Classe") && HasColumn(c, tx, "Etudiant", "idClasse") ? "LEFT JOIN Classe c ON c.idClasse = e.idClasse" : "";
        string level = HasColumn(c, tx, "Etudiant", "idNiveau_Actuel") ? "CASE WHEN EXISTS(SELECT 1 FROM Niveau n WHERE n.idNiveau = e.idNiveau_Actuel AND n.idEnseignant = " + owner + ") THEN e.idNiveau_Actuel ELSE NULL END" : "NULL";
        string date = HasColumn(c, tx, "Etudiant", "dateCreation") ? "e.dateCreation" : "CURRENT_TIMESTAMP";
        string password = HasColumn(c, tx, "Etudiant", "motDePasseHash") ? "e.motDePasseHash" : "NULL";
        string validOwner = "CASE WHEN EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + owner + ") THEN " + owner + " ELSE 0 END";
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
        string ownerValue = HasColumn(c, tx, "Glossaire", "idEnseignant") ? "COALESCE(idEnseignant, 0)" : "0";
        string owner = "CASE WHEN EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + ownerValue + ") THEN " + ownerValue + " ELSE 0 END";
        Execute(c, tx, @"CREATE TABLE Glossaire_new(idGlossaire INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
            idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));");
        Execute(c, tx, "INSERT INTO Glossaire_new(idGlossaire, nom, description, idEnseignant) SELECT idGlossaire, nom, description, " + owner + " FROM Glossaire;");
        Execute(c, tx, "DROP TABLE Glossaire;");
        Execute(c, tx, "ALTER TABLE Glossaire_new RENAME TO Glossaire;");
    }

    private static void CreateBaseTables(SqliteConnection c, SqliteTransaction tx)
    {
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS Questionnaire(idQuestionnaire INTEGER PRIMARY KEY AUTOINCREMENT, titre TEXT NOT NULL,
            description TEXT, idNiveau INTEGER NOT NULL REFERENCES Niveau(idNiveau));");
        Execute(c, tx, @"CREATE TABLE IF NOT EXISTS Question(idQuestion INTEGER PRIMARY KEY AUTOINCREMENT, texte TEXT NOT NULL,
            ordre INTEGER NOT NULL, idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire));");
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

    private static void EnsureArchivePlaceholders(SqliteConnection c, SqliteTransaction tx)
    {
        Execute(c, tx, "INSERT OR IGNORE INTO Niveau(idNiveau, nom, description, ordre, idEnseignant) VALUES(0, 'Legacy archive', 'Unassigned historical data', 0, 0);");
        Execute(c, tx, "INSERT OR IGNORE INTO Questionnaire(idQuestionnaire, titre, description, idNiveau) VALUES(0, 'Legacy archive', 'Unassigned historical data', 0);");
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
        string ownerBase = hasOwner ? "COALESCE(e.idEnseignant, s.idEnseignant, 0)" : "COALESCE(s.idEnseignant, 0)";
        string owner = "CASE WHEN EXISTS(SELECT 1 FROM Enseignant t WHERE t.idEnseignant = " + ownerBase + ") THEN " + ownerBase + " ELSE 0 END";
        string student = hasStudent ? "CASE WHEN EXISTS(SELECT 1 FROM Etudiant x WHERE x.idEtudiant = e.idEtudiant) THEN e.idEtudiant ELSE s.idEtudiant END" : "s.idEtudiant";
        string level = "CASE WHEN EXISTS(SELECT 1 FROM Niveau n WHERE n.idNiveau = e.idNiveau) THEN e.idNiveau ELSE 0 END";
        string quiz = "CASE WHEN EXISTS(SELECT 1 FROM Questionnaire q WHERE q.idQuestionnaire = e.idQuestionnaire) THEN e.idQuestionnaire ELSE 0 END";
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

    private static void MigrateLegacyStarterLevelNames(SqliteConnection connection, SqliteTransaction tx, int teacherId)
    {
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = @"UPDATE Niveau
                SET nom = CASE ordre
                        WHEN 1 THEN 'Beginner ESL'
                        WHEN 2 THEN 'Intermediate ESL'
                        WHEN 3 THEN 'Advanced ESL'
                    END,
                    description = CASE ordre
                        WHEN 1 THEN 'College ESL proficiency level for beginner learners.'
                        WHEN 2 THEN 'College ESL proficiency level for intermediate learners.'
                        WHEN 3 THEN 'College ESL proficiency level for advanced learners.'
                    END
                WHERE idEnseignant = @teacher AND (
                    (nom = 'Level 1' AND description = 'Beginner' AND ordre = 1) OR
                    (nom = 'Level 2' AND description = 'Intermediate' AND ordre = 2) OR
                    (nom = 'Level 3' AND description = 'Advanced' AND ordre = 3));";
            command.Parameters.AddWithValue("@teacher", teacherId);
            command.ExecuteNonQuery();
        }
    }

    private sealed class LegacyImportedLevel
    {
        public int Id;
        public int SourceLevelId;
    }

    private static void MigrateLegacyImportedLevels(SqliteConnection connection, SqliteTransaction tx, int teacherId)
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
                        legacyLevels.Add(new LegacyImportedLevel
                        {
                            Id = reader.GetInt32(0),
                            SourceLevelId = sourceLevelId
                        });
                    }
                }
            }
        }

        foreach (LegacyImportedLevel legacy in legacyLevels)
        {
            int order = Math.Max(1, Math.Min(3, legacy.SourceLevelId));
            int targetLevelId;
            using (SqliteCommand findTarget = connection.CreateCommand())
            {
                findTarget.Transaction = tx;
                findTarget.CommandText = @"SELECT idNiveau FROM Niveau
                    WHERE idEnseignant=@teacher AND ordre=@order AND nom=@name
                    ORDER BY idNiveau LIMIT 1;";
                findTarget.Parameters.AddWithValue("@teacher", teacherId);
                findTarget.Parameters.AddWithValue("@order", order);
                findTarget.Parameters.AddWithValue("@name", OfficialLevelName(order));
                object value = findTarget.ExecuteScalar();
                if (value == null || value == DBNull.Value)
                    continue;
                targetLevelId = Convert.ToInt32(value);
            }

            using (SqliteCommand moveQuestionnaires = connection.CreateCommand())
            {
                moveQuestionnaires.Transaction = tx;
                moveQuestionnaires.CommandText = "UPDATE Questionnaire SET idNiveau=@target WHERE idNiveau=@source;";
                moveQuestionnaires.Parameters.AddWithValue("@target", targetLevelId);
                moveQuestionnaires.Parameters.AddWithValue("@source", legacy.Id);
                moveQuestionnaires.ExecuteNonQuery();
            }

            using (SqliteCommand moveEvaluations = connection.CreateCommand())
            {
                moveEvaluations.Transaction = tx;
                moveEvaluations.CommandText = @"UPDATE EvaluationEtudiant SET idNiveau=@target
                    WHERE idNiveau=@source AND idEnseignant=@teacher;";
                moveEvaluations.Parameters.AddWithValue("@target", targetLevelId);
                moveEvaluations.Parameters.AddWithValue("@source", legacy.Id);
                moveEvaluations.Parameters.AddWithValue("@teacher", teacherId);
                moveEvaluations.ExecuteNonQuery();
            }

            using (SqliteCommand moveStudents = connection.CreateCommand())
            {
                moveStudents.Transaction = tx;
                moveStudents.CommandText = @"UPDATE Etudiant SET idNiveau_Actuel=@target
                    WHERE idNiveau_Actuel=@source AND idEnseignant=@teacher;";
                moveStudents.Parameters.AddWithValue("@target", targetLevelId);
                moveStudents.Parameters.AddWithValue("@source", legacy.Id);
                moveStudents.Parameters.AddWithValue("@teacher", teacherId);
                moveStudents.ExecuteNonQuery();
            }

            using (SqliteCommand removeLegacyLevel = connection.CreateCommand())
            {
                removeLegacyLevel.Transaction = tx;
                removeLegacyLevel.CommandText = @"DELETE FROM Niveau
                    WHERE idNiveau=@source AND idEnseignant=@teacher
                      AND NOT EXISTS (SELECT 1 FROM Questionnaire WHERE idNiveau=@source)
                      AND NOT EXISTS (SELECT 1 FROM EvaluationEtudiant WHERE idNiveau=@source)
                      AND NOT EXISTS (SELECT 1 FROM Etudiant WHERE idNiveau_Actuel=@source);";
                removeLegacyLevel.Parameters.AddWithValue("@source", legacy.Id);
                removeLegacyLevel.Parameters.AddWithValue("@teacher", teacherId);
                removeLegacyLevel.ExecuteNonQuery();
            }
        }
    }

    private static void MigrateLegacyLevelFourToAdvanced(SqliteConnection connection, SqliteTransaction tx, int teacherId)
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

        foreach (int levelId in legacyLevelIds)
        {
            int advancedLevelId;
            using (SqliteCommand findAdvanced = connection.CreateCommand())
            {
                findAdvanced.Transaction = tx;
                findAdvanced.CommandText = @"SELECT idNiveau FROM Niveau
                    WHERE idEnseignant=@teacher AND ordre=3 AND nom='Advanced ESL'
                    ORDER BY idNiveau LIMIT 1;";
                findAdvanced.Parameters.AddWithValue("@teacher", teacherId);
                object value = findAdvanced.ExecuteScalar();
                if (value == null || value == DBNull.Value)
                    continue;
                advancedLevelId = Convert.ToInt32(value);
            }

            using (SqliteCommand moveQuestionnaires = connection.CreateCommand())
            {
                moveQuestionnaires.Transaction = tx;
                moveQuestionnaires.CommandText = "UPDATE Questionnaire SET idNiveau=@target WHERE idNiveau=@source;";
                moveQuestionnaires.Parameters.AddWithValue("@target", advancedLevelId);
                moveQuestionnaires.Parameters.AddWithValue("@source", levelId);
                moveQuestionnaires.ExecuteNonQuery();
            }

            using (SqliteCommand moveEvaluations = connection.CreateCommand())
            {
                moveEvaluations.Transaction = tx;
                moveEvaluations.CommandText = @"UPDATE EvaluationEtudiant SET idNiveau=@target
                    WHERE idNiveau=@source AND idEnseignant=@teacher;";
                moveEvaluations.Parameters.AddWithValue("@target", advancedLevelId);
                moveEvaluations.Parameters.AddWithValue("@source", levelId);
                moveEvaluations.Parameters.AddWithValue("@teacher", teacherId);
                moveEvaluations.ExecuteNonQuery();
            }

            using (SqliteCommand moveStudents = connection.CreateCommand())
            {
                moveStudents.Transaction = tx;
                moveStudents.CommandText = @"UPDATE Etudiant SET idNiveau_Actuel=@target
                    WHERE idNiveau_Actuel=@source AND idEnseignant=@teacher;";
                moveStudents.Parameters.AddWithValue("@target", advancedLevelId);
                moveStudents.Parameters.AddWithValue("@source", levelId);
                moveStudents.Parameters.AddWithValue("@teacher", teacherId);
                moveStudents.ExecuteNonQuery();
            }

            using (SqliteCommand removeLevel = connection.CreateCommand())
            {
                removeLevel.Transaction = tx;
                removeLevel.CommandText = @"DELETE FROM Niveau WHERE idNiveau=@source AND idEnseignant=@teacher
                    AND NOT EXISTS (SELECT 1 FROM Questionnaire WHERE idNiveau=@source)
                    AND NOT EXISTS (SELECT 1 FROM EvaluationEtudiant WHERE idNiveau=@source)
                    AND NOT EXISTS (SELECT 1 FROM Etudiant WHERE idNiveau_Actuel=@source);";
                removeLevel.Parameters.AddWithValue("@source", levelId);
                removeLevel.Parameters.AddWithValue("@teacher", teacherId);
                removeLevel.ExecuteNonQuery();
            }
        }
    }

    private static string OfficialLevelName(int order)
    {
        switch (order)
        {
            case 1: return "Beginner ESL";
            case 2: return "Intermediate ESL";
            default: return "Advanced ESL";
        }
    }

    private static void SeedTemplateData(SqliteConnection c, SqliteTransaction tx)
    {
        SeedLevel(c, tx, -1, "Beginner ESL", "College ESL proficiency level for beginner learners.", 1);
        SeedLevel(c, tx, -2, "Intermediate ESL", "College ESL proficiency level for intermediate learners.", 2);
        SeedLevel(c, tx, -3, "Advanced ESL", "College ESL proficiency level for advanced learners.", 3);
        SeedQuestionnaire(c, tx, -101, "General Interview", "Basic interview questions", -1);
        SeedQuestionnaire(c, tx, -102, "Communication Skills", "Communication questions", -1);
        SeedQuestionnaire(c, tx, -103, "Technical Interview", "Technical questions", -2);
        SeedQuestionnaire(c, tx, -104, "Problem Solving", "Problem solving questions", -2);
        SeedQuestionnaire(c, tx, -105, "Leadership", "Leadership interview", -3);
        SeedQuestion(c, tx, "Tell me about yourself.", 1, -101);
        SeedQuestion(c, tx, "What are your strengths?", 2, -101);
        SeedQuestion(c, tx, "Why do you want this job?", 3, -101);
        SeedQuestion(c, tx, "Describe a difficult situation.", 1, -102);
        SeedQuestion(c, tx, "How did you solve it?", 2, -102);
        SeedQuestion(c, tx, "What is polymorphism?", 1, -103);
        SeedQuestion(c, tx, "Explain encapsulation.", 2, -103);
    }

    private static void SeedLevel(SqliteConnection c, SqliteTransaction tx, int id, string name, string description, int order)
    {
        using (SqliteCommand cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT OR IGNORE INTO Niveau(idNiveau,nom,description,ordre,idEnseignant) VALUES(@id,@name,@description,@order,0);";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@description", description);
            cmd.Parameters.AddWithValue("@order", order);
            cmd.ExecuteNonQuery();

            cmd.CommandText = @"UPDATE Niveau SET nom=@name, description=@description, ordre=@order
                WHERE idNiveau=@id AND idEnseignant=0;";
            cmd.ExecuteNonQuery();
        }
    }

    private static void SeedQuestionnaire(SqliteConnection c, SqliteTransaction tx, int id, string title, string description, int levelId)
    {
        using (SqliteCommand cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT OR IGNORE INTO Questionnaire(idQuestionnaire,titre,description,idNiveau) VALUES(@id,@title,@description,@level);";
            cmd.Parameters.AddWithValue("@id", id); cmd.Parameters.AddWithValue("@title", title); cmd.Parameters.AddWithValue("@description", description); cmd.Parameters.AddWithValue("@level", levelId); cmd.ExecuteNonQuery();
        }
    }

    private static void SeedQuestion(SqliteConnection c, SqliteTransaction tx, string text, int order, int questionnaireId)
    {
        using (SqliteCommand cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"INSERT INTO Question(texte, ordre, idQuestionnaire)
                SELECT @text, @order, q.idQuestionnaire FROM Questionnaire q WHERE q.idQuestionnaire=@quiz
                AND NOT EXISTS(SELECT 1 FROM Question x WHERE x.idQuestionnaire=q.idQuestionnaire AND x.ordre=@order AND x.texte=@text);";
            cmd.Parameters.AddWithValue("@text", text); cmd.Parameters.AddWithValue("@order", order); cmd.Parameters.AddWithValue("@quiz", questionnaireId); cmd.ExecuteNonQuery();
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
                    count++;
                    string rowId = reader.IsDBNull(1) ? "NULL" : Convert.ToString(reader.GetValue(1));
                    Debug.LogError("[Database] Foreign-key violation: table=" + reader.GetString(0) +
                        ", rowid=" + rowId + ", parent=" + reader.GetString(2) + ", constraint=" + reader.GetInt32(3) + ".");
                }
            }
        }

        if (count > 0)
            throw new InvalidOperationException("Schema migration found " + count + " foreign-key violation(s); see the preceding table and row details.");
    }
}

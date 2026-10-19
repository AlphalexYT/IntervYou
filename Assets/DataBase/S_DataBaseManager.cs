using Microsoft.Data.Sqlite;
using System.IO;
using Unity.VisualScripting;
using UnityEditor.MemoryProfiler;
using UnityEngine;

public class DatabaseManager : MonoBehaviour
{
    void Start()
    {
        CreateDatabase();

        Debug.Log("Base de données initialisée");
    }
    private string connectionString;

    private void CreateDatabase()
    {
        string dbPath = Path.Combine(
            Application.persistentDataPath,
            "InterviewSimulator.db"
        );

        Debug.Log("DB Manager : " + dbPath);

        connectionString = $"Data Source={dbPath}";

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();

            InitializeDatabase(connection);

            connection.Close();
        }
    }

    private void InitializeDatabase(SqliteConnection connection)
    {
         CreateTableEnseignant(connection);
         CreateTableClasse(connection);
         CreateTableEtudiant(connection);

         CreateTableActivite(connection);
         CreateTableNiveau(connection);

         CreateTableQuestionnaire(connection);
         CreateTableQuestion(connection);
         CreateTableQuestionnaireQuestion(connection);

         CreateTableGlossaire(connection);
         CreateTableMotGlossaire(connection);
         CreateTableQuestionnaireGlossaire(connection);

        CreateTableDeclencheur(connection);
        CreateTableMotDeclencheur(connection);

        CreateTableTentative(connection);
        CreateTableReponseTentative(connection);

        CreateTableCritereEvaluation(connection);
        CreateTableEvaluation(connection);

        SeedEnseignant(connection);
        SeedNiveaux(connection);
        SeedQuestionnaires(connection);
        SeedQuestions(connection);
        SeedDeclencheurs(connection);
    }
    private void CreateTableEnseignant(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS Enseignant (
            idEnseignant INTEGER PRIMARY KEY AUTOINCREMENT,
            prenom TEXT NOT NULL,
            nom TEXT NOT NULL,
            courriel TEXT NOT NULL UNIQUE,
            motDePasseHash TEXT,
            dateCreation TEXT DEFAULT CURRENT_TIMESTAMP
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Enseignant créée");
    }
    private void CreateTableClasse(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS Classe (
            idClasse INTEGER PRIMARY KEY AUTOINCREMENT,
            nomClasse TEXT NOT NULL,
            session TEXT,
            idEnseignant INTEGER NOT NULL,

            FOREIGN KEY (idEnseignant)
                REFERENCES Enseignant(idEnseignant)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Classe créée");
    }

    private void CreateEvaluationEtudiant(SqliteConnection connection)
    {
        string sql = @"
        
         CREATE TABLE IF NOT EXISTS EvaluationEtudiant (
        idEvaluation INTEGER PRIMARY KEY AUTOINCREMENT,
        nomEtudiant TEXT NOT NULL,
        prenomEtudiant TEXT NOT NULL,
        courrielEtudiant TEXT,
        idNiveau INTEGER NOT NULL,
        idQuestionnaire INTEGER NOT NULL,
        cheminVideo TEXT NOT NULL,
        noteAjustee REAL DEFAULT 0,
        commentaireEnseignant TEXT,
        estCorrige INTEGER DEFAULT 0, 
        dateSoumission TEXT
          );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table EvaluationEtudiant créée");
    }

    private void CreateTriggersDeclenchesEtudiant(SqliteConnection connection)
    {
        string sql = @"
        
          CREATE TABLE IF NOT EXISTS TriggersDeclenchesEtudiant (
        idTrack INTEGER PRIMARY KEY AUTOINCREMENT,
        idEvaluation INTEGER NOT NULL,
        idQuestion INTEGER NOT NULL,
        motCleDetecte TEXT NOT NULL,
        pointsGagnes INTEGER NOT NULL,
        FOREIGN KEY(idEvaluation) REFERENCES EvaluationEtudiant(idEvaluation)
       );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table EvaluationEtudiant créée");
    }

    private void CreateTableEtudiant(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS Etudiant (
            idEtudiant INTEGER PRIMARY KEY AUTOINCREMENT,
            prenom TEXT NOT NULL,
            nom TEXT NOT NULL,
            courriel TEXT NOT NULL UNIQUE,
            dateCreation TEXT DEFAULT CURRENT_TIMESTAMP,
            motDePasseHash TEXT,
            idClasse INTEGER NOT NULL,

            FOREIGN KEY (idClasse)
                REFERENCES Classe(idClasse)
    ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Etudiant créée");
    }

    private void CreateTableActivite(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS Activite (
            idActivite INTEGER PRIMARY KEY AUTOINCREMENT,
            titre TEXT NOT NULL,
            description TEXT,
            dateCreation TEXT DEFAULT CURRENT_TIMESTAMP,

            idEnseignant INTEGER NOT NULL,

            FOREIGN KEY (idEnseignant)
                REFERENCES Enseignant(idEnseignant)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Activite créée");
    }

    private void CreateTableNiveau(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS Niveau (
            idNiveau INTEGER PRIMARY KEY AUTOINCREMENT,
            nom TEXT NOT NULL,
            description TEXT,
            ordre INTEGER NOT NULL

            
        );
        ";

        

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Niveau créée");
    }

    private void CreateTableQuestionnaire(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS Questionnaire (
            idQuestionnaire INTEGER PRIMARY KEY AUTOINCREMENT,
            titre TEXT NOT NULL,
            description TEXT,

            idNiveau INTEGER NOT NULL,

            FOREIGN KEY (idNiveau)
                REFERENCES Niveau(idNiveau)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Questionnaire créée");
    }

    private void CreateTableQuestion(SqliteConnection connection)
    {
        string sql = @"

        CREATE TABLE IF NOT EXISTS Question (
    idQuestion INTEGER PRIMARY KEY AUTOINCREMENT,
    texte TEXT NOT NULL,
    ordre INTEGER NOT NULL,
    idQuestionnaire INTEGER NOT NULL,

    FOREIGN KEY (idQuestionnaire)
        REFERENCES Questionnaire(idQuestionnaire)
           );
            ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Question créée");
    }

    private void CreateTableQuestionnaireQuestion(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS QuestionnaireQuestion (
            idQuestionnaire INTEGER NOT NULL,
            idQuestion INTEGER NOT NULL,

            ordreAffichage INTEGER,
            obligatoire INTEGER DEFAULT 1,

            PRIMARY KEY (idQuestionnaire, idQuestion),

            FOREIGN KEY (idQuestionnaire)
                REFERENCES Questionnaire(idQuestionnaire),

            FOREIGN KEY (idQuestion)
                REFERENCES Question(idQuestion)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table QuestionnaireQuestion créée");
    }
    private void CreateTableGlossaire(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS Glossaire (
            idGlossaire INTEGER PRIMARY KEY AUTOINCREMENT,
            nom TEXT NOT NULL,
            description TEXT
        );
       ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Glossaire créée");
    }

    private void CreateTableMotGlossaire(SqliteConnection connection)
    {
        string sql = @"
        CREATE TABLE IF NOT EXISTS MotGlossaire (
            idMotGlossaire INTEGER PRIMARY KEY AUTOINCREMENT,
            mot TEXT NOT NULL,
            definition TEXT NOT NULL,

            idGlossaire INTEGER NOT NULL,

            FOREIGN KEY (idGlossaire)
                REFERENCES Glossaire(idGlossaire)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table MotGlossaire créée");
    }

    private void CreateTableQuestionnaireGlossaire(SqliteConnection connection)
    {
        string sql = @"
         CREATE TABLE IF NOT EXISTS QuestionnaireGlossaire (
            idQuestionnaire INTEGER NOT NULL,
            idGlossaire INTEGER NOT NULL,

            PRIMARY KEY (idQuestionnaire, idGlossaire),

            FOREIGN KEY (idQuestionnaire)
                REFERENCES Questionnaire(idQuestionnaire),

            FOREIGN KEY (idGlossaire)
                REFERENCES Glossaire(idGlossaire)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table QuestionnaireGlossaire créée");
    }
    private void CreateTableDeclencheur(SqliteConnection connection)
    {
        string sql = @" 
         CREATE TABLE IF NOT EXISTS Declencheur (
            idDeclencheur INTEGER PRIMARY KEY AUTOINCREMENT,
             motCle TEXT NOT NULL,

              points INTEGER DEFAULT 0,

            idQuestionSource INTEGER NOT NULL,
            idQuestionDestination INTEGER ,

            FOREIGN KEY (idQuestionSource)
                REFERENCES Question(idQuestion),

            FOREIGN KEY (idQuestionDestination)
                REFERENCES Question(idQuestion)



        );
       ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Declencheur créée");
    }
    private void CreateTableMotDeclencheur(SqliteConnection connection)
    {
        string sql = @"
         CREATE TABLE IF NOT EXISTS MotDeclencheur (
            idMotDeclencheur INTEGER PRIMARY KEY AUTOINCREMENT,

            mot TEXT NOT NULL,

            idDeclencheur INTEGER NOT NULL,

            FOREIGN KEY (idDeclencheur)
                REFERENCES Declencheur(idDeclencheur)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table MotDeclencheur créée");
    }

    private void CreateTableTentative(SqliteConnection connection)
    {
        string sql = @"
         CREATE TABLE IF NOT EXISTS Tentative (
            idTentative INTEGER PRIMARY KEY AUTOINCREMENT,

            idEtudiant INTEGER NOT NULL,
            idQuestionnaire INTEGER NOT NULL,

            dateTentative TEXT DEFAULT CURRENT_TIMESTAMP,

            dureeSecondes INTEGER DEFAULT 0,

            score REAL DEFAULT 0,

            videoPath TEXT,

            estRemise INTEGER DEFAULT 0,

            FOREIGN KEY (idEtudiant)
                REFERENCES Etudiant(idEtudiant),

            FOREIGN KEY (idQuestionnaire)
                REFERENCES Questionnaire(idQuestionnaire)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Tentative créée");
    }
    private void CreateTableReponseTentative(SqliteConnection connection)
    {
        string sql = @"
         CREATE TABLE IF NOT EXISTS ReponseTentative (
            idReponse INTEGER PRIMARY KEY AUTOINCREMENT,

            idTentative INTEGER NOT NULL,
            idQuestion INTEGER NOT NULL,

            texteReponse TEXT,

            tempsDebut REAL,
            tempsFin REAL,

            videoPath TEXT,

            FOREIGN KEY (idTentative)
                REFERENCES Tentative(idTentative),

            FOREIGN KEY (idQuestion)
                REFERENCES Question(idQuestion)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table ReponseTentative créée");
    }
    private void CreateTableCritereEvaluation(SqliteConnection connection)
    {
        string sql = @"
         CREATE TABLE IF NOT EXISTS CritereEvaluation (
            idCritere INTEGER PRIMARY KEY AUTOINCREMENT,

            nom TEXT NOT NULL,
            description TEXT,

            ponderation REAL DEFAULT 0,

            idEnseignant INTEGER NOT NULL,

            FOREIGN KEY (idEnseignant)
                REFERENCES Enseignant(idEnseignant)
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table CritereEvaluation créée");
    }

    private void CreateTableEvaluation(SqliteConnection connection)
    {
        string sql = @"
         CREATE TABLE IF NOT EXISTS Evaluation (
            idEvaluation INTEGER PRIMARY KEY AUTOINCREMENT,

            idTentative INTEGER NOT NULL,
            idCritere INTEGER NOT NULL,

            note REAL DEFAULT 0,
            commentaire TEXT,

            FOREIGN KEY (idTentative)
                REFERENCES Tentative(idTentative),

            FOREIGN KEY (idCritere)
                REFERENCES CritereEvaluation(idCritere)
        );
       ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Table Evaluation créée");
    }

    private void SeedEnseignant(SqliteConnection connection)
    {
        Debug.Log("SeedEnseignant exécuté");

        string sql = @"
        INSERT OR IGNORE INTO Enseignant
        (
            prenom,
            nom,
            courriel,
            motDePasseHash
        )
        VALUES
        (
            'Irénée',
            'AKAKPO',
            'parfait@test.com',
            '1234'
        );
        ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }
    private void SeedNiveaux(SqliteConnection connection)
    {
        string sql = @"
           INSERT OR IGNORE INTO Niveau
            (
          idNiveau,
          nom,
          description,
          ordre
       
             )
          VALUES
          (1,'Level 1','Beginner',1),

          (2,'Level 2','Intermediate',2),

          (3,'Level 3','Advanced',3),

          (4,'Level 4','Expert',4);
           ";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Niveaux créés");

     
    }

    private void SeedQuestionnaires(
     SqliteConnection connection)
    {
        string sql = @"
      INSERT OR IGNORE INTO Questionnaire
      (
        idQuestionnaire,
        titre,
        description,
        idNiveau
      )
       VALUES

      (1,
           'General Interview',
           'Basic interview questions',
      1),

        (2,
            'Communication Skills',
            'Communication questions',
        1),

    (3,
    'Technical Interview',
    'Technical questions',
    2),

    (4,
    'Problem Solving',
    'Problem solving questions',
    2),

    (5,
    'Leadership',
    'Leadership interview',
    3),

    (6,
    'Expert Assessment',
    'Advanced interview',
    4);
    ";

        using (var command =
            connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Questionnaires créés");
    }

    private void SeedQuestions(

    SqliteConnection connection
)
    {
        string sql = @"
    INSERT OR IGNORE INTO Question
         (
    idQuestion,
    texte,
    ordre,
    idQuestionnaire
          )
VALUES

(1,'Tell me about yourself.',1,1),
(2,'What are your strengths?',2,1),
(3,'Why do you want this job?',3,1),

(4,'Describe a difficult situation.',1,2),
(5,'How did you solve it?',2,2),

(6,'What is polymorphism?',1,3),
(7,'Explain encapsulation.',2,3);
    ";

        using (var command =
            connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Debug.Log("Questions créées");
    }

    private void SeedDeclencheurs(
      SqliteConnection connection
  )
    {
        string sql = @"
    INSERT OR IGNORE INTO Declencheur
    (
        idDeclencheur,
        motCle,
        points,
        idQuestionSource,
        idQuestionDestination
    )
    VALUES

    (1,'teamwork',3,1,5),

    (2,'leadership',5,1,6),

    (3,'experience',2,1,NULL),

    (4,'customer service',4,2,NULL),

    (5,'communication',3,3,NULL);
    ";

        using (var command =
              connection.CreateCommand())
        {
            command.CommandText = sql;

            command.ExecuteNonQuery();
        }

        Debug.Log("Déclencheurs créés");
    }

}
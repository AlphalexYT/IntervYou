-- =====================================================================================
-- Interv_You 1.0.0 - Script de creation de la base de donnees (SQLite 3)
-- Lykos Innovations
--
-- Fichier de la base : %USERPROFILE%\AppData\LocalLow\Lykos Innovations\Interv_You\InterviewSimulator.db
-- (une base par session Windows).
--
-- IMPORTANT : l'application cree elle-meme ces tables au premier lancement
-- (Assets/DataBase/Database.cs, TenantSchema.Initialize). Ce script n'a pas a etre execute
-- pour une installation normale. Il sert a :
--   - documenter la structure de la base;
--   - recreer une base vide a la main, au besoin :
--       sqlite3 "%USERPROFILE%\AppData\LocalLow\Lykos Innovations\Interv_You\InterviewSimulator.db" < create_database.sql
-- Le script peut etre execute plusieurs fois sans danger (CREATE TABLE IF NOT EXISTS) :
-- il n'efface et ne modifie aucune donnee existante.
-- Les trois niveaux officiels (Beginner, Intermediate, Advanced ESL) sont ajoutes par l'application
-- a la creation de chaque compte enseignant (StreamingAssets/official_levels.json).
-- =====================================================================================

PRAGMA foreign_keys = ON;

-- Comptes enseignants (mot de passe conserve sous forme de hachage seulement)
CREATE TABLE IF NOT EXISTS Enseignant(idEnseignant INTEGER PRIMARY KEY AUTOINCREMENT, prenom TEXT NOT NULL, nom TEXT NOT NULL,
    courriel TEXT NOT NULL UNIQUE, motDePasseHash TEXT, dateCreation TEXT DEFAULT CURRENT_TIMESTAMP);

-- Question de securite de l'enseignant (reponse hachee), pour recuperer un mot de passe oublie
CREATE TABLE IF NOT EXISTS QuestionSecuriteEnseignant(idEnseignant INTEGER PRIMARY KEY REFERENCES Enseignant(idEnseignant),
    question TEXT NOT NULL, reponseHash TEXT NOT NULL, dateModification TEXT NOT NULL);

-- Niveaux de chaque enseignant (Beginner, Intermediate, Advanced ESL)
CREATE TABLE IF NOT EXISTS Niveau(idNiveau INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
    ordre INTEGER NOT NULL, idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));

-- Comptes etudiants
CREATE TABLE IF NOT EXISTS Etudiant(idEtudiant INTEGER PRIMARY KEY AUTOINCREMENT, prenom TEXT NOT NULL, nom TEXT NOT NULL,
    courriel TEXT NOT NULL UNIQUE, dateCreation TEXT DEFAULT CURRENT_TIMESTAMP, motDePasseHash TEXT,
    idEnseignant INTEGER REFERENCES Enseignant(idEnseignant), idNiveau_Actuel INTEGER REFERENCES Niveau(idNiveau),
    questionSecurite TEXT, reponseSecuriteHash TEXT, nomNiveauActuel TEXT);

-- Glossaire de l'enseignant et ses mots
CREATE TABLE IF NOT EXISTS Glossaire(idGlossaire INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL, description TEXT,
    idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));
CREATE TABLE IF NOT EXISTS MotGlossaire(idMotGlossaire INTEGER PRIMARY KEY AUTOINCREMENT, mot TEXT NOT NULL,
    definition TEXT NOT NULL, idGlossaire INTEGER NOT NULL REFERENCES Glossaire(idGlossaire));

-- Questionnaires, questions et declencheurs (mots-cles)
CREATE TABLE IF NOT EXISTS Questionnaire(idQuestionnaire INTEGER PRIMARY KEY AUTOINCREMENT, titre TEXT NOT NULL,
    description TEXT, idNiveau INTEGER NOT NULL REFERENCES Niveau(idNiveau));
CREATE TABLE IF NOT EXISTS Question(idQuestion INTEGER PRIMARY KEY AUTOINCREMENT, texte TEXT NOT NULL, ordre INTEGER NOT NULL,
    idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire), typeQuestion TEXT DEFAULT 'Principale');
CREATE TABLE IF NOT EXISTS Declencheur(idDeclencheur INTEGER PRIMARY KEY AUTOINCREMENT,
    idQuestionSource INTEGER NOT NULL REFERENCES Question(idQuestion), idQuestionDestination INTEGER REFERENCES Question(idQuestion),
    motCle TEXT, points INTEGER DEFAULT 0);

-- Groupes d'un niveau et leurs membres
CREATE TABLE IF NOT EXISTS Groupe(idGroupe INTEGER PRIMARY KEY AUTOINCREMENT, nom TEXT NOT NULL,
    idNiveau INTEGER NOT NULL REFERENCES Niveau(idNiveau), idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant));
CREATE TABLE IF NOT EXISTS MembreGroupe(idGroupe INTEGER NOT NULL REFERENCES Groupe(idGroupe),
    idEtudiant INTEGER NOT NULL REFERENCES Etudiant(idEtudiant), PRIMARY KEY(idGroupe, idEtudiant));

-- Tentatives d'entrevue de l'etudiant
CREATE TABLE IF NOT EXISTS Tentative(idTentative INTEGER PRIMARY KEY AUTOINCREMENT, idEtudiant INTEGER NOT NULL REFERENCES Etudiant(idEtudiant),
    idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire), dateTentative TEXT DEFAULT CURRENT_TIMESTAMP,
    dureeSecondes INTEGER DEFAULT 0, score REAL DEFAULT 0, videoPath TEXT, estRemise INTEGER DEFAULT 0,
    nomDevoir TEXT, nbMotsCles INTEGER DEFAULT 0, pointsMotsCles INTEGER DEFAULT 0);

-- Groupe choisi par l'etudiant pour chaque devoir importe
CREATE TABLE IF NOT EXISTS ChoixGroupeEtudiant(idEtudiant INTEGER NOT NULL, nomDevoir TEXT NOT NULL, idGroupe INTEGER NOT NULL,
    nomGroupe TEXT NOT NULL, PRIMARY KEY(idEtudiant, nomDevoir));

-- Remises importees par l'enseignant et leur evaluation
CREATE TABLE IF NOT EXISTS EvaluationEtudiant(idEvaluation INTEGER PRIMARY KEY AUTOINCREMENT, nomEtudiant TEXT NOT NULL,
    prenomEtudiant TEXT NOT NULL, courrielEtudiant TEXT, idNiveau INTEGER NOT NULL REFERENCES Niveau(idNiveau),
    idQuestionnaire INTEGER NOT NULL REFERENCES Questionnaire(idQuestionnaire), cheminVideo TEXT NOT NULL,
    noteAjustee REAL DEFAULT 0, commentaireEnseignant TEXT, estCorrige INTEGER DEFAULT 0, dateSoumission TEXT,
    idEnseignant INTEGER NOT NULL REFERENCES Enseignant(idEnseignant), idEtudiant INTEGER REFERENCES Etudiant(idEtudiant),
    gradingDetails TEXT, detailsEntrevue TEXT);

-- Mots-cles detectes dans une remise evaluee
CREATE TABLE IF NOT EXISTS TriggersDeclenchesEtudiant(idTrack INTEGER PRIMARY KEY AUTOINCREMENT,
    idEvaluation INTEGER NOT NULL REFERENCES EvaluationEtudiant(idEvaluation), idQuestion INTEGER NOT NULL REFERENCES Question(idQuestion),
    motCleDetecte TEXT NOT NULL, pointsGagnes INTEGER NOT NULL);

-- Verification : doit afficher 15 tables
SELECT COUNT(*) AS nombre_de_tables FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';

-- schema.sql
-- Projet: EntretienPro

-- IMPORTANT POUR UNITY:
-- L'app doit exécuter "PRAGMA foreign_keys = ON;" à chaque connexion.
-- Ce réglage est par connexion et n'est pas persistant dans le fichier de base de données.
PRAGMA foreign_keys = ON;

CREATE TABLE Enseignant (
    idEnseignant INTEGER PRIMARY KEY AUTOINCREMENT,
    nom TEXT NOT NULL,
    prenom TEXT NOT NULL,
    courriel TEXT NOT NULL UNIQUE,
    motDePasseHash TEXT NOT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL
);

CREATE TABLE Classe (
    idClasse INTEGER PRIMARY KEY AUTOINCREMENT,
    nomClasse TEXT NOT NULL,
    session TEXT NOT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL,
    idEnseignant INTEGER NOT NULL,
    FOREIGN KEY(idEnseignant) REFERENCES Enseignant(idEnseignant)
);

CREATE TABLE Etudiant (
    idEtudiant INTEGER PRIMARY KEY AUTOINCREMENT,
    nom TEXT NOT NULL,
    prenom TEXT NOT NULL,
    courriel TEXT NOT NULL UNIQUE,
    numeroEtudiant TEXT NOT NULL UNIQUE,
    motDePasseHash TEXT NOT NULL,
    dateDerniereConnexion TEXT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL,
    idClasse INTEGER NOT NULL,
    FOREIGN KEY(idClasse) REFERENCES Classe(idClasse)
);

CREATE TABLE Niveau (
    idNiveau INTEGER PRIMARY KEY AUTOINCREMENT,
    codeNiveau TEXT NOT NULL UNIQUE,
    dureeEntrevueMinutes INTEGER NOT NULL CHECK(dureeEntrevueMinutes > 0),
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL
);

CREATE TABLE Questionnaire (
    idQuestionnaire INTEGER PRIMARY KEY AUTOINCREMENT,
    titre TEXT NOT NULL,
    description TEXT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL,
    idNiveau INTEGER NOT NULL,
    idEnseignant INTEGER NOT NULL,
    FOREIGN KEY(idNiveau) REFERENCES Niveau(idNiveau),
    FOREIGN KEY(idEnseignant) REFERENCES Enseignant(idEnseignant)
);

CREATE TABLE Question (
    idQuestion INTEGER PRIMARY KEY AUTOINCREMENT,
    texteQuestion TEXT NOT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL
);

CREATE TABLE QuestionnaireQuestion (
    idQuestionnaire INTEGER NOT NULL,
    idQuestion INTEGER NOT NULL,
    PRIMARY KEY (idQuestionnaire, idQuestion),
    FOREIGN KEY(idQuestionnaire) REFERENCES Questionnaire(idQuestionnaire),
    FOREIGN KEY(idQuestion) REFERENCES Question(idQuestion)
);

CREATE TABLE Declencheur (
    idDeclencheur INTEGER PRIMARY KEY AUTOINCREMENT,
    motCle TEXT NOT NULL,
    idQuestionSource INTEGER NOT NULL,
    idQuestionSuivi INTEGER NOT NULL,
    FOREIGN KEY(idQuestionSource) REFERENCES Question(idQuestion),
    FOREIGN KEY(idQuestionSuivi) REFERENCES Question(idQuestion)
);

CREATE TABLE Glossaire (
    idGlossaire INTEGER PRIMARY KEY AUTOINCREMENT,
    titre TEXT NOT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL,
    idQuestionnaire INTEGER NOT NULL,
    FOREIGN KEY(idQuestionnaire) REFERENCES Questionnaire(idQuestionnaire)
);

CREATE TABLE MotVocabulaire (
    idMot INTEGER PRIMARY KEY AUTOINCREMENT,
    mot TEXT NOT NULL,
    definition TEXT NOT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL
);

CREATE TABLE GlossaireMot (
    idGlossaire INTEGER NOT NULL,
    idMot INTEGER NOT NULL,
    PRIMARY KEY(idGlossaire, idMot),
    FOREIGN KEY(idGlossaire) REFERENCES Glossaire(idGlossaire),
    FOREIGN KEY(idMot) REFERENCES MotVocabulaire(idMot)
);

CREATE TABLE SalleEntrevue (
    idSalle INTEGER PRIMARY KEY AUTOINCREMENT,
    nom TEXT NOT NULL,
    sceneUnity TEXT NOT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL
);

CREATE TABLE Interviewer (
    idInterviewer INTEGER PRIMARY KEY AUTOINCREMENT,
    nom TEXT NOT NULL,
    style TEXT NOT NULL,
    modeleMixamo TEXT NOT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL
);

CREATE TABLE Tentative (
    idTentative INTEGER PRIMARY KEY AUTOINCREMENT,
    dateHeureDebut TEXT NOT NULL,
    dateHeureFin TEXT NULL,
    nombreInterviewers INTEGER NOT NULL CHECK(nombreInterviewers > 0),
    nomFichierVideo TEXT NULL,
    commentaireGeneral TEXT NULL,
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL,
    idEtudiant INTEGER NOT NULL,
    idQuestionnaire INTEGER NOT NULL,
    idEnseignantEvaluateur INTEGER NULL,
    idSalle INTEGER NOT NULL,
    FOREIGN KEY(idEtudiant) REFERENCES Etudiant(idEtudiant),
    FOREIGN KEY(idQuestionnaire) REFERENCES Questionnaire(idQuestionnaire),
    FOREIGN KEY(idEnseignantEvaluateur) REFERENCES Enseignant(idEnseignant),
    FOREIGN KEY(idSalle) REFERENCES SalleEntrevue(idSalle)
);

CREATE TABLE ReponseTentative (
    idTentative INTEGER NOT NULL,
    idQuestion INTEGER NOT NULL,
    repondue INTEGER NOT NULL DEFAULT 0,
    transcription TEXT NULL,
    tempsReponseSecondes INTEGER NULL CHECK(tempsReponseSecondes >= 0),
    idInterviewer INTEGER NOT NULL,
    PRIMARY KEY(idTentative, idQuestion),
    FOREIGN KEY(idTentative) REFERENCES Tentative(idTentative),
    FOREIGN KEY(idQuestion) REFERENCES Question(idQuestion),
    FOREIGN KEY(idInterviewer) REFERENCES Interviewer(idInterviewer)
);

CREATE TABLE TentativeInterviewer (
    idTentative INTEGER NOT NULL,
    idInterviewer INTEGER NOT NULL,
    PRIMARY KEY(idTentative, idInterviewer),
    FOREIGN KEY(idTentative) REFERENCES Tentative(idTentative),
    FOREIGN KEY(idInterviewer) REFERENCES Interviewer(idInterviewer)
);

CREATE TABLE CritereEvaluation (
    idCritere INTEGER PRIMARY KEY AUTOINCREMENT,
    nomCritere TEXT NOT NULL,
    noteMaximale INTEGER NOT NULL CHECK(noteMaximale > 0),
    actif INTEGER NOT NULL DEFAULT 1,
    dateCreation TEXT NOT NULL,
    idEnseignant INTEGER NOT NULL,
    FOREIGN KEY(idEnseignant) REFERENCES Enseignant(idEnseignant)
);

CREATE TABLE DetailEvaluation (
    idDetailEvaluation INTEGER PRIMARY KEY AUTOINCREMENT,
    noteObtenue INTEGER NOT NULL CHECK(noteObtenue >= 0),
    commentaire TEXT NULL,
    idTentative INTEGER NOT NULL,
    idCritere INTEGER NOT NULL,
    FOREIGN KEY(idTentative) REFERENCES Tentative(idTentative),
    FOREIGN KEY(idCritere) REFERENCES CritereEvaluation(idCritere)
);

-- Index de performance
CREATE INDEX idx_etudiant_classe ON Etudiant(idClasse);
CREATE INDEX idx_tentative_etudiant ON Tentative(idEtudiant);
CREATE INDEX idx_tentative_questionnaire ON Tentative(idQuestionnaire);
CREATE INDEX idx_questionnaire_enseignant ON Questionnaire(idEnseignant);
CREATE INDEX idx_reponsetentative_tentative ON ReponseTentative(idTentative);
CREATE INDEX idx_detaileval_tentative ON DetailEvaluation(idTentative);

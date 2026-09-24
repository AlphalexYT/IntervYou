-- seed_data.sql
-- Projet : EntretienPro

-- Enseignant
INSERT INTO Enseignant (idEnseignant, nom, prenom, courriel, motDePasseHash, dateCreation) 
VALUES (1, 'Tremblay', 'Marie', 'marie.tremblay@cegeplapocatiere.qc.ca', 'hash_factice', '2026-09-01T08:00:00');

-- Classe
INSERT INTO Classe (idClasse, nomClasse, session, dateCreation, idEnseignant) VALUES 
(1, 'Anglais 101B-A', 'Automne 2026', '2026-09-01T08:00:00', 1),
(2, 'Anglais 102B-B', 'Automne 2026', '2026-09-01T08:00:00', 1);

-- Etudiant
INSERT INTO Etudiant (idEtudiant, nom, prenom, courriel, numeroEtudiant, motDePasseHash, dateCreation, idClasse) VALUES 
(1, 'Smith', 'John', 'john.smith@cegeplapocatiere.qc.ca', '2024001', 'hash_factice', '2026-09-01T08:00:00', 1),
(2, 'Brown', 'Alice', 'alice.brown@cegeplapocatiere.qc.ca', '2024002', 'hash_factice', '2026-09-01T08:00:00', 1),
(3, 'Gagnon', 'Marc', 'marc.gagnon@cegeplapocatiere.qc.ca', '2024003', 'hash_factice', '2026-09-01T08:00:00', 1),
(4, 'Bélanger', 'Sophie', 'sophie.belanger@cegeplapocatiere.qc.ca', '2024004', 'hash_factice', '2026-09-01T08:00:00', 2),
(5, 'Haddad', 'Karim', 'karim.haddad@cegeplapocatiere.qc.ca', '2024005', 'hash_factice', '2026-09-01T08:00:00', 2);

-- Niveau
INSERT INTO Niveau (idNiveau, codeNiveau, dureeEntrevueMinutes, dateCreation) VALUES 
(1, '101B', 10, '2026-09-01T08:00:00'),
(2, '102B', 15, '2026-09-01T08:00:00'),
(3, '103B', 20, '2026-09-01T08:00:00');

-- Questionnaire
INSERT INTO Questionnaire (idQuestionnaire, titre, idNiveau, idEnseignant, dateCreation) VALUES 
(1, 'Entrevue Développeur Junior', 1, 1, '2026-09-01T08:00:00'),
(2, 'Entrevue Support Technique', 2, 1, '2026-09-01T08:00:00'),
(3, 'Entrevue Chargé de Projet', 3, 1, '2026-09-01T08:00:00');

-- Question
INSERT INTO Question (idQuestion, texteQuestion, dateCreation) VALUES 
(1, 'Introduce yourself.', '2026-09-01T08:00:00'),
(2, 'What are your strengths and weaknesses?', '2026-09-01T08:00:00'),
(3, 'Why do you want to work as a developer?', '2026-09-01T08:00:00'),
(4, 'Describe a project you are proud of.', '2026-09-01T08:00:00'),
(5, 'Where do you see yourself in five years?', '2026-09-01T08:00:00'),
(6, 'Introduce yourself.', '2026-09-01T08:00:00'),
(7, 'How do you handle a frustrated customer?', '2026-09-01T08:00:00'),
(8, 'Describe a time you solved a technical problem.', '2026-09-01T08:00:00'),
(9, 'What does good customer service mean to you?', '2026-09-01T08:00:00'),
(10, 'Why should we hire you for this position?', '2026-09-01T08:00:00'),
(11, 'Tell me about yourself.', '2026-09-01T08:00:00'),
(12, 'How do you manage competing priorities in a project?', '2026-09-01T08:00:00'),
(13, 'Describe a time you resolved a conflict within a team.', '2026-09-01T08:00:00'),
(14, 'How do you communicate a delay to a client?', '2026-09-01T08:00:00'),
(15, 'Where do you see yourself in five years?', '2026-09-01T08:00:00');

-- QuestionnaireQuestion
INSERT INTO QuestionnaireQuestion (idQuestionnaire, idQuestion) VALUES 
(1, 1), (1, 2), (1, 3), (1, 4), (1, 5),
(2, 6), (2, 7), (2, 8), (2, 9), (2, 10),
(3, 11), (3, 12), (3, 13), (3, 14), (3, 15);

-- Declencheur
INSERT INTO Declencheur (idDeclencheur, motCle, idQuestionSource, idQuestionSuivi) VALUES 
(1, 'team', 2, 4),
(2, 'deadline', 12, 14);

-- Glossaire
INSERT INTO Glossaire (idGlossaire, titre, idQuestionnaire, dateCreation) VALUES 
(1, 'Vocabulaire : Développeur Junior', 1, '2026-09-01T08:00:00'),
(2, 'Vocabulaire : Support Technique', 2, '2026-09-01T08:00:00'),
(3, 'Vocabulaire : Chargé de Projet', 3, '2026-09-01T08:00:00');

-- MotVocabulaire
-- Glossaire 1 : Développeur Junior
INSERT INTO MotVocabulaire (idMot, mot, definition, dateCreation) VALUES 
(1, 'strength', 'a positive quality or ability', '2026-09-01T08:00:00'),
(2, 'weakness', 'an area needing improvement', '2026-09-01T08:00:00'),
(3, 'achievement', 'something successfully accomplished', '2026-09-01T08:00:00'),
(4, 'teamwork', 'collaborative work done by a group', '2026-09-01T08:00:00'),
(6, 'debugging', 'the process of identifying and removing errors from computer hardware or software', '2026-09-01T08:00:00'),
(7, 'agile', 'a methodology characterized by the division of tasks into short phases of work', '2026-09-01T08:00:00'),
(8, 'algorithm', 'a process or set of rules to be followed in calculations or other problem-solving operations', '2026-09-01T08:00:00'),
(9, 'version control', 'a system that records changes to a file or set of files over time', '2026-09-01T08:00:00'),
(10, 'framework', 'an essential supporting structure for building software applications', '2026-09-01T08:00:00'),
(11, 'syntax', 'the set of rules that defines the combinations of symbols that are considered to be a correctly structured document or fragment in that language', '2026-09-01T08:00:00');

-- Glossaire 2 : Support Technique
INSERT INTO MotVocabulaire (idMot, mot, definition, dateCreation) VALUES 
(12, 'troubleshooting', 'a systematic approach to problem-solving that is often used to find and correct issues', '2026-09-01T08:00:00'),
(13, 'ticket', 'a record of a customer request for help or support', '2026-09-01T08:00:00'),
(14, 'escalation', 'the process of assigning an issue to a higher-level or more specialized support agent', '2026-09-01T08:00:00'),
(15, 'SLA', 'Service Level Agreement, a commitment between a service provider and a client', '2026-09-01T08:00:00'),
(16, 'empathy', 'the ability to understand and share the feelings of another, crucial in customer service', '2026-09-01T08:00:00'),
(17, 'resolution', 'the act of finding an answer or solution to a conflict or problem', '2026-09-01T08:00:00'),
(18, 'remote access', 'the ability to access a computer or network from a distance', '2026-09-01T08:00:00'),
(19, 'knowledge base', 'a centralized repository of information about products, services, or topics', '2026-09-01T08:00:00'),
(20, 'downtime', 'time during which a machine, especially a computer, is out of action or unavailable for use', '2026-09-01T08:00:00'),
(21, 'update', 'a software file that contains fixes for problems or improvements', '2026-09-01T08:00:00');

-- Glossaire 3 : Chargé de Projet
INSERT INTO MotVocabulaire (idMot, mot, definition, dateCreation) VALUES 
(5, 'deadline', 'the latest time by which something must be completed', '2026-09-01T08:00:00'),
(22, 'milestone', 'a significant stage or event in the development of a project', '2026-09-01T08:00:00'),
(23, 'stakeholder', 'a person with an interest or concern in something, especially a business', '2026-09-01T08:00:00'),
(24, 'deliverable', 'a thing able to be provided, especially a product of a development process', '2026-09-01T08:00:00'),
(25, 'budget', 'an estimate of income and expenditure for a set period of time', '2026-09-01T08:00:00'),
(26, 'scope', 'the extent of the area or subject matter that something deals with or to which it is relevant', '2026-09-01T08:00:00'),
(27, 'risk management', 'the forecasting and evaluation of financial risks together with the identification of procedures to avoid or minimize their impact', '2026-09-01T08:00:00'),
(28, 'Gantt chart', 'a chart in which a series of horizontal lines shows the amount of work done or production completed in certain periods of time', '2026-09-01T08:00:00'),
(29, 'resource allocation', 'the assignment of available resources to various uses', '2026-09-01T08:00:00'),
(30, 'KPI', 'Key Performance Indicator, a quantifiable measure of performance over time for a specific objective', '2026-09-01T08:00:00');

-- GlossaireMot
INSERT INTO GlossaireMot (idGlossaire, idMot) VALUES 
(1, 1), (1, 2), (1, 3), (1, 4), (1, 6), (1, 7), (1, 8), (1, 9), (1, 10), (1, 11),
(2, 12), (2, 13), (2, 14), (2, 15), (2, 16), (2, 17), (2, 18), (2, 19), (2, 20), (2, 21),
(3, 5), (3, 22), (3, 23), (3, 24), (3, 25), (3, 26), (3, 27), (3, 28), (3, 29), (3, 30);

-- SalleEntrevue
INSERT INTO SalleEntrevue (idSalle, nom, sceneUnity, dateCreation) VALUES 
(1, 'Bureau Principal', 'Scene_BureauPrincipal', '2026-09-01T08:00:00'),
(2, 'Salle Virtuelle', 'Scene_SalleVirtuelle', '2026-09-01T08:00:00'),
(3, 'Salle de Réunion', 'Scene_SalleReunion', '2026-09-01T08:00:00');

-- Interviewer
INSERT INTO Interviewer (idInterviewer, nom, style, modeleMixamo, dateCreation) VALUES 
(1, 'M. Dupont', 'Amical', 'Model_Dupont', '2026-09-01T08:00:00'),
(2, 'Mme. Martin', 'Strict', 'Model_Martin', '2026-09-01T08:00:00'),
(3, 'M. Richard', 'Neutre', 'Model_Richard', '2026-09-01T08:00:00'),
(4, 'Mme. Tremblay', 'Professionnel', 'Model_Tremblay', '2026-09-01T08:00:00');

-- Tentative
-- (1, idEtudiant=1 John Smith, idQuestionnaire=1, "2026-09-20T09:00:00", idEnseignantEvaluateur=1) — complète, corrigée
-- (2, idEtudiant=4 Sophie Bélanger, idQuestionnaire=2, "2026-09-20T10:00:00", idEnseignantEvaluateur=NULL) — pas encore corrigée
-- (3, idEtudiant=2 Alice Brown, idQuestionnaire=1, "2026-09-20T09:30:00", idEnseignantEvaluateur=1) — une question sautée
INSERT INTO Tentative (idTentative, dateHeureDebut, dateHeureFin, nombreInterviewers, nomFichierVideo, commentaireGeneral, idEtudiant, idQuestionnaire, idEnseignantEvaluateur, idSalle, dateCreation) VALUES 
(1, '2026-09-20T09:00:00', '2026-09-20T09:30:00', 2, 'video_smith_1.mp4', 'Bonne entrevue dans l''ensemble.', 1, 1, 1, 1, '2026-09-20T09:00:00'),
(2, '2026-09-20T10:00:00', '2026-09-20T10:30:00', 1, 'video_belanger_2.mp4', NULL, 4, 2, NULL, 2, '2026-09-20T10:00:00'),
(3, '2026-09-20T09:30:00', '2026-09-20T10:00:00', 2, 'video_brown_3.mp4', 'L''étudiante a semblé nerveuse.', 2, 1, 1, 1, '2026-09-20T09:30:00');

-- TentativeInterviewer
-- Tentative 1: 2 interviewers (1, 2)
-- Tentative 2: 1 interviewer (3)
-- Tentative 3: 2 interviewers (1, 4)
INSERT INTO TentativeInterviewer (idTentative, idInterviewer) VALUES 
(1, 1), (1, 2),
(2, 3),
(3, 1), (3, 4);

-- ReponseTentative
-- (3,1,repondue=1,45s) (3,2,repondue=1,38s) (3,3,repondue=0,NULL) (3,4,repondue=1,52s) (3,5,repondue=1,40s)
INSERT INTO ReponseTentative (idTentative, idQuestion, repondue, transcription, tempsReponseSecondes, idInterviewer) VALUES 
(3, 1, 1, 'I am a recent graduate...', 45, 1),
(3, 2, 1, 'My main strength is...', 38, 4),
(3, 3, 0, NULL, NULL, 1),
(3, 4, 1, 'I worked on a web app...', 52, 4),
(3, 5, 1, 'I hope to be a senior dev...', 40, 1);

-- Note : Ajout des réponses pour les tentatives 1 et 2 afin d'assurer la cohérence avec DetailEvaluation (tentative 1 évaluée, tentative 2 non évaluée).
INSERT INTO ReponseTentative (idTentative, idQuestion, repondue, transcription, tempsReponseSecondes, idInterviewer) VALUES 
(1, 1, 1, 'Hello, I am John.', 50, 1),
(1, 2, 1, 'I am hard working.', 40, 2),
(1, 3, 1, 'I love coding.', 45, 1),
(1, 4, 1, 'My capstone project.', 60, 2),
(1, 5, 1, 'Leading a team.', 55, 1),
(2, 6, 1, 'I am Sophie.', 30, 3),
(2, 7, 1, 'I listen to them.', 45, 3),
(2, 8, 1, 'I rebooted the server.', 40, 3),
(2, 9, 1, 'Helping others.', 35, 3),
(2, 10, 1, 'I am a fast learner.', 40, 3);

-- CritereEvaluation
INSERT INTO CritereEvaluation (idCritere, nomCritere, noteMaximale, idEnseignant, dateCreation) VALUES 
(1, 'Prononciation', 10, 1, '2026-09-01T08:00:00'),
(2, 'Fluidité', 10, 1, '2026-09-01T08:00:00'),
(3, 'Pertinence des réponses', 10, 1, '2026-09-01T08:00:00');

-- DetailEvaluation
-- (1,tentative=1,critere=1,note=8) (2,1,2,9) (3,1,3,7) (4,tentative=3,critere=1,note=6) (5,3,2,7) (6,3,3,6)
INSERT INTO DetailEvaluation (idDetailEvaluation, noteObtenue, commentaire, idTentative, idCritere) VALUES 
(1, 8, 'Très bien.', 1, 1),
(2, 9, 'Excellente fluidité.', 1, 2),
(3, 7, 'Réponses un peu courtes.', 1, 3),
(4, 6, 'Prononciation à travailler.', 3, 1),
(5, 7, 'Quelques hésitations.', 3, 2),
(6, 6, 'A sauté une question importante.', 3, 3);

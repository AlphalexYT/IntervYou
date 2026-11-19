using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

// Pose les questions pendant l'entrevue :
// - affiche la question
// - un intervieweur (personnage 3D) la lit à voix haute (TextToSpeechService via S_Controler2)
// - l'étudiant répond, puis clique sur "Finish my answer"
// - si sa réponse contient le mot-clé d'un déclencheur, l'intervieweur pose la question de suivi
// C'est le code de la partie "questions" de l'ancien EntrevueController2 (de l'équipe),
// mis dans un script à part pour ne pas toucher à EntrevueController (webcam, micro, vidéo).
// À mettre sur EcranEntrevue (EntrevueController l'ajoute tout seul s'il manque).
//
// ===================== GUIDE POUR MODIFIER CE FICHIER =====================
// ATTENTION : ce fichier est encodé en Windows-1252 (et non UTF-8). Certains éditeurs le
// convertissent en l'enregistrant : vérifier que les accents restent corrects après modification.
//
// DÉROULEMENT DES QUESTIONS
//  1. EntrevueController appelle Demarrer(devoir) quand l'enregistrement commence.
//  2. Preparer() : un questionnaire est tiré au hasard dans le devoir importé ; on repère les
//     questions de suivi (RepererRebonds) ; on attend S_Controler2 (voix + reconnaissance vocale).
//  3. ProchaineQuestion() : d'abord les questions de suivi en attente, sinon la question principale
//     suivante (un nouvel intervieweur au hasard à chaque question principale). Plus rien : TerminerEntretien().
//  4. AfficherQuestion() note la question (pour l'export) puis LireQuestionPuisEcouter() : l'intervieweur
//     la lit (avec une petite phrase devant, voir DialogueEntrevue), puis la dictée démarre.
//  5. L'étudiant clique "Finish my answer" -> TerminerReponse() : on récupère le texte reconnu,
//     on cherche les mots-clés (AjouterRebonds), puis question suivante.
//  6. TerminerEntretien() -> DireConclusion() -> ScenarioEntrevue.Sortie() -> carte de fin.
//
// QUESTIONS PRINCIPALES ET QUESTIONS DE SUIVI
//  Une question qui est la DESTINATION d'un déclencheur (IdQuestionDestination) est une question de suivi :
//  elle n'est jamais posée dans l'ordre normal, seulement juste après la réponse où son mot-clé a été dit,
//  et une seule fois. Le compteur affiché ("Question 2/5") ne compte que les questions principales.
//
// LE COMPTEUR numeroPresentation (important)
//  La lecture vocale et la dictée sont asynchrones (async/await) : leur résultat peut arriver APRÈS que
//  l'étudiant a changé de question, demandé une répétition ou quitté. Chaque nouvelle présentation
//  incrémente numeroPresentation ; chaque tâche asynchrone garde le numéro de départ et ne fait plus rien
//  si le numéro a changé entre-temps. Ne jamais supprimer ces vérifications.
//
// CE QUI EST GARDÉ POUR L'EXPORT (lu par ExportController et EntrevueController)
//  QuestionsPosees (texte, réponse reconnue, nombre de répétitions, seconde de début dans la vidéo)
//  et DeclencheursDetectes (mots-clés trouvés et leurs points).
//
// POUR CHANGER LE COMPORTEMENT
//  - Nombre de répétitions permises par question : MaxRepetitions.
//  - Détection des mots-clés : classe MotCle (bas de ce fichier) ; phrases dites : interview_phrases.json.
//  - Désactiver la reconnaissance vocale : décocher utiliserDictee dans l'inspecteur (plus de déclencheurs).
//
// REMARQUE DE LECTURE
//  Plusieurs lignes s'écrivent :  if (boutonTerminer != null) boutonTerminer.SetEnabled(x); MettreAJourRepeter(x);
//  Seul SetEnabled dépend du "if" : MettreAJourRepeter est TOUJOURS appelé (c'est voulu, il vérifie lui-même
//  que son bouton existe).
// ==========================================================================
public class EntrevueQuestions : MonoBehaviour
{
    // Décocher pour désactiver la reconnaissance vocale (les déclencheurs ne marcheront plus)
    [SerializeField] private bool utiliserDictee = true;

    private UIDocument document;
    private Label labelQuestion;
    private Label labelProgression;
    private VisualElement barreProgression;
    private Label labelReponse;
    private Label labelStatut;
    private Button boutonTerminer;
    private Button boutonRepeter;                 // "Repeat the question"
    private int repetitionsQuestion;              // répétitions déjà demandées pour la question actuelle
    private const int MaxRepetitions = 2;         // répétitions permises par question

    private S_Controler2 controleur;              // voix des intervieweurs + reconnaissance vocale (Assets/Scripts/UI/S_Controller.cs)
    private DevoirImporte devoirActuel;           // devoir importé choisi dans le tableau de bord
    private QuestionnaireJson questionnaireActuel;   // questionnaire tiré au hasard dans ce devoir
    private readonly Queue<QuestionJson> rebondsEnAttente = new Queue<QuestionJson>();   // questions de suivi à poser avant la suivante
    private readonly HashSet<int> rebondsDejaProgrammes = new HashSet<int>();            // évite de programmer deux fois le même suivi
    private int indexQuestion;                    // position dans la liste des questions du questionnaire
    // Questions de suivi (destination d'un déclencheur) : jamais posées dans l'ordre normal
    private readonly HashSet<int> idsRebond = new HashSet<int>();
    private int nbPrincipales;                    // nombre de questions principales (dénominateur de "Question 2/5")
    private int principalesPosees;                // questions principales déjà posées
    private int numeroPresentation;               // voir "LE COMPTEUR numeroPresentation" dans le guide
    private bool actif;                           // false dès que l'entrevue est arrêtée ou terminée
    private bool traitementReponse;               // true pendant le traitement d'une réponse (évite un double clic)
    private QuestionJson questionActuelle;
    private GameObject intervieweur;              // intervieweur 3D qui pose la question actuelle
    private string derniereReponse = "";   // pour choisir la petite reaction avant la question suivante
    private CancellationTokenSource lectureCts;   // permet d'interrompre la lecture vocale en cours
    private Task arretDictee = Task.CompletedTask;   // arrêt de la dictée précédente (attendu avant de recommencer)
    private Coroutine preparation;

    // ---------------- Pour la page Export (lu par ExportController) ----------------
    [Serializable]
    public class QuestionPosee
    {
        public int IdQuestion;
        public string Texte;
        public bool EstSuivi;
        public string Reponse;
        public int NbRepetitions;   // combien de fois l'etudiant a demande de repeter la question
        public float SecondeDebut;  // moment de la question dans la video (secondes depuis le debut de l'enregistrement)
    }

    // Questions posees pendant l'entrevue (dans l'ordre), avec la reponse reconnue
    public readonly List<QuestionPosee> QuestionsPosees = new List<QuestionPosee>();
    // Mots-cles detectes dans les reponses (format attendu par l'import de l'enseignant)
    public readonly List<S_TriggerLog> DeclencheursDetectes = new List<S_TriggerLog>();
    // Questionnaire tire au hasard pour cette entrevue
    public QuestionnaireJson QuestionnaireActuel { get { return questionnaireActuel; } }

    // ---------------- Démarrer / arrêter ----------------

    // Démarre les questions de ce devoir (appelée par EntrevueController quand l'enregistrement commence)
    public void Demarrer(DevoirImporte devoir)
    {
        Arreter();

        devoirActuel = devoir;
        indexQuestion = 0;
        principalesPosees = 0;
        rebondsEnAttente.Clear();
        rebondsDejaProgrammes.Clear();
        questionActuelle = null;
        intervieweur = null;
        questionnaireActuel = null;
        QuestionsPosees.Clear();
        DeclencheursDetectes.Clear();
        derniereReponse = "";
        controleur = null;
        actif = true;

        preparation = StartCoroutine(Preparer());
    }

    // Arrête tout : voix, dictée, préparation. Appelée au début de Demarrer et quand on quitte l'entrevue.
    public void Arreter()
    {
        actif = false;
        numeroPresentation++;
        traitementReponse = false;

        if (preparation != null)
        {
            StopCoroutine(preparation);
            preparation = null;
        }

        if (lectureCts != null)
        {
            lectureCts.Cancel();
            lectureCts = null;
        }

        if (controleur != null)
        {
            controleur.StopInterviewSpeech();
            controleur.DictationUpdated -= MettreAJourReponse;
            controleur.DictationStatusUpdated -= MettreAJourStatut;
            arretDictee = controleur.StopAnswerDictationAsync();
        }

        if (boutonTerminer != null)
            boutonTerminer.SetEnabled(false); MettreAJourRepeter(false);
    }

    private void OnDisable()
    {
        Arreter();
    }

    // Coroutine de préparation : interface, choix du questionnaire, attente de S_Controler2 (au plus 8 s),
    // abonnement aux événements de la dictée, puis première question.
    private IEnumerator Preparer()
    {
        document = GetComponent<UIDocument>();
        while (document.rootVisualElement == null)
            yield return null;

        CreerInterface();

        questionnaireActuel = ChoisirQuestionnaire(devoirActuel);
        if (questionnaireActuel == null)
        {
            AfficherEtat("No questionnaire to play. Choose an assignment in the Dashboard first.");
            yield break;
        }

        RepererRebonds();

        AfficherEtat("Preparing the interview room...");

        // Attend que l'arrêt de la dictée de l'entrevue précédente soit fini
        while (actif && !arretDictee.IsCompleted)
            yield return null;
        yield return null;

        // La scène 3D se charge parfois en retard : on attend un peu le contrôleur des intervieweurs
        float attente = 0f;
        while (actif && controleur == null && attente < 8f)
        {
            controleur = FindAnyObjectByType<S_Controler2>();
            if (controleur == null)
            {
                attente += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        if (!actif) yield break;

        if (controleur != null)
        {
            controleur.InitEntrevue();
            controleur.DictationUpdated -= MettreAJourReponse;
            controleur.DictationUpdated += MettreAJourReponse;
            controleur.DictationStatusUpdated -= MettreAJourStatut;
            controleur.DictationStatusUpdated += MettreAJourStatut;
        }
        else
        {
            Debug.LogWarning("[Questions] S_Controler2 introuvable dans la scène : les questions s'affichent mais ne sont pas lues.");
        }

        ProchaineQuestion();
    }

    // ---------------- Choix du questionnaire ----------------

    // Un questionnaire au hasard parmi ceux du devoir qui ont au moins une question non vide
    private QuestionnaireJson ChoisirQuestionnaire(DevoirImporte devoir)
    {
        if (devoir == null || devoir.Catalogues == null)
            return null;

        var candidats = new List<QuestionnaireJson>();
        foreach (CatalogueJson catalogue in devoir.Catalogues)
        {
            if (catalogue == null || catalogue.Questionnaires == null) continue;

            foreach (QuestionnaireJson questionnaire in catalogue.Questionnaires)
            {
                if (questionnaire == null || questionnaire.Questions == null) continue;

                foreach (QuestionJson question in questionnaire.Questions)
                {
                    if (question != null && !string.IsNullOrWhiteSpace(question.Texte))
                    {
                        candidats.Add(questionnaire);
                        break;
                    }
                }
            }
        }

        if (candidats.Count == 0)
            return null;

        return candidats[UnityEngine.Random.Range(0, candidats.Count)];
    }

    // Une question qui est la destination d'un déclencheur est une question de suivi :
    // elle n'est posée QUE si le mot-clé a été dit.
    private void RepererRebonds()
    {
        idsRebond.Clear();
        foreach (QuestionJson q in questionnaireActuel.Questions)
        {
            if (q == null || q.Declencheurs == null) continue;
            foreach (DeclencheurJson d in q.Declencheurs)
                if (d != null && d.IdQuestionDestination > 0)
                    idsRebond.Add(d.IdQuestionDestination);
        }

        nbPrincipales = 0;
        foreach (QuestionJson q in questionnaireActuel.Questions)
            if (q != null && !string.IsNullOrWhiteSpace(q.Texte) && !idsRebond.Contains(q.IdQuestion))
                nbPrincipales++;
    }

    // ---------------- Les questions ----------------

    // Choisit et affiche la question suivante (suivis en attente d'abord), ou termine l'entrevue
    private void ProchaineQuestion()
    {
        // D'abord les questions de suivi (déclencheurs)
        if (rebondsEnAttente.Count > 0)
        {
            QuestionJson rebond = rebondsEnAttente.Dequeue();
            AfficherQuestion(rebond, true);
            return;
        }

        rebondsDejaProgrammes.Clear();

        List<QuestionJson> questions = questionnaireActuel.Questions;
        while (indexQuestion < questions.Count)
        {
            QuestionJson question = questions[indexQuestion++];
            if (question == null || string.IsNullOrWhiteSpace(question.Texte))
                continue;

            // Question de suivi : on la saute, elle viendra seulement si un mot-clé la déclenche
            if (idsRebond.Contains(question.IdQuestion))
                continue;

            principalesPosees++;

            // Un nouvel intervieweur au hasard pour chaque question normale
            intervieweur = controleur != null ? controleur.ChooseRandomInterviewer() : null;
            AfficherQuestion(question, false);
            return;
        }

        TerminerEntretien();
    }

    // Affiche une question, la note pour l'export (avec sa seconde de début dans la vidéo), met à jour
    // la progression, puis la fait lire par l'intervieweur. estRebond = true pour une question de suivi.
    private void AfficherQuestion(QuestionJson question, bool estRebond)
    {
        questionActuelle = question;
        traitementReponse = false;
        repetitionsQuestion = 0;
        int presentation = ++numeroPresentation;

        // Pour l'export : on garde la question posee
        EntrevueController chrono = GetComponent<EntrevueController>();
        QuestionsPosees.Add(new QuestionPosee
        {
            SecondeDebut = chrono != null ? chrono.DureeSecondes : 0f,
            IdQuestion = question.IdQuestion,
            Texte = question.Texte,
            EstSuivi = estRebond,
            Reponse = ""
        });
        int total = nbPrincipales;

        if (labelQuestion != null)
            labelQuestion.text = question.Texte;
        if (labelReponse != null)
            labelReponse.text = "Your recognized answer will appear here.";
        if (labelStatut != null)
            labelStatut.text = "Listen to the question...";
        if (labelProgression != null)
            labelProgression.text = (estRebond ? "Follow-up question  -  " : "Question ") + principalesPosees + "/" + total;
        if (barreProgression != null && total > 0)
            barreProgression.style.width = Length.Percent(Mathf.Clamp01((float)principalesPosees / total) * 100f);
        if (boutonTerminer != null)
            boutonTerminer.SetEnabled(false); MettreAJourRepeter(false);

        if (controleur != null)
            controleur.StopInterviewSpeech();

        // A voix haute : salutation, petite reaction ou introduction du suivi, puis la question (DialogueEntrevue)
        string texteParle = DialogueEntrevue.TexteParle(question.Texte, estRebond, QuestionsPosees.Count == 1, derniereReponse);
        LireQuestionPuisEcouter(texteParle, intervieweur, presentation);
    }

    // L'intervieweur lit la question, puis la reconnaissance vocale démarre
    private async void LireQuestionPuisEcouter(string texte, GameObject parleur, int presentation)
    {
        if (lectureCts != null)
            lectureCts.Cancel();

        var cts = new CancellationTokenSource();
        lectureCts = cts;
        bool lectureReussie = false;

        try
        {
            if (controleur != null && parleur != null)
            {
                try
                {
                    await controleur.SpeakForInterviewerAsync(parleur, texte, cts.Token);
                    lectureReussie = true;
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Questions] Lecture vocale impossible : " + ex.Message);
                }
            }

            await UniTask.SwitchToMainThread();
            if (!actif || presentation != numeroPresentation)
                return;

            bool dicteeOk = false;
            if (utiliserDictee && controleur != null)
                dicteeOk = controleur.StartAnswerDictation();

            if (labelStatut != null)
            {
                if (dicteeOk)
                    labelStatut.text = lectureReussie
                        ? "Your turn. Click \"Finish my answer\" when you are done."
                        : "Question shown without voice. Answer, then click \"Finish my answer\".";
                else
                    labelStatut.text = "Speech recognition unavailable. Click \"Finish my answer\" to continue.";
            }

            if (boutonTerminer != null)
                boutonTerminer.SetEnabled(true); MettreAJourRepeter(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Debug.LogWarning("[Questions] Erreur : " + ex.Message);
            await UniTask.SwitchToMainThread();
            if (actif && presentation == numeroPresentation)
            {
                if (labelStatut != null)
                    labelStatut.text = "The question is shown. Click \"Finish my answer\" to continue.";
                if (boutonTerminer != null)
                    boutonTerminer.SetEnabled(true); MettreAJourRepeter(true);
            }
        }
        finally
        {
            if (ReferenceEquals(lectureCts, cts))
                lectureCts = null;
            cts.Dispose();
        }
    }

    // Bouton "Finish my answer" : arrête la dictée, garde la réponse reconnue, cherche les mots-clés,
    // puis passe à la question suivante.
    private async void TerminerReponse()
    {
        if (!actif || traitementReponse || questionActuelle == null)
            return;

        int presentation = numeroPresentation;
        traitementReponse = true;
        if (boutonTerminer != null)
            boutonTerminer.SetEnabled(false); MettreAJourRepeter(false);
        if (labelStatut != null)
            labelStatut.text = "Processing your answer...";

        string reponse = string.Empty;
        try
        {
            if (controleur != null)
                reponse = await controleur.StopAnswerDictationAsync();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[Questions] Erreur à l'arrêt de la dictée : " + ex.Message);
        }
        await UniTask.SwitchToMainThread();

        if (!actif || presentation != numeroPresentation)
            return;

        // Pour l'export : on garde la reponse reconnue
        if (QuestionsPosees.Count > 0)
            QuestionsPosees[QuestionsPosees.Count - 1].Reponse = reponse ?? "";
        derniereReponse = reponse ?? "";

        AjouterRebonds(reponse);
        ProchaineQuestion();
    }

    // Mot-clé trouvé dans la réponse : la question de destination du déclencheur sera posée ensuite.
    private void AjouterRebonds(string reponse)
    {
        if (questionActuelle == null || questionActuelle.Declencheurs == null) return;
        if (string.IsNullOrWhiteSpace(reponse)) return;

        foreach (DeclencheurJson declencheur in questionActuelle.Declencheurs)
        {
            if (declencheur == null || string.IsNullOrWhiteSpace(declencheur.MotCle)) continue;

            // Pour l'export : on note chaque mot-cle trouve (meme sans question de suivi)
            bool trouve = MotCle.Trouve(reponse, declencheur.MotCle);
            if (trouve)
                NoterDeclencheur(questionActuelle.IdQuestion, declencheur);
            if (declencheur.IdQuestionDestination <= 0) continue;

            // Le mot-clé est-il dans la réponse ?
            if (!trouve) continue;

            // Une même question de rebond n'est posée qu'une fois
            if (!rebondsDejaProgrammes.Add(declencheur.IdQuestionDestination)) continue;

            QuestionJson rebond = TrouverQuestion(declencheur.IdQuestionDestination);
            if (rebond == null)
            {
                Debug.LogWarning("[Questions] Question de rebond " + declencheur.IdQuestionDestination + " introuvable.");
                continue;
            }

            Debug.Log("[Questions] Déclencheur '" + declencheur.MotCle + "' -> rebond question " + rebond.IdQuestion);
            rebondsEnAttente.Enqueue(rebond);
        }
    }

    // Un meme mot-cle n'est note qu'une fois par question
    private void NoterDeclencheur(int idQuestion, DeclencheurJson declencheur)
    {
        string mot = declencheur.MotCle.Trim();
        foreach (S_TriggerLog deja in DeclencheursDetectes)
        {
            if (deja.IdQuestion == idQuestion && string.Equals(deja.MotCle, mot, StringComparison.OrdinalIgnoreCase))
                return;
        }

        DeclencheursDetectes.Add(new S_TriggerLog { IdQuestion = idQuestion, MotCle = mot, Points = declencheur.Points });
    }

    // Cherche une question par son identifiant dans TOUS les questionnaires du devoir
    // (la question de suivi d'un déclencheur peut être rangée dans un autre questionnaire)
    private QuestionJson TrouverQuestion(int idQuestion)
    {
        foreach (CatalogueJson catalogue in devoirActuel.Catalogues)
        {
            if (catalogue == null || catalogue.Questionnaires == null) continue;

            foreach (QuestionnaireJson questionnaire in catalogue.Questionnaires)
            {
                if (questionnaire == null || questionnaire.Questions == null) continue;

                foreach (QuestionJson question in questionnaire.Questions)
                {
                    if (question != null && question.IdQuestion == idQuestion)
                        return question;
                }
            }
        }
        return null;
    }

    // Plus de question : on coupe la dictée, la conclusion est dite, puis la sortie de la salle commence
    private void TerminerEntretien()
    {
        actif = false;

        if (controleur != null)
        {
            controleur.StopInterviewSpeech();
            controleur.DictationUpdated -= MettreAJourReponse;
            controleur.DictationStatusUpdated -= MettreAJourStatut;
            arretDictee = controleur.StopAnswerDictationAsync();

            // Conclusion dite par le dernier intervieweur (coupée si l'étudiant clique "End interview")
            if (intervieweur != null)
                DireConclusion(intervieweur);
        }

        if (labelQuestion != null)
            labelQuestion.text = "Interview finished.";
        if (labelStatut != null)
            labelStatut.text = "All questions were asked.";
        if (labelProgression != null)
            labelProgression.text = "Finished";
        if (barreProgression != null)
            barreProgression.style.width = Length.Percent(100f);
        if (boutonTerminer != null)
            boutonTerminer.SetEnabled(false); MettreAJourRepeter(false);
    }

    // Lit la conclusion (DialogueEntrevue.Conclusion), puis lance la scène de sortie si l'étudiant est encore là
    private async void DireConclusion(GameObject parleur)
    {
        int presentation = numeroPresentation;   // change si l'etudiant quitte ou clique "End interview"
        try
        {
            await controleur.SpeakForInterviewerAsync(parleur, DialogueEntrevue.Conclusion());
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Debug.LogWarning("[Questions] Conclusion non lue : " + ex.Message);
        }

        // Puis on raccompagne le candidat a la porte (ScenarioEntrevue), sauf s'il a deja quitte
        ScenarioEntrevue scenario = GetComponent<ScenarioEntrevue>();
        if (scenario != null && presentation == numeroPresentation)
            scenario.Sortie();
    }

    // ---------------- Repeter la question ----------------

    // Bouton "Repeat the question" : la réponse commencée est abandonnée, l'intervieweur relit la question
    // (avec une phrase de DialogueEntrevue.Repetition devant). Au plus MaxRepetitions fois par question.
    private async void RepeterQuestion()
    {
        if (!actif || traitementReponse || questionActuelle == null || repetitionsQuestion >= MaxRepetitions)
            return;

        repetitionsQuestion++;
        if (QuestionsPosees.Count > 0)
            QuestionsPosees[QuestionsPosees.Count - 1].NbRepetitions = repetitionsQuestion;

        int presentation = ++numeroPresentation;
        if (boutonTerminer != null) boutonTerminer.SetEnabled(false);
        MettreAJourRepeter(false);
        if (labelStatut != null) labelStatut.text = "Listen to the question again...";
        if (labelReponse != null) labelReponse.text = "Your recognized answer will appear here.";

        // La reponse commencee est abandonnee : l'etudiant repondra apres la relecture
        try
        {
            if (controleur != null)
                await controleur.StopAnswerDictationAsync();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[Questions] Arret de la dictee avant repetition : " + ex.Message);
        }
        await UniTask.SwitchToMainThread();
        if (!actif || presentation != numeroPresentation)
            return;

        if (controleur != null)
            controleur.StopInterviewSpeech();
        LireQuestionPuisEcouter(DialogueEntrevue.Repetition() + " " + questionActuelle.Texte, intervieweur, presentation);
    }

    // Active le bouton de répétition seulement pendant le tour de l'étudiant et s'il reste des répétitions
    private void MettreAJourRepeter(bool tourDeRepondre)
    {
        if (boutonRepeter == null) return;
        int reste = MaxRepetitions - repetitionsQuestion;
        boutonRepeter.SetEnabled(tourDeRepondre && actif && reste > 0);
        boutonRepeter.text = reste <= 0 ? "No more repeats for this question"
            : repetitionsQuestion == 0 ? "Repeat the question"
            : "Repeat again (" + reste + " left)";
    }

    // ---------------- Affichage ----------------

    // Texte reconnu en direct pendant que l'étudiant parle (événement DictationUpdated de S_Controler2)
    private void MettreAJourReponse(string texte)
    {
        if (labelReponse != null)
            labelReponse.text = string.IsNullOrWhiteSpace(texte) ? "No answer recognized." : texte;
    }

    // Message d'état de la reconnaissance vocale (événement DictationStatusUpdated de S_Controler2)
    private void MettreAJourStatut(string statut)
    {
        if (actif && labelStatut != null && !string.IsNullOrWhiteSpace(statut))
            labelStatut.text = statut;
    }

    // Affiche un message d'attente ou d'erreur à la place de la question
    private void AfficherEtat(string message)
    {
        if (labelQuestion != null) labelQuestion.text = "...";
        if (labelStatut != null) labelStatut.text = message;
        if (labelProgression != null) labelProgression.text = "Waiting";
        if (boutonTerminer != null) boutonTerminer.SetEnabled(false); MettreAJourRepeter(false);
    }

    // Ajoute le panneau "Your answer" dans la colonne de droite (créé par le code, pas besoin de toucher au UXML)
    private void CreerInterface()
    {
        VisualElement racine = document.rootVisualElement;

        labelQuestion = racine.Q<Label>("TexteQuestion");
        labelProgression = racine.Q<Label>("Progression");
        barreProgression = racine.Q<VisualElement>("BarreFill");

        VisualElement existant = racine.Q<VisualElement>("PanneauReponse");
        if (existant != null)
        {
            labelReponse = racine.Q<Label>("TexteReponse");
            labelStatut = racine.Q<Label>("StatutReponse");
            boutonTerminer = racine.Q<Button>("BoutonTerminerReponse");
            boutonRepeter = racine.Q<Button>("BoutonRepeterQuestion");
            return;
        }

        VisualElement avant = racine.Q<VisualElement>("BoutonEnregistrerVideo");
        if (avant == null)
            avant = racine.Q<VisualElement>("BoutonQuitter");
        if (avant == null || avant.parent == null) return;

        var panneau = new VisualElement();
        panneau.name = "PanneauReponse";
        panneau.AddToClassList("panneau");

        var titre = new Label("Your answer");
        titre.AddToClassList("panneau-titre");

        labelReponse = new Label("Your recognized answer will appear here.");
        labelReponse.name = "TexteReponse";
        labelReponse.AddToClassList("carte-label");
        labelReponse.style.whiteSpace = WhiteSpace.Normal;
        labelReponse.style.maxHeight = 56;
        labelReponse.style.overflow = Overflow.Hidden;

        labelStatut = new Label("");
        labelStatut.name = "StatutReponse";
        labelStatut.AddToClassList("carte-label");
        labelStatut.style.whiteSpace = WhiteSpace.Normal;
        labelStatut.style.marginTop = 6;

        boutonTerminer = new Button(TerminerReponse);
        boutonTerminer.name = "BoutonTerminerReponse";
        boutonTerminer.text = "Finish my answer";
        boutonTerminer.AddToClassList("bouton");
        boutonTerminer.style.marginTop = 8;
        boutonTerminer.SetEnabled(false); MettreAJourRepeter(false);

        panneau.Add(titre);
        panneau.Add(labelReponse);
        // "Repeat the question" : l'intervieweur relit la question (2 fois maximum par question)
        boutonRepeter = new Button(RepeterQuestion);
        boutonRepeter.name = "BoutonRepeterQuestion";
        boutonRepeter.text = "Repeat the question";
        boutonRepeter.AddToClassList("bouton-secondaire");
        boutonRepeter.style.marginTop = 8;
        boutonRepeter.SetEnabled(false);

        panneau.Add(labelStatut);
        panneau.Add(boutonRepeter);
        panneau.Add(boutonTerminer);

        avant.parent.Insert(avant.parent.IndexOf(avant), panneau);
    }

    // ---------------- Recherche d'un mot-clé dans la réponse ----------------
    // Compare des MOTS entiers (avant : "yes" était trouvé dans "yesterday", "art" dans "start").
    // Tolérant : majuscules, accents ("Irénée" = "Irenee"), ponctuation, pluriels
    // ("strength" trouve "strengths") et petites erreurs de la transcription ("comunication").
    // Un mot-clé de plusieurs mots ("team work") doit être dit dans le même ordre.
    private static class MotCle
    {
        public static bool Trouve(string reponse, string motCle)
        {
            string[] mots = Mots(reponse);
            string[] cle = Mots(motCle);
            if (mots.Length == 0 || cle.Length == 0)
                return false;

            for (int i = 0; i + cle.Length <= mots.Length; i++)
            {
                bool tous = true;
                for (int k = 0; k < cle.Length && tous; k++)
                    tous = Pareil(mots[i + k], cle[k]);
                if (tous)
                    return true;
            }
            return false;
        }

        private static bool Pareil(string mot, string cle)
        {
            if (mot == cle)
                return true;

            // pluriels et formes proches : strength -> strengths, communicate -> communicates
            if (cle.Length >= 4 && mot.StartsWith(cle) && mot.Length - cle.Length <= 3)
                return true;

            // petites erreurs de transcription, seulement pour les mots assez longs
            int permis = cle.Length >= 8 ? 2 : cle.Length >= 5 ? 1 : 0;
            return permis > 0 && Math.Abs(mot.Length - cle.Length) <= permis && Distance(mot, cle) <= permis;
        }

        private static string[] Mots(string texte)
        {
            if (string.IsNullOrEmpty(texte))
                return new string[0];

            string d = texte.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                    continue;                                  // enlève les accents
                sb.Append(char.IsLetterOrDigit(c) || c == '\'' ? c : ' ');
            }
            return sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        // nombre de lettres à changer pour passer d'un mot à l'autre
        private static int Distance(string a, string b)
        {
            var prec = new int[b.Length + 1];
            var cour = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++)
                prec[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cour[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cout = a[i - 1] == b[j - 1] ? 0 : 1;
                    cour[j] = Math.Min(Math.Min(cour[j - 1] + 1, prec[j] + 1), prec[j - 1] + cout);
                }
                var t = prec; prec = cour; cour = t;
            }
            return prec[b.Length];
        }
    }
}
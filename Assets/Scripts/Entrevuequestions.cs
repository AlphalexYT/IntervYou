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
    private int repetitionsQuestion;
    private const int MaxRepetitions = 2;

    private S_Controler2 controleur;
    private DevoirImporte devoirActuel;
    private QuestionnaireJson questionnaireActuel;
    private readonly Queue<QuestionJson> rebondsEnAttente = new Queue<QuestionJson>();
    private readonly HashSet<int> rebondsDejaProgrammes = new HashSet<int>();
    private int indexQuestion;
    // Questions de suivi (destination d'un déclencheur) : jamais posées dans l'ordre normal
    private readonly HashSet<int> idsRebond = new HashSet<int>();
    private int nbPrincipales;
    private int principalesPosees;
    private int numeroPresentation;
    private bool actif;
    private bool traitementReponse;
    private QuestionJson questionActuelle;
    private GameObject intervieweur;
    private string derniereReponse = "";   // pour choisir la petite reaction avant la question suivante
    private CancellationTokenSource lectureCts;
    private Task arretDictee = Task.CompletedTask;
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

    private void TerminerEntretien()
    {
        actif = false;

        if (controleur != null)
        {
            controleur.StopInterviewSpeech();
            controleur.DictationUpdated -= MettreAJourReponse;
            controleur.DictationStatusUpdated -= MettreAJourStatut;
            arretDictee = controleur.StopAnswerDictationAsync();

            // Conclusion dite par le dernier intervieweur (coupee si l'etudiant clique "Stop & export")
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

    private async void DireConclusion(GameObject parleur)
    {
        int presentation = numeroPresentation;   // change si l'etudiant quitte ou clique "Stop & export"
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

    private void MettreAJourReponse(string texte)
    {
        if (labelReponse != null)
            labelReponse.text = string.IsNullOrWhiteSpace(texte) ? "No answer recognized." : texte;
    }

    private void MettreAJourStatut(string statut)
    {
        if (actif && labelStatut != null && !string.IsNullOrWhiteSpace(statut))
            labelStatut.text = statut;
    }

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
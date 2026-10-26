using UnityEngine;
using UnityEngine.UIElements;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;

// Gère l'ENVIRONNEMENT de l'entrevue (la partie de Salim) :
// - affiche la vraie webcam de l'étudiant
// - fait réagir le niveau micro au vrai volume du son
// - gère le minuteur global de l'entrevue
// À attacher à l'objet EcranEntrevue.
public class EntrevueController2 : MonoBehaviour
{
   /* private VisualElement racine;

    // Webcam
    private WebCamTexture webcam;
    private RenderTexture webcamRT;
    private VisualElement zoneWebcam;

    // Micro
    private AudioClip micClip;
    private string micDevice;
    private VisualElement[] barresMicro;

    // Minuteur
    private Label labelTimer;
    private float tempsEcoule;
    private bool minuteurEnCours;

    private Label labelQuestion;
    private Label labelReponse;
    private Label labelStatutReponse;
    private Label labelProgression;
    private VisualElement barreProgression;
    private Button boutonTerminerReponse;

    private S_Controler controleurInterview;
    private DevoirImporte devoirActuel;
    private CatalogueJson catalogueActuel;
    private QuestionnaireJson questionnaireActuel;
    private readonly Queue<QuestionJson> rebondsEnAttente = new Queue<QuestionJson>();
    private readonly HashSet<int> rebondsDejaProgrammes = new HashSet<int>();
    private int indexQuestionOrdinaire;
    private int numeroPresentation;
    private bool entretienActif;
    private bool traitementReponse;
    private QuestionJson questionActuelle;
    private GameObject intervieweurActuel;
    private CancellationTokenSource lectureQuestionCts;
    private Task arretDicteeEnCours = Task.CompletedTask;

    private void OnEnable()
    {
        racine = GetComponent<UIDocument>().rootVisualElement;

        barresMicro = new VisualElement[5];
        for (int i = 0; i < 5; i++)
            barresMicro[i] = racine.Q<VisualElement>("Barre" + (i + 1));

        labelTimer = racine.Q<Label>("Timer");

        labelQuestion = racine.Q<Label>("TexteQuestion");
        labelReponse = racine.Q<Label>("TexteReponse");
        labelStatutReponse = racine.Q<Label>("StatutReponse");
        labelProgression = racine.Q<Label>("Progression");
        barreProgression = racine.Q<VisualElement>("BarreFill");
        boutonTerminerReponse = racine.Q<Button>("BoutonTerminerReponse");
        if (boutonTerminerReponse != null)
        {
            boutonTerminerReponse.clicked -= TerminerReponse;
            boutonTerminerReponse.clicked += TerminerReponse;
            boutonTerminerReponse.SetEnabled(false);
        }
    }

    // Appelée par NavigationEtudiant quand on entre dans l'entrevue.
    public void Demarrer()
    {
        Demarrer(TableauBordController.DevoirSelectionne);
    }

    public void Demarrer(DevoirImporte devoir)
    {
        ArreterEntretien();
        devoirActuel = devoir;
        tempsEcoule = 0f;
        minuteurEnCours = true;
        MettreAJourMinuteur();

        entretienActif = true;
        indexQuestionOrdinaire = 0;
        questionnaireActuel = ChoisirQuestionnaire(devoir);
        rebondsEnAttente.Clear();
        rebondsDejaProgrammes.Clear();
        questionActuelle = null;
        intervieweurActuel = null;

        if (questionnaireActuel == null)
        {
            AfficherEtatSansQuestion("Aucun questionnaire utilisable dans le devoir sélectionné.");
            return;
        }

        AfficherEtatSansQuestion("Préparation de la salle d'entrevue…");
        StartCoroutine(InitialiserQuestionnairesEtIntervieweurs());
    }

    // Appelée par NavigationEtudiant quand on quitte l'entrevue.
    public void ArreterMinuteur()
    {
        minuteurEnCours = false;
    }

    public void ArreterEntretien()
    {
        entretienActif = false;
        numeroPresentation++;
        traitementReponse = false;
        minuteurEnCours = false;

        if (lectureQuestionCts != null)
        {
            lectureQuestionCts.Cancel();
            lectureQuestionCts = null;
        }

        if (controleurInterview != null)
        {
            controleurInterview.StopInterviewSpeech();
            controleurInterview.DictationUpdated -= MettreAJourReponseReconnaissance;
            controleurInterview.DictationStatusUpdated -= MettreAJourStatutReconnaissance;
            arretDicteeEnCours = controleurInterview.StopAnswerDictationAsync();
        }

        if (boutonTerminerReponse != null)
            boutonTerminerReponse.SetEnabled(false);
    }

    private QuestionnaireJson ChoisirQuestionnaire(DevoirImporte devoir)
    {
        catalogueActuel = null;
        if (devoir?.Catalogues == null)
            return null;

        var candidats = new List<QuestionnaireCandidat>();
        foreach (CatalogueJson catalogue in devoir.Catalogues)
        {
            if (catalogue?.Questionnaires == null) continue;
            foreach (QuestionnaireJson questionnaire in catalogue.Questionnaires)
            {
                if (questionnaire?.Questions == null) continue;
                for (int i = 0; i < questionnaire.Questions.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(questionnaire.Questions[i]?.Texte))
                    {
                        candidats.Add(new QuestionnaireCandidat(catalogue, questionnaire));
                        break;
                    }
                }
            }
        }

        if (candidats.Count == 0)
            return null;

        QuestionnaireCandidat choix = candidats[UnityEngine.Random.Range(0, candidats.Count)];
        catalogueActuel = choix.Catalogue;
        return choix.Questionnaire;
    }

    private sealed class QuestionnaireCandidat
    {
        public readonly CatalogueJson Catalogue;
        public readonly QuestionnaireJson Questionnaire;

        public QuestionnaireCandidat(CatalogueJson catalogue, QuestionnaireJson questionnaire)
        {
            Catalogue = catalogue;
            Questionnaire = questionnaire;
        }
    }

    private IEnumerator InitialiserQuestionnairesEtIntervieweurs()
    {
        float attente = 0f;
        while (entretienActif && arretDicteeEnCours != null && !arretDicteeEnCours.IsCompleted)
            yield return null;

        // Let the TTS service process the queued stop for the previous attempt.
        yield return null;

        while (entretienActif && controleurInterview == null && attente < 20f)
        {
            controleurInterview = FindAnyObjectByType<S_Controler>();
            if (controleurInterview == null)
            {
                attente += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        if (!entretienActif) yield break;
        if (controleurInterview == null)
        {
            AfficherEtatSansQuestion("La salle 3D n'a pas terminé son chargement.");
            yield break;
        }

        controleurInterview.InitEntrevue();
        controleurInterview.DictationUpdated -= MettreAJourReponseReconnaissance;
        controleurInterview.DictationUpdated += MettreAJourReponseReconnaissance;
        controleurInterview.DictationStatusUpdated -= MettreAJourStatutReconnaissance;
        controleurInterview.DictationStatusUpdated += MettreAJourStatutReconnaissance;
        AfficherProchaineQuestionOrdinaire();
    }

    private void AfficherProchaineQuestionOrdinaire()
    {
        if (rebondsEnAttente.Count > 0)
        {
            QuestionJson rebond = rebondsEnAttente.Dequeue();
            AfficherQuestion(rebond, intervieweurActuel, true);
            return;
        }

        // Les déclencheurs ne sont réinitialisés qu'après le dernier rebond.
        rebondsDejaProgrammes.Clear();

        List<QuestionJson> questions = questionnaireActuel?.Questions;
        while (questions != null && indexQuestionOrdinaire < questions.Count)
        {
            QuestionJson question = questions[indexQuestionOrdinaire++];
            if (string.IsNullOrWhiteSpace(question?.Texte))
            {
                Debug.LogWarning("[Entrevue] Question JSON vide ignorée.");
                continue;
            }

            intervieweurActuel = controleurInterview != null
                ? controleurInterview.ChooseRandomInterviewer()
                : null;
            AfficherQuestion(question, intervieweurActuel, false);
            return;
        }

        TerminerEntretien();
    }

    private void AfficherQuestion(
        QuestionJson question,
        GameObject intervieweur,
        bool estRebond)
    {
        if (question == null || string.IsNullOrWhiteSpace(question.Texte))
        {
            AfficherProchaineQuestionOrdinaire();
            return;
        }

        questionActuelle = question;
        traitementReponse = false;
        int presentation = ++numeroPresentation;

        if (labelQuestion != null)
            labelQuestion.text = question.Texte;
        if (labelReponse != null)
            labelReponse.text = "La réponse reconnue apparaîtra ici.";
        if (labelStatutReponse != null)
            labelStatutReponse.text = "Lecture de la question…";
        if (labelProgression != null)
            labelProgression.text = estRebond
                ? $"Question de suivi · {indexQuestionOrdinaire}/{questionnaireActuel.Questions.Count}"
                : $"Question {indexQuestionOrdinaire}/{questionnaireActuel.Questions.Count}";
        if (barreProgression != null && questionnaireActuel.Questions.Count > 0)
        {
            float progression = (float)indexQuestionOrdinaire / questionnaireActuel.Questions.Count;
            barreProgression.style.width = Length.Percent(Mathf.Clamp01(progression) * 100f);
        }
        if (boutonTerminerReponse != null)
            boutonTerminerReponse.SetEnabled(false);

        controleurInterview?.StopInterviewSpeech();
        LireQuestionPuisDemarrerDictation(question.Texte, intervieweur, presentation);
    }

    private async void LireQuestionPuisDemarrerDictation(
        string texte,
        GameObject intervieweur,
        int presentation)
    {
        lectureQuestionCts?.Cancel();
        var cts = new CancellationTokenSource();
        lectureQuestionCts = cts;
        bool lectureReussie = false;
        bool erreurOperation = false;
        try
        {
            if (controleurInterview != null && intervieweur != null)
            {
                try
                {
                    await controleurInterview.SpeakForInterviewerAsync(
                        intervieweur, texte, cts.Token);
                    lectureReussie = true;
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Entrevue] Lecture TTS indisponible : " + ex.Message);
                }
            }
            else
            {
                Debug.LogWarning("[Entrevue] Intervieweur ou voix non configuré; question affichée sans lecture.");
            }

            await UniTask.SwitchToMainThread();
            if (!entretienActif || presentation != numeroPresentation)
                return;

            bool dictationDemarree = controleurInterview != null
                && controleurInterview.StartAnswerDictation();
            if (labelStatutReponse != null)
            {
                string erreurDictee = controleurInterview != null
                    ? controleurInterview.LastDictationError
                    : "Le contrôleur de reconnaissance vocale est absent.";
                if (!lectureReussie)
                {
                    labelStatutReponse.text = dictationDemarree
                        ? "Question affichée sans lecture vocale. Vous pouvez répondre, puis terminer votre réponse."
                        : "Lecture vocale et dictée indisponibles. " + (string.IsNullOrWhiteSpace(erreurDictee)
                            ? "Vous pouvez terminer la réponse sans déclencher de relance."
                            : erreurDictee);
                }
                else
                {
                    labelStatutReponse.text = dictationDemarree
                        ? "À vous de répondre. Cliquez sur Terminer ma réponse lorsque vous avez fini."
                        : "Dictée indisponible. " + (string.IsNullOrWhiteSpace(erreurDictee)
                            ? "Vous pouvez terminer la réponse sans déclencher de relance."
                            : erreurDictee);
                }
            }
            if (boutonTerminerReponse != null)
                boutonTerminerReponse.SetEnabled(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Debug.LogWarning("[Entrevue] Lecture TTS indisponible : " + ex.Message);
            erreurOperation = true;
        }
        finally
        {
            await UniTask.SwitchToMainThread();
            if (erreurOperation && entretienActif && presentation == numeroPresentation)
            {
                if (labelStatutReponse != null)
                    labelStatutReponse.text = "La question reste affichée, mais la lecture ou la dictée a échoué. Vous pouvez terminer la réponse.";
                if (boutonTerminerReponse != null)
                    boutonTerminerReponse.SetEnabled(true);
            }
            if (ReferenceEquals(lectureQuestionCts, cts))
                lectureQuestionCts = null;
            cts.Dispose();
        }
    }

    private void MettreAJourStatutReconnaissance(string statut)
    {
        if (entretienActif && labelStatutReponse != null && !string.IsNullOrWhiteSpace(statut))
            labelStatutReponse.text = statut;
    }

    private void MettreAJourReponseReconnaissance(string texte)
    {
        if (labelReponse != null)
            labelReponse.text = string.IsNullOrWhiteSpace(texte)
                ? "Aucune réponse reconnue."
                : texte;
    }

    private async void TerminerReponse()
    {
        if (!entretienActif || traitementReponse || questionActuelle == null)
            return;

        int presentation = numeroPresentation;
        traitementReponse = true;
        if (boutonTerminerReponse != null)
            boutonTerminerReponse.SetEnabled(false);
        if (labelStatutReponse != null)
            labelStatutReponse.text = "Traitement de la réponse…";

        string reponse = string.Empty;
        try
        {
            if (controleurInterview != null)
                reponse = await controleurInterview.StopAnswerDictationAsync();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[Entrevue] Erreur pendant l'arrêt de la dictée : " + ex.Message);
        }
        await UniTask.SwitchToMainThread();

        if (!entretienActif || presentation != numeroPresentation) return;
        if (labelReponse != null && string.IsNullOrWhiteSpace(reponse))
            labelReponse.text = "Aucune réponse reconnue.";

        AjouterRebondsDeclenches(reponse);
        AfficherProchaineQuestionOrdinaire();
    }

    private void AjouterRebondsDeclenches(string reponse)
    {
        if (string.IsNullOrWhiteSpace(reponse)
            || questionActuelle?.Declencheurs == null
            || devoirActuel?.Catalogues == null)
            return;

        foreach (DeclencheurJson declencheur in questionActuelle.Declencheurs)
        {
            if (declencheur == null
                || string.IsNullOrWhiteSpace(declencheur.MotCle)
                || reponse.IndexOf(declencheur.MotCle.Trim(), StringComparison.OrdinalIgnoreCase) < 0
                || declencheur.IdQuestionDestination <= 0
                || !rebondsDejaProgrammes.Add(declencheur.IdQuestionDestination))
                continue;

            QuestionJson destination = null;
            foreach (CatalogueJson catalogue in devoirActuel.Catalogues)
            {
                if (catalogue?.Questionnaires == null) continue;
                foreach (QuestionnaireJson questionnaire in catalogue.Questionnaires)
                {
                    destination = questionnaire?.Questions?.Find(
                        q => q != null && q.IdQuestion == declencheur.IdQuestionDestination);
                    if (destination != null) break;
                }
                if (destination != null) break;
            }
            if (destination != null && !string.IsNullOrWhiteSpace(destination.Texte))
                rebondsEnAttente.Enqueue(destination);
            else
                Debug.LogWarning(
                    $"[Entrevue] Destination de rebond {declencheur.IdQuestionDestination} absente du devoir importé.");
        }
    }

    private void TerminerEntretien()
    {
        entretienActif = false;
        if (controleurInterview != null)
        {
            controleurInterview.StopInterviewSpeech();
            controleurInterview.DictationUpdated -= MettreAJourReponseReconnaissance;
            controleurInterview.DictationStatusUpdated -= MettreAJourStatutReconnaissance;
            arretDicteeEnCours = controleurInterview.StopAnswerDictationAsync();
        }
        if (labelQuestion != null)
            labelQuestion.text = "Entretien terminé.";
        if (labelStatutReponse != null)
            labelStatutReponse.text = "Toutes les questions du questionnaire ont été posées.";
        if (labelProgression != null)
            labelProgression.text = "Terminé";
        if (barreProgression != null)
            barreProgression.style.width = Length.Percent(100f);
        if (boutonTerminerReponse != null)
            boutonTerminerReponse.SetEnabled(false);
        minuteurEnCours = false;
    }

    private void AfficherEtatSansQuestion(string message)
    {
        if (labelQuestion != null) labelQuestion.text = "…";
        if (labelStatutReponse != null) labelStatutReponse.text = message;
        if (labelProgression != null) labelProgression.text = "En attente";
        if (boutonTerminerReponse != null) boutonTerminerReponse.SetEnabled(false);
    }

    private void DemarrerWebcam()
    {
        zoneWebcam = racine.Q<VisualElement>("ZoneWebcam");
        Label texte = racine.Q<Label>("WebcamTexte");

        if (WebCamTexture.devices.Length == 0)
            return; // aucune caméra

        // On ne crée la webcam qu'UNE SEULE fois, puis on la réutilise.
        // (Recréer une webcam alors que l'ancienne tourne encore fait planter
        //  l'affichage, car une seule peut utiliser la caméra à la fois.)
        if (webcam == null)
        {
            webcam = new WebCamTexture();
            webcamRT = new RenderTexture(320, 240, 0);
        }

        if (!webcam.isPlaying)
            webcam.Play();

        if (zoneWebcam != null)
            zoneWebcam.style.backgroundImage = Background.FromRenderTexture(webcamRT);

        if (texte != null)
            texte.style.display = DisplayStyle.None;
    }

    private void DemarrerMicro()
    {
        if (Microphone.devices.Length == 0)
            return; // aucun micro

        // Si le micro enregistre déjà, on ne le redémarre pas.
        if (micDevice != null && Microphone.IsRecording(micDevice))
            return;

        micDevice = Microphone.devices[0];
        micClip = Microphone.Start(micDevice, true, 1, 44100);
    }

    private void Update()
    {
        // Webcam : on copie l'image de la caméra dans la texture affichée
        if (webcam != null && webcam.isPlaying && webcamRT != null)
            Graphics.Blit(webcam, webcamRT);

        // Micro : on calcule le volume et on allume les barres
        if (micClip != null && barresMicro != null)
        {
            float volume = VolumeMicro();

            for (int i = 0; i < barresMicro.Length; i++)
            {
                if (barresMicro[i] == null) continue;

                float seuil = (i + 1) / 5f;
                float hauteur = volume > seuil ? 20f : 6f;
                barresMicro[i].style.height = hauteur;
            }
        }

        // Minuteur global
        if (minuteurEnCours)
        {
            tempsEcoule += Time.deltaTime;
            MettreAJourMinuteur();
        }
    }

    private void MettreAJourMinuteur()
    {
        if (labelTimer == null) return;

        int minutes = Mathf.FloorToInt(tempsEcoule / 60f);
        int secondes = Mathf.FloorToInt(tempsEcoule % 60f);
        labelTimer.text = $"{minutes:00}:{secondes:00}";
    }

    private float VolumeMicro()
    {
        int position = Microphone.GetPosition(micDevice) - 128;
        if (position < 0) return 0f;

        float[] echantillons = new float[128];
        micClip.GetData(echantillons, position);

        float somme = 0f;
        foreach (float e in echantillons)
            somme += e * e;

        return Mathf.Sqrt(somme / echantillons.Length) * 10f;
    }

    private void OnDisable()
    {
        ArreterEntretien();

        if (webcam != null && webcam.isPlaying)
            webcam.Stop();

        if (micDevice != null && Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);
    }*/
}

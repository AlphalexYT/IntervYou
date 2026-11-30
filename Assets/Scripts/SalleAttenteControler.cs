using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Waiting room:
// - summary of the assignment chosen in the dashboard (title, chips) and its glossary
// - "Practice" panel: mic level + Record / Play so the student can hear himself
// - "Start interview" only with an assignment AND a camera
// On the EcranSalleAttente object. NavigationEtudiant calls Rafraichir() and ArreterPratique().
public class SalleAttenteControler : MonoBehaviour
{
    // Read by EntrevueController when it saves the attempt
    public int idQuestionnaire = 1;

    // Max length of a practice recording (seconds)
    [SerializeField] private int dureeMaxEnregistrement = 30;

    private const int Frequence = 44100;
    private static readonly Color Rouge = new Color(0.75f, 0.22f, 0.17f);
    private static readonly Color BleuBarre = new Color(0.21f, 0.36f, 0.55f);

    private VisualElement racine;
    private Button boutonCommencer;
    private Label messageCommencer;
    private float prochaineVerif;

    // --- Practice (mic + playback) ---
    private string micDevice;
    private AudioClip clipMicro;      // mic clip in use (level loop or recording)
    private AudioClip clipPratique;   // last recording, ready to play
    private AudioSource sourceAudio;
    private bool pratiqueActive;
    private bool enregistrement;
    private bool lectureEnCours;
    private float debutEnregistrement;
    private Button boutonEnregistrer;
    private Button boutonEcouter;
    private Label etatPratique;
    private readonly VisualElement[] barres = new VisualElement[5];
    private readonly float[] echantillons = new float[128];

    // Also used by NavigationEtudiant. Returns "" when the interview can start.
    public static string RaisonBlocage()
    {
        if (TableauBordController.DevoirSelectionne == null)
            return "Choose an assignment in the Dashboard before starting the interview.";
        if (WebCamTexture.devices.Length == 0)
            return "No camera detected. Connect a camera to start the interview.";
        return "";
    }

    private void OnDisable()
    {
        ArreterPratique();
    }

    // Called by NavigationEtudiant each time we enter the waiting room
    public void Rafraichir()
    {
        if (racine == null)
            Initialiser();

        DevoirImporte devoir = TableauBordController.DevoirSelectionne;
        racine.Q<Label>("FilDevoir").text = devoir != null ? "Waiting room  >  " + devoir.NomDevoir : "Waiting Room";
        RemplirEnTete(devoir);
        RemplirGlossaire(devoir);
        MettreAJourBoutonCommencer();
        DemarrerPratique();
    }

    // Once: buttons, the message above "Start interview", the 5 mic level bars
    private void Initialiser()
    {
        racine = GetComponent<UIDocument>().rootVisualElement;

        boutonCommencer = racine.Q<Button>("BoutonCommencerEntrevue");
        messageCommencer = new Label();
        messageCommencer.AddToClassList("sa-message-cta");
        boutonCommencer.parent.Insert(boutonCommencer.parent.IndexOf(boutonCommencer), messageCommencer);

        boutonEnregistrer = racine.Q<Button>("BoutonPratiqueEnregistrer");
        boutonEcouter = racine.Q<Button>("BoutonPratiqueEcouter");
        etatPratique = racine.Q<Label>("EtatPratique");
        boutonEnregistrer.clicked += CliqueEnregistrer;
        boutonEcouter.clicked += CliqueEcouter;

        VisualElement zone = racine.Q("NiveauMicroSalle");
        zone.Clear();
        for (int i = 0; i < barres.Length; i++)
        {
            var barre = new VisualElement();
            barre.style.width = 6;
            barre.style.height = 6;
            barre.style.marginRight = 3;
            barre.style.backgroundColor = BleuBarre;
            barre.style.borderTopLeftRadius = 2; barre.style.borderTopRightRadius = 2;
            barre.style.borderBottomLeftRadius = 2; barre.style.borderBottomRightRadius = 2;
            zone.Add(barre);
            barres[i] = barre;
        }

        sourceAudio = gameObject.AddComponent<AudioSource>();
        sourceAudio.playOnAwake = false;
        sourceAudio.spatialBlend = 0f; // 2D sound
    }

    // Device status under the button + button enabled only when nothing blocks
    private void MettreAJourBoutonCommencer()
    {
        bool camera = WebCamTexture.devices.Length > 0;
        bool micro = Microphone.devices.Length > 0;
        Label etatCamera = racine.Q<Label>("EtatCamera");
        etatCamera.text = camera ? "Camera ready" : "No camera";
        etatCamera.EnableInClassList("sa-appareil-absent", !camera);
        Label etatMicro = racine.Q<Label>("EtatMicro");
        etatMicro.text = micro ? "Microphone ready" : "No microphone";
        etatMicro.EnableInClassList("sa-appareil-absent", !micro);

        string raison = RaisonBlocage();
        boutonCommencer.SetEnabled(raison == "");
        messageCommencer.text = raison;
        messageCommencer.style.display = raison == "" ? DisplayStyle.None : DisplayStyle.Flex;
    }

    // ---------------- Interview summary (title + chips over the 3D reception) ----------------

    private void RemplirEnTete(DevoirImporte devoir)
    {
        var questionnaires = new List<QuestionnaireJson>();
        string niveau = "";
        if (devoir != null)
            foreach (CatalogueJson c in devoir.Catalogues)
            {
                if (c?.Questionnaires == null) continue;
                if (string.IsNullOrEmpty(niveau)) niveau = c.NomNiveau;
                foreach (QuestionnaireJson q in c.Questionnaires)
                    if (q?.Questions != null && q.Questions.Count > 0) questionnaires.Add(q);
            }

        racine.Q<Label>("TitreQuestionnaire").text = devoir == null ? "Choose an assignment in the Dashboard"
            : questionnaires.Count == 1 ? questionnaires[0].Titre
            : devoir.NomDevoir;

        VisualElement pastilles = racine.Q("PastillesEntrevue");
        pastilles.Clear();
        if (devoir == null) return;

        if (!string.IsNullOrEmpty(niveau)) AjouterPastille(pastilles, niveau);
        GroupeJson groupe = ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir);
        if (groupe != null) AjouterPastille(pastilles, groupe.Nom);

        // Main questions (follow-up questions only come when a keyword is said)
        int principales = 0;
        foreach (QuestionnaireJson q in questionnaires)
        {
            var suivis = new HashSet<int>();
            foreach (QuestionJson x in q.Questions)
                if (x?.Declencheurs != null)
                    foreach (DeclencheurJson d in x.Declencheurs)
                        if (d != null && d.IdQuestionDestination > 0) suivis.Add(d.IdQuestionDestination);
            int n = 0;
            foreach (QuestionJson x in q.Questions)
                if (x != null && !string.IsNullOrWhiteSpace(x.Texte) && !suivis.Contains(x.IdQuestion)) n++;
            principales = Mathf.Max(principales, n);
        }
        if (questionnaires.Count > 1)
            AjouterPastille(pastilles, "1 of " + questionnaires.Count + " questionnaires");
        if (principales > 0)
        {
            AjouterPastille(pastilles, principales + " question" + (principales > 1 ? "s" : "") + " + follow-ups");
            AjouterPastille(pastilles, "About " + Mathf.Max(3, Mathf.CeilToInt(principales * 1.5f)) + " minutes");
        }
        AjouterPastille(pastilles, "Camera and voice recorded");
    }

    private static void AjouterPastille(VisualElement parent, string texte)
    {
        var p = new Label(texte);
        p.AddToClassList("sa-pastille");
        parent.Add(p);
    }

    // ---------------- Glossary ----------------

    private void RemplirGlossaire(DevoirImporte devoir)
    {
        VisualElement liste = racine.Q("ListeGlossaire");
        liste.Clear();

        List<MotGlossaireJson> mots = TableauBordController.GlossaireDe(devoir);
        if (devoir == null || mots.Count == 0)
        {
            Label vide = new Label(devoir == null ? "Choose a work in the Dashboard to see its glossary."
                : "No glossary for this work. Import the teacher's file again from the Dashboard.");
            vide.AddToClassList("sa-mot-vide");
            vide.style.whiteSpace = WhiteSpace.Normal;
            liste.Add(vide);
            return;
        }

        // One card per word: the full definition opens on click
        foreach (MotGlossaireJson m in mots)
        {
            var carte = new VisualElement();
            carte.AddToClassList("sa-mot");
            Label mot = new Label(m.Mot);
            mot.AddToClassList("sa-mot-titre");
            Label definition = new Label(m.Definition);
            definition.AddToClassList("sa-mot-definition");
            carte.Add(mot);
            carte.Add(definition);
            carte.RegisterCallback<ClickEvent>(evt => carte.ToggleInClassList("sa-mot-ouvert"));
            liste.Add(carte);
        }
    }

    // ---------------- Practice: mic ----------------

    // Starts the mic (level meter) when the student enters the waiting room
    private void DemarrerPratique()
    {
        if (pratiqueActive) return;
        clipPratique = null;

        if (Microphone.devices.Length == 0)
        {
            micDevice = null;
            Etat("No microphone detected.");
        }
        else
        {
            micDevice = Microphone.devices[0];
            DemarrerNiveauMicro();
            pratiqueActive = true;
            Etat("Say the glossary words out loud, then listen to yourself.");
        }
        MettreAJourBoutons();
    }

    // Called by NavigationEtudiant when leaving the waiting room (frees the mic for the interview)
    public void ArreterPratique()
    {
        ArreterLecture();
        if (micDevice != null && Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);

        enregistrement = false;
        pratiqueActive = false;
        clipMicro = null;
        if (racine == null) return;
        foreach (VisualElement b in barres)
            b.style.height = 6;
        MettreAJourBoutons();
    }

    // Short looping mic buffer, only used for the level bars
    private void DemarrerNiveauMicro()
    {
        if (Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);
        clipMicro = Microphone.Start(micDevice, true, 1, Frequence);
        enregistrement = false;
    }

    // ---------------- Practice: record / play ----------------

    private void CliqueEnregistrer()
    {
        if (!pratiqueActive) DemarrerPratique();
        if (micDevice == null) return;
        if (enregistrement)
        {
            TerminerEnregistrement();
            return;
        }

        ArreterLecture();
        Microphone.End(micDevice);
        clipMicro = Microphone.Start(micDevice, false, dureeMaxEnregistrement, Frequence);
        enregistrement = true;
        debutEnregistrement = Time.time;
        Etat("Recording... speak now.");
        MettreAJourBoutons();
    }

    private void TerminerEnregistrement()
    {
        if (!enregistrement) return;

        // Position BEFORE End() (End resets it). If the max length was reached, take the whole clip.
        int position = Microphone.IsRecording(micDevice) ? Microphone.GetPosition(micDevice) : clipMicro.samples;
        Microphone.End(micDevice);
        enregistrement = false;

        if (clipMicro != null && position > 0)
        {
            float[] donnees = new float[position * clipMicro.channels];
            clipMicro.GetData(donnees, 0);
            clipPratique = AudioClip.Create("Practice", position, clipMicro.channels, clipMicro.frequency, false);
            clipPratique.SetData(donnees, 0);
            Etat("Recording ready (" + ((float)position / clipMicro.frequency).ToString("0.0") + " s). Click Play to listen to yourself.");
        }
        else
            Etat("Nothing was recorded. Try again.");

        DemarrerNiveauMicro();
        MettreAJourBoutons();
    }

    private void CliqueEcouter()
    {
        if (lectureEnCours)
        {
            ArreterLecture();
            Etat("Playback stopped.");
        }
        else
        {
            if (enregistrement) TerminerEnregistrement();
            if (clipPratique == null) return;
            sourceAudio.clip = clipPratique;
            sourceAudio.Play();
            lectureEnCours = true;
            Etat("Playing your recording...");
        }
        MettreAJourBoutons();
    }

    private void ArreterLecture()
    {
        if (sourceAudio != null && sourceAudio.isPlaying)
            sourceAudio.Stop();
        lectureEnCours = false;
    }

    // ---------------- Practice: display ----------------

    private void Etat(string texte) => etatPratique.text = texte;

    private void MettreAJourBoutons()
    {
        boutonEnregistrer.text = enregistrement ? "Stop" : "Record";
        boutonEnregistrer.style.backgroundColor = enregistrement ? new StyleColor(Rouge) : new StyleColor(StyleKeyword.Null); // Null = USS color
        boutonEnregistrer.SetEnabled(micDevice != null);
        boutonEcouter.text = lectureEnCours ? "Stop" : "Play";
        boutonEcouter.SetEnabled(clipPratique != null && !enregistrement);
    }

    private void Update()
    {
        if (racine == null) return;

        // A camera can be plugged in while the student waits: check again every second
        if (Time.unscaledTime >= prochaineVerif)
        {
            prochaineVerif = Time.unscaledTime + 1f;
            MettreAJourBoutonCommencer();
        }

        if (!pratiqueActive || micDevice == null) return;

        if (enregistrement)
        {
            if (!Microphone.IsRecording(micDevice))
                TerminerEnregistrement(); // max length reached: the mic stopped by itself
            else
                boutonEnregistrer.text = "Stop (" + Mathf.FloorToInt(Time.time - debutEnregistrement) + " s / " + dureeMaxEnregistrement + " s)";
        }

        // End of playback
        if (lectureEnCours && !sourceAudio.isPlaying)
        {
            lectureEnCours = false;
            Etat("Done. Record again or play it back.");
            MettreAJourBoutons();
        }

        // Mic level bars
        float volume = VolumeMicro();
        for (int i = 0; i < barres.Length; i++)
            barres[i].style.height = volume > (i + 1) / 5f ? 20f : 6f;
    }

    private float VolumeMicro()
    {
        if (clipMicro == null || !Microphone.IsRecording(micDevice)) return 0f;
        int position = Microphone.GetPosition(micDevice) - echantillons.Length;
        if (position < 0 || position + echantillons.Length > clipMicro.samples) return 0f;

        clipMicro.GetData(echantillons, position);
        float somme = 0f;
        foreach (float e in echantillons)
            somme += e * e;
        return Mathf.Sqrt(somme / echantillons.Length) * 10f;
    }
}

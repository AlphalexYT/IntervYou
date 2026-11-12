using UnityEngine;
using UnityEngine.UIElements;
using System.Collections;
using System.Collections.Generic;

// Waiting room:
// - shows the glossary of the work selected in the dashboard
// - "Practice" panel: mic level + Record / Play so the student can hear himself
// Attach to the EcranSalleAttente object.
public class SalleAttenteControler : MonoBehaviour
{
    // Read by EntrevueController (questions from the database)
    public int idQuestionnaire = 1;

    // Max length of a practice recording (seconds)
    [SerializeField] private int dureeMaxEnregistrement = 30;

    private const int Frequence = 44100;
    private static readonly Color rouge = new Color(0.75f, 0.22f, 0.17f);
    private static readonly Color bleuBarre = new Color(0.21f, 0.36f, 0.55f);

    private UIDocument document;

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
    private VisualElement[] barres;
    private bool boutonsBranches;

    // Bouton "Start interview" : seulement avec un devoir choisi ET une caméra branchée
    private Button boutonCommencer;
    private Label messageCommencer;
    private float prochaineVerif;

    // Utilisé aussi par NavigationEtudiant (double sécurité). Renvoie "" si on peut commencer.
    public static string RaisonBlocage()
    {
        if (TableauBordController.DevoirSelectionne == null)
            return "Choose an assignment in the Dashboard before starting the interview.";
        if (WebCamTexture.devices.Length == 0)
            return "No camera detected. Connect a camera to start the interview.";
        return "";
    }

    private void OnEnable()
    {
        document = GetComponent<UIDocument>();
        StartCoroutine(RemplirQuandPret());
    }

    private void OnDisable()
    {
        ArreterPratique();
    }

    private IEnumerator RemplirQuandPret()
    {
        // On some PCs rootVisualElement is still null at first: wait
        while (document.rootVisualElement == null)
            yield return null;

        RemplirContenu();
        BrancherPratique();
    }

    // Called by NavigationEtudiant each time we enter the waiting room
    public void Rafraichir()
    {
        RemplirContenu();
        DemarrerPratique();
    }

    private void RemplirContenu()
    {
        if (document == null) document = GetComponent<UIDocument>();
        if (document == null || document.rootVisualElement == null) return;

        VisualElement racine = document.rootVisualElement;
        DevoirImporte devoir = TableauBordController.DevoirSelectionne;

        // Work name in the banner
        Label fil = racine.Q<Label>("FilDevoir");
        if (fil != null)
            fil.text = devoir != null ? "Waiting room  >  " + devoir.NomDevoir : "Waiting Room";

        RemplirEnTete(racine, devoir);
        RemplirGlossaire(racine, devoir);
        MettreAJourBoutonCommencer();
    }

    private void MettreAJourBoutonCommencer()
    {
        if (document == null || document.rootVisualElement == null) return;

        if (boutonCommencer == null)
            boutonCommencer = document.rootVisualElement.Q<Button>("BoutonCommencerEntrevue");
        if (boutonCommencer == null) return;

        // Petit message juste au-dessus du bouton (créé par le code)
        if (messageCommencer == null && boutonCommencer.parent != null)
        {
            messageCommencer = new Label();
            messageCommencer.AddToClassList("sa-message-cta");
            boutonCommencer.parent.Insert(boutonCommencer.parent.IndexOf(boutonCommencer), messageCommencer);
        }

        // État des appareils sous le bouton
        bool camera = WebCamTexture.devices.Length > 0;
        bool micro = Microphone.devices.Length > 0;
        Label etatCamera = document.rootVisualElement.Q<Label>("EtatCamera");
        if (etatCamera != null)
        {
            etatCamera.text = camera ? "Camera ready" : "No camera";
            etatCamera.EnableInClassList("sa-appareil-absent", !camera);
        }
        Label etatMicro = document.rootVisualElement.Q<Label>("EtatMicro");
        if (etatMicro != null)
        {
            etatMicro.text = micro ? "Microphone ready" : "No microphone";
            etatMicro.EnableInClassList("sa-appareil-absent", !micro);
        }

        string raison = RaisonBlocage();
        boutonCommencer.SetEnabled(raison == "");
        if (messageCommencer != null)
        {
            messageCommencer.text = raison;
            messageCommencer.style.display = raison == "" ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }

    // ---------------- Interview summary (title + chips over the 3D reception) ----------------

    private void RemplirEnTete(VisualElement racine, DevoirImporte devoir)
    {
        var questionnaires = new List<QuestionnaireJson>();
        string niveau = "";
        if (devoir != null && devoir.Catalogues != null)
            foreach (CatalogueJson c in devoir.Catalogues)
            {
                if (c == null || c.Questionnaires == null) continue;
                if (string.IsNullOrEmpty(niveau)) niveau = c.NomNiveau;
                foreach (QuestionnaireJson q in c.Questionnaires)
                    if (q != null && q.Questions != null && q.Questions.Count > 0) questionnaires.Add(q);
            }

        Label titre = racine.Q<Label>("TitreQuestionnaire");
        if (titre != null)
            titre.text = devoir == null ? "Choose an assignment in the Dashboard"
                : questionnaires.Count == 1 ? questionnaires[0].Titre
                : devoir.NomDevoir;

        VisualElement pastilles = racine.Q<VisualElement>("PastillesEntrevue");
        if (pastilles == null) return;
        pastilles.Clear();
        if (devoir == null) return;

        if (!string.IsNullOrEmpty(niveau)) AjouterPastille(pastilles, niveau);
        GroupeJson groupe = ChoixGroupeEtudiant.Lire(SessionEtudiant.Id, devoir);
        if (groupe != null) AjouterPastille(pastilles, groupe.Nom);

        // Questions principales (les questions de suivi ne viennent que si un mot-clé est dit)
        int principales = 0;
        foreach (QuestionnaireJson q in questionnaires)
        {
            var suivis = new HashSet<int>();
            foreach (QuestionJson x in q.Questions)
                if (x != null && x.Declencheurs != null)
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

    private void RemplirGlossaire(VisualElement racine, DevoirImporte devoir)
    {
        VisualElement liste = racine.Q<VisualElement>("ListeGlossaire");
        if (liste == null)
        {
            Debug.LogWarning("[WAITING] 'ListeGlossaire' not found in the UXML.");
            return;
        }

        liste.Clear();

        if (devoir == null)
        {
            liste.Add(CreerMessage("Choose a work in the Dashboard to see its glossary."));
            return;
        }

        List<MotGlossaireJson> mots = TableauBordController.GlossaireDe(devoir);
        Debug.Log("[WAITING] Glossary of '" + devoir.NomDevoir + "' : " + mots.Count + " word(s)");

        if (mots.Count == 0)
        {
            liste.Add(CreerMessage("No glossary for this work. Import the teacher's file again from the Dashboard."));
            return;
        }

        foreach (MotGlossaireJson m in mots)
        {
            // Une carte par mot : la définition complète s'ouvre au clic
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

    private Label CreerMessage(string texte)
    {
        Label label = new Label(texte);
        label.AddToClassList("sa-mot-vide");
        label.style.whiteSpace = WhiteSpace.Normal;
        return label;
    }

    // ---------------- Practice: setup ----------------

    // Connects the buttons and creates the 5 mic level bars (once)
    private void BrancherPratique()
    {
        if (boutonsBranches || document == null || document.rootVisualElement == null) return;

        VisualElement racine = document.rootVisualElement;

        boutonEnregistrer = racine.Q<Button>("BoutonPratiqueEnregistrer");
        boutonEcouter = racine.Q<Button>("BoutonPratiqueEcouter");
        etatPratique = racine.Q<Label>("EtatPratique");

        if (boutonEnregistrer != null) boutonEnregistrer.clicked += CliqueEnregistrer;
        if (boutonEcouter != null) boutonEcouter.clicked += CliqueEcouter;

        VisualElement zone = racine.Q<VisualElement>("NiveauMicroSalle");
        if (zone != null)
        {
            zone.Clear();
            barres = new VisualElement[5];
            for (int i = 0; i < barres.Length; i++)
            {
                var barre = new VisualElement();
                barre.style.width = 6;
                barre.style.height = 6;
                barre.style.marginRight = 3;
                barre.style.backgroundColor = bleuBarre;
                barre.style.borderTopLeftRadius = 2;
                barre.style.borderTopRightRadius = 2;
                barre.style.borderBottomLeftRadius = 2;
                barre.style.borderBottomRightRadius = 2;
                zone.Add(barre);
                barres[i] = barre;
            }
        }

        boutonsBranches = true;
        MettreAJourBoutons();
    }

    // Starts the mic (level meter) when the student enters the waiting room
    private void DemarrerPratique()
    {
        BrancherPratique();
        if (pratiqueActive) return;

        clipPratique = null;

        if (Microphone.devices.Length == 0)
        {
            micDevice = null;
            Etat("No microphone detected.");
            MettreAJourBoutons();
            return;
        }

        micDevice = Microphone.devices[0];
        DemarrerNiveauMicro();
        pratiqueActive = true;

        Etat("Say the glossary words out loud, then listen to yourself.");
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

        if (barres != null)
            foreach (VisualElement b in barres)
                if (b != null) b.style.height = 6;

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

            float secondes = (float)position / clipMicro.frequency;
            Etat("Recording ready (" + secondes.ToString("0.0") + " s). Click Play to listen to yourself.");
        }
        else
        {
            Etat("Nothing was recorded. Try again.");
        }

        DemarrerNiveauMicro();
        MettreAJourBoutons();
    }

    private void CliqueEcouter()
    {
        if (sourceAudio == null)
        {
            sourceAudio = gameObject.AddComponent<AudioSource>();
            sourceAudio.playOnAwake = false;
            sourceAudio.spatialBlend = 0f; // 2D sound
        }

        if (lectureEnCours)
        {
            ArreterLecture();
            Etat("Playback stopped.");
            MettreAJourBoutons();
            return;
        }

        if (enregistrement) TerminerEnregistrement();
        if (clipPratique == null) return;

        sourceAudio.clip = clipPratique;
        sourceAudio.Play();
        lectureEnCours = true;

        Etat("Playing your recording...");
        MettreAJourBoutons();
    }

    private void ArreterLecture()
    {
        if (sourceAudio != null && sourceAudio.isPlaying)
            sourceAudio.Stop();
        lectureEnCours = false;
    }

    // ---------------- Practice: display ----------------

    private void Etat(string texte)
    {
        if (etatPratique != null)
            etatPratique.text = texte;
    }

    private void MettreAJourBoutons()
    {
        if (boutonEnregistrer != null)
        {
            boutonEnregistrer.text = enregistrement ? "Stop" : "Record";
            boutonEnregistrer.style.backgroundColor = enregistrement
                ? new StyleColor(rouge)
                : new StyleColor(StyleKeyword.Null);   // back to the USS color
            boutonEnregistrer.SetEnabled(micDevice != null);
        }

        if (boutonEcouter != null)
        {
            boutonEcouter.text = lectureEnCours ? "Stop" : "Play";
            boutonEcouter.SetEnabled(clipPratique != null && !enregistrement);
        }
    }

    private void Update()
    {
        // Une caméra peut être branchée pendant que l'étudiant attend : on revérifie chaque seconde
        if (Time.unscaledTime >= prochaineVerif)
        {
            prochaineVerif = Time.unscaledTime + 1f;
            MettreAJourBoutonCommencer();
        }

        if (!pratiqueActive || micDevice == null) return;

        // Max length reached: the mic stops by itself
        if (enregistrement && !Microphone.IsRecording(micDevice))
            TerminerEnregistrement();

        // Recording time on the button
        if (enregistrement && boutonEnregistrer != null)
        {
            int s = Mathf.FloorToInt(Time.time - debutEnregistrement);
            boutonEnregistrer.text = "Stop (" + s + " s / " + dureeMaxEnregistrement + " s)";
        }

        // End of playback
        if (lectureEnCours && sourceAudio != null && !sourceAudio.isPlaying)
        {
            lectureEnCours = false;
            Etat("Done. Record again or play it back.");
            MettreAJourBoutons();
        }

        // Mic level bars
        if (barres != null && clipMicro != null)
        {
            float volume = VolumeMicro();
            for (int i = 0; i < barres.Length; i++)
            {
                if (barres[i] == null) continue;
                float seuil = (i + 1) / 5f;
                barres[i].style.height = volume > seuil ? 20f : 6f;
            }
        }
    }

    private float VolumeMicro()
    {
        if (!Microphone.IsRecording(micDevice)) return 0f;

        int position = Microphone.GetPosition(micDevice) - 128;
        if (position < 0 || position + 128 > clipMicro.samples) return 0f;

        float[] echantillons = new float[128];
        clipMicro.GetData(echantillons, position);

        float somme = 0f;
        foreach (float e in echantillons)
            somme += e * e;

        return Mathf.Sqrt(somme / echantillons.Length) * 10f;
    }
}
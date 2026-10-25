using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

// Gère l'ENVIRONNEMENT de l'entrevue (la partie de Salim) :
// - affiche la vraie webcam de l'étudiant
// - fait réagir le niveau micro au vrai volume du son
// - gère le minuteur global de l'entrevue
// - bouton "Enregistrer la vidéo" + fenêtre de confirmation quand on quitte
// À attacher à l'objet EcranEntrevue.
public class EntrevueController : MonoBehaviour
{
    // Qualité de la vidéo (modifiable dans l'inspecteur)
    [SerializeField] private int largeurVideo = 1280;
    [SerializeField] private int hauteurVideo = 720;
    [SerializeField] private int imagesParSeconde = 24;

    // Coche cette case si la partie "écran" de la vidéo est à l'envers
    [SerializeField] private bool inverserImageEcran = false;

    private VisualElement racine;

    // Webcam
    private WebCamTexture webcam;
    private RenderTexture webcamRT;
    private VisualElement zoneWebcam;

    // Micro (un petit tampon de 10 secondes qui tourne en boucle)
    private AudioClip micClip;
    private string micDevice;
    private VisualElement[] barresMicro;

    // Minuteur
    private Label labelTimer;
    private float tempsEcoule;
    private bool minuteurEnCours;

    // Enregistrement de la vidéo
    private EnregistreurVideo enregistreur;
    private CaptureAudioJeu audioJeu;
    private Button boutonEnregistrer;
    private string dernierTexteBouton = "";
    private Color dernierCouleurBouton;
    private bool erreurAffichee;

    // Tentatives (historique) : la vidéo se termine parfois APRÈS qu'on ait quitté l'entrevue
    private class LienVideo
    {
        public EnregistreurVideo enregistreur;
        public int idTentative;
    }
    private TentativeService tentativeService;
    private readonly List<LienVideo> liensEnAttente = new List<LienVideo>();

    // Fenêtre de confirmation
    private VisualElement popup;

    // Couleurs
    private static readonly Color rouge = new Color(0.75f, 0.22f, 0.17f);
    private static readonly Color rougeFonce = new Color(0.45f, 0.10f, 0.10f);
    private static readonly Color vert = new Color(0.15f, 0.55f, 0.30f);
    private static readonly Color gris = new Color(0.45f, 0.48f, 0.52f);
    private static readonly Color marine = new Color(0.12f, 0.23f, 0.40f);

    // Chemin de la dernière vidéo terminée (vide si aucune)
    public string CheminVideo
    {
        get
        {
            if (enregistreur != null && enregistreur.EtatActuel == EnregistreurVideo.Statut.Termine)
                return enregistreur.FichierFinal;
            return "";
        }
    }

    private void OnEnable()
    {
        StartCoroutine(InitialiserQuandPret());
    }

    // Sur certains PC, rootVisualElement est encore null dans OnEnable : on attend
    private IEnumerator InitialiserQuandPret()
    {
        UIDocument document = GetComponent<UIDocument>();
        while (document.rootVisualElement == null)
            yield return null;

        Initialiser();
    }

    private void Initialiser()
    {
        racine = GetComponent<UIDocument>().rootVisualElement;

        barresMicro = new VisualElement[5];
        for (int i = 0; i < 5; i++)
            barresMicro[i] = racine.Q<VisualElement>("Barre" + (i + 1));

        labelTimer = racine.Q<Label>("Timer");

        CreerBoutonEnregistrer();
    }

    // Appelée par NavigationEtudiant quand on entre dans l'entrevue.
    public void Demarrer()
    {
        if (racine == null)
            Initialiser(); // au cas où l'écran n'était pas encore prêt

        enregistreur = null; // nouvelle entrevue = nouvel enregistrement
        erreurAffichee = false;

        DemarrerWebcam();
        DemarrerMicro();
        PreparerAudioJeu();

        tempsEcoule = 0f;
        minuteurEnCours = true;
        MettreAJourMinuteur();
    }

    // Appelée par NavigationEtudiant quand on quitte l'entrevue.
    public void ArreterMinuteur()
    {
        bool entrevueEtaitEnCours = minuteurEnCours;
        minuteurEnCours = false;

        // Si on quitte en plein enregistrement, on sauvegarde quand même la vidéo
        if (enregistreur != null && enregistreur.EtatActuel == EnregistreurVideo.Statut.EnCours)
            enregistreur.Arreter();

        // On garde une trace de cette tentative dans la base (page History)
        if (entrevueEtaitEnCours)
            EnregistrerTentative();

        ArreterCaptures();
        FermerPopup();
    }

    // Appelée quand l'étudiant clique sur "Quitter l'entrevue".
    // On lui demande confirmation selon l'état de la vidéo, puis on appelle "quitter".
    public void DemanderQuitter(System.Action quitter)
    {
        EnregistreurVideo.Statut etat = EnregistreurVideo.Statut.Erreur;
        bool aDejaEnregistre = false;

        if (enregistreur != null)
        {
            etat = enregistreur.EtatActuel;
            aDejaEnregistre = etat != EnregistreurVideo.Statut.Erreur;
        }

        VisualElement rangee;

        if (aDejaEnregistre && etat == EnregistreurVideo.Statut.EnCours)
        {
            rangee = OuvrirPopup("Recording in progress",
                "The video is still being recorded. Do you want to stop it, save it and leave the interview?");
            AjouterBoutonPopup(rangee, "Continue interview", gris, null);
            AjouterBoutonPopup(rangee, "Save and leave", vert, () =>
            {
                enregistreur.Arreter();
                quitter();
            });
        }
        else if (aDejaEnregistre)
        {
            rangee = OuvrirPopup("Video saved",
                "Your video is saved. Do you want to leave the interview?");
            AjouterBoutonPopup(rangee, "Stay", gris, null);
            AjouterBoutonPopup(rangee, "Leave", vert, quitter);
        }
        else
        {
            rangee = OuvrirPopup("Video not recorded",
                "The video was not recorded. If you leave now, your teacher will not be able to see your interview.");
            AjouterBoutonPopup(rangee, "Stay", gris, null);
            AjouterBoutonPopup(rangee, "Leave without recording", rouge, quitter);
        }
    }

    // ---------------- Tentative (historique) ----------------

    private void EnregistrerTentative()
    {
        if (!SessionEtudiant.EstConnecte) return;

        if (tentativeService == null)
            tentativeService = new TentativeService();

        // Quel questionnaire était affiché dans la salle d'attente ?
        int idQuestionnaire = 1;
        SalleAttenteControler salle = FindFirstObjectByType<SalleAttenteControler>();
        if (salle != null)
            idQuestionnaire = salle.idQuestionnaire;

        string chemin = CheminVideo; // vide si la vidéo n'est pas encore terminée
        int idTentative = tentativeService.Enregistrer(SessionEtudiant.Id, idQuestionnaire,
            Mathf.RoundToInt(tempsEcoule), chemin);

        // Vidéo encore en cours de sauvegarde : on la rattachera quand elle sera prête
        if (idTentative > 0 && chemin == "" && enregistreur != null
            && enregistreur.EtatActuel != EnregistreurVideo.Statut.Erreur)
        {
            liensEnAttente.Add(new LienVideo { enregistreur = enregistreur, idTentative = idTentative });
        }
    }

    // Vérifie si une vidéo en attente est terminée, et la rattache à sa tentative
    private void SurveillerLiensVideo()
    {
        for (int i = liensEnAttente.Count - 1; i >= 0; i--)
        {
            LienVideo lien = liensEnAttente[i];
            EnregistreurVideo.Statut etat = lien.enregistreur.EtatActuel;

            if (etat == EnregistreurVideo.Statut.Termine)
            {
                tentativeService.DefinirVideo(lien.idTentative, lien.enregistreur.FichierFinal);
                liensEnAttente.RemoveAt(i);
            }
            else if (etat == EnregistreurVideo.Statut.Erreur)
            {
                liensEnAttente.RemoveAt(i);
            }
        }
    }

    // ---------------- Webcam et micro ----------------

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
            webcam = new WebCamTexture(WebCamTexture.devices[0].name, largeurVideo, hauteurVideo, 30);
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

        micDevice = Microphone.devices[0];

        // On repart toujours de zéro
        if (Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);

        // Tampon de 10 secondes qui tourne en boucle : sert au niveau micro
        // et à l'enregistrement (EnregistreurVideo le vide en continu).
        micClip = Microphone.Start(micDevice, true, 10, 44100);
    }

    // Met l'écouteur du jeu en mode "copie du son" (pour entendre le recruteur dans la vidéo)
    private void PreparerAudioJeu()
    {
        if (audioJeu != null) return;

        AudioListener ecouteur = FindFirstObjectByType<AudioListener>();
        if (ecouteur == null) return;

        audioJeu = ecouteur.GetComponent<CaptureAudioJeu>();
        if (audioJeu == null)
            audioJeu = ecouteur.gameObject.AddComponent<CaptureAudioJeu>();
    }

    private void ArreterCaptures()
    {
        if (audioJeu != null)
            audioJeu.Arreter();

        if (webcam != null && webcam.isPlaying)
            webcam.Stop();

        if (micDevice != null && Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);
        micClip = null;
    }

    // ---------------- Bouton "Enregistrer la vidéo" ----------------

    // Ajoute le bouton juste au-dessus du bouton Quitter (créé par le code, pas besoin de toucher au UXML)
    private void CreerBoutonEnregistrer()
    {
        Button quitter = racine.Q<Button>("BoutonQuitter");
        if (quitter == null || quitter.parent == null) return;

        boutonEnregistrer = racine.Q<Button>("BoutonEnregistrerVideo");
        if (boutonEnregistrer != null) return; // déjà créé

        boutonEnregistrer = new Button(BoutonEnregistrerClique);
        boutonEnregistrer.name = "BoutonEnregistrerVideo";

        // Même allure que le bouton Quitter
        foreach (string classe in quitter.GetClasses())
            boutonEnregistrer.AddToClassList(classe);

        boutonEnregistrer.text = "Record video";
        boutonEnregistrer.style.marginBottom = 8;
        boutonEnregistrer.style.color = Color.white;
        ColorerBouton(rouge);

        quitter.parent.Insert(quitter.parent.IndexOf(quitter), boutonEnregistrer);
    }

    private void BoutonEnregistrerClique()
    {
        if (enregistreur != null)
        {
            // En cours : le bouton sert à arrêter
            if (enregistreur.EtatActuel == EnregistreurVideo.Statut.EnCours)
                enregistreur.Arreter();

            // Sauvegarde ou terminé : rien à faire (le bouton est désactivé)
            if (enregistreur.EtatActuel != EnregistreurVideo.Statut.Erreur)
                return;
        }

        DemarrerEnregistrementVideo();
    }

    private void DemarrerEnregistrementVideo()
    {
        if (webcam == null || !webcam.isPlaying)
        {
            VisualElement rangee = OuvrirPopup("Camera not found",
                "No camera is available: the video cannot be recorded.");
            AjouterBoutonPopup(rangee, "OK", marine, null);
            return;
        }

        // Nom du fichier : Prenom-Nom_date  (pour ne pas confondre les vidéos des étudiants)
        string nomEtudiant = TentativeService.NettoyerNom(SessionEtudiant.Prenom + "-" + SessionEtudiant.Nom).Replace(' ', '_');
        string horodatage = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
        if (nomEtudiant != "" && nomEtudiant != "-")
            horodatage = nomEtudiant + "_" + horodatage;
        string dossier = Path.Combine(Application.persistentDataPath, "Enregistrements");

        bool micOk = micClip != null && micDevice != null && Microphone.IsRecording(micDevice);

        enregistreur = new EnregistreurVideo(webcam, micOk ? micClip : null, micDevice, audioJeu,
            TrouverFFmpeg(), dossier, horodatage, imagesParSeconde, inverserImageEcran);
        erreurAffichee = false;

        // S'il y a un problème, l'état passe à "Erreur" et Update() affiche la fenêtre
        if (enregistreur.Demarrer())
            StartCoroutine(BoucleCaptureEcran(enregistreur));
    }

    // À la fin de chaque image, on demande à l'enregistreur de copier l'écran
    private IEnumerator BoucleCaptureEcran(EnregistreurVideo cet)
    {
        var finDeLImage = new WaitForEndOfFrame();

        while (enregistreur == cet && cet.EtatActuel == EnregistreurVideo.Statut.EnCours)
        {
            yield return finDeLImage;

            if (enregistreur == cet && cet.EtatActuel == EnregistreurVideo.Statut.EnCours)
                cet.CapturerEcran();
        }
    }

    private string TrouverFFmpeg()
    {
        string dossier = Path.Combine(Application.streamingAssetsPath, "ffmpeg");

        switch (Application.platform)
        {
            case RuntimePlatform.WindowsEditor:
            case RuntimePlatform.WindowsPlayer:
                return Path.Combine(dossier, "win", "ffmpeg.exe");
            case RuntimePlatform.OSXEditor:
            case RuntimePlatform.OSXPlayer:
                return Path.Combine(dossier, "mac", "ffmpeg");
            default:
                return Path.Combine(dossier, "linux", "ffmpeg");
        }
    }

    // Change le texte et la couleur du bouton selon l'état de l'enregistrement
    private void MettreAJourBoutonEnregistrer()
    {
        if (boutonEnregistrer == null) return;

        string texte = "Record video";
        Color couleur = rouge;
        bool actif = true;

        if (enregistreur != null)
        {
            switch (enregistreur.EtatActuel)
            {
                case EnregistreurVideo.Statut.EnCours:
                    {
                        int s = Mathf.FloorToInt(enregistreur.Duree);
                        texte = "Stop recording  (" + (s / 60).ToString("00") + ":" + (s % 60).ToString("00") + ")";
                        // le bouton clignote pour montrer qu'on enregistre
                        couleur = Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0 ? rouge : rougeFonce;
                        break;
                    }
                case EnregistreurVideo.Statut.Sauvegarde:
                    texte = "Saving video...";
                    couleur = gris;
                    actif = false;
                    break;
                case EnregistreurVideo.Statut.Termine:
                    texte = "Video saved";
                    couleur = vert;
                    actif = false;
                    break;
                case EnregistreurVideo.Statut.Erreur:
                    texte = "Error: try again";
                    break;
            }

            // Problème pendant l'enregistrement : on prévient une seule fois
            if (enregistreur.EtatActuel == EnregistreurVideo.Statut.Erreur && !erreurAffichee)
            {
                erreurAffichee = true;
                VisualElement rangee = OuvrirPopup("Video problem", enregistreur.MessageErreur);
                AjouterBoutonPopup(rangee, "OK", marine, null);
            }
        }

        if (texte != dernierTexteBouton)
        {
            boutonEnregistrer.text = texte;
            dernierTexteBouton = texte;
        }
        if (couleur != dernierCouleurBouton)
        {
            ColorerBouton(couleur);
            dernierCouleurBouton = couleur;
        }
        boutonEnregistrer.SetEnabled(actif);
    }

    private void ColorerBouton(Color couleur)
    {
        boutonEnregistrer.style.backgroundColor = couleur;
        boutonEnregistrer.style.borderTopColor = couleur;
        boutonEnregistrer.style.borderBottomColor = couleur;
        boutonEnregistrer.style.borderLeftColor = couleur;
        boutonEnregistrer.style.borderRightColor = couleur;
    }

    // ---------------- Fenêtre de confirmation (pop up) ----------------

    private void CreerPopup()
    {
        popup = new VisualElement();
        popup.name = "PopupEntrevue";
        popup.style.position = Position.Absolute;
        popup.style.left = 0;
        popup.style.top = 0;
        popup.style.right = 0;
        popup.style.bottom = 0;
        popup.style.backgroundColor = new Color(0f, 0f, 0f, 0.6f);
        popup.style.alignItems = Align.Center;
        popup.style.justifyContent = Justify.Center;
        popup.style.display = DisplayStyle.None;
        racine.Add(popup);
    }

    // Ouvre la fenêtre avec un titre et un message. Retourne la rangée où ajouter les boutons.
    private VisualElement OuvrirPopup(string titre, string message)
    {
        if (popup == null)
            CreerPopup();
        popup.Clear();

        var carte = new VisualElement();
        carte.style.backgroundColor = Color.white;
        carte.style.width = 440;
        carte.style.maxWidth = Length.Percent(90);
        carte.style.paddingTop = 24;
        carte.style.paddingBottom = 20;
        carte.style.paddingLeft = 24;
        carte.style.paddingRight = 24;
        Arrondir(carte, 14);

        var labelTitre = new Label(titre);
        labelTitre.style.fontSize = 20;
        labelTitre.style.unityFontStyleAndWeight = FontStyle.Bold;
        labelTitre.style.color = marine;
        labelTitre.style.whiteSpace = WhiteSpace.Normal;
        labelTitre.style.marginBottom = 10;

        var labelMessage = new Label(message);
        labelMessage.style.fontSize = 15;
        labelMessage.style.color = new Color(0.25f, 0.25f, 0.30f);
        labelMessage.style.whiteSpace = WhiteSpace.Normal;
        labelMessage.style.marginBottom = 18;

        var rangee = new VisualElement();
        rangee.style.flexDirection = FlexDirection.Row;
        rangee.style.justifyContent = Justify.FlexEnd;
        rangee.style.flexWrap = Wrap.Wrap;

        carte.Add(labelTitre);
        carte.Add(labelMessage);
        carte.Add(rangee);
        popup.Add(carte);

        popup.style.display = DisplayStyle.Flex;
        popup.BringToFront();
        return rangee;
    }

    private void AjouterBoutonPopup(VisualElement rangee, string texte, Color couleur, System.Action action)
    {
        var bouton = new Button(() =>
        {
            FermerPopup();
            if (action != null)
                action();
        });

        bouton.text = texte;
        bouton.style.backgroundColor = couleur;
        bouton.style.color = Color.white;
        bouton.style.fontSize = 15;
        bouton.style.marginLeft = 8;
        bouton.style.marginTop = 6;
        bouton.style.paddingTop = 10;
        bouton.style.paddingBottom = 10;
        bouton.style.paddingLeft = 16;
        bouton.style.paddingRight = 16;
        bouton.style.borderTopWidth = 0;
        bouton.style.borderBottomWidth = 0;
        bouton.style.borderLeftWidth = 0;
        bouton.style.borderRightWidth = 0;
        Arrondir(bouton, 8);

        rangee.Add(bouton);
    }

    private void FermerPopup()
    {
        if (popup != null)
            popup.style.display = DisplayStyle.None;
    }

    private void Arrondir(VisualElement element, float rayon)
    {
        element.style.borderTopLeftRadius = rayon;
        element.style.borderTopRightRadius = rayon;
        element.style.borderBottomLeftRadius = rayon;
        element.style.borderBottomRightRadius = rayon;
    }

    // ---------------- Mise à jour à chaque image ----------------

    private void Update()
    {
        // Webcam : on copie l'image de la caméra dans la texture affichée
        if (webcam != null && webcam.isPlaying && webcamRT != null)
            Graphics.Blit(webcam, webcamRT);

        // Enregistrement de la vidéo
        if (enregistreur != null)
            enregistreur.MettreAJour();
        MettreAJourBoutonEnregistrer();
        SurveillerLiensVideo();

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

    // La scène 3D peut bloquer la souris au centre de l'écran (contrôleur à la 1re personne).
    // Pendant l'entrevue, on la libère pour que les boutons soient cliquables.
    private void LateUpdate()
    {
        if (!minuteurEnCours) return;

        if (UnityEngine.Cursor.lockState != CursorLockMode.None)
            UnityEngine.Cursor.lockState = CursorLockMode.None;
        if (!UnityEngine.Cursor.visible)
            UnityEngine.Cursor.visible = true;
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
        if (position < 0 || position + 128 > micClip.samples) return 0f;

        float[] echantillons = new float[128];
        micClip.GetData(echantillons, position);

        float somme = 0f;
        foreach (float e in echantillons)
            somme += e * e;

        return Mathf.Sqrt(somme / echantillons.Length) * 10f;
    }

    private void OnDisable()
    {
        ArreterCaptures();
    }
}
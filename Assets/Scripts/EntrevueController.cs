using UnityEngine;
using UnityEngine.UIElements;

// Gère l'ENVIRONNEMENT de l'entrevue (la partie de Salim) :
// - affiche la vraie webcam de l'étudiant
// - fait réagir le niveau micro au vrai volume du son
// - gère le minuteur global de l'entrevue
// À attacher à l'objet EcranEntrevue.
public class EntrevueController : MonoBehaviour
{
    private VisualElement racine;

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

    private void OnEnable()
    {
        racine = GetComponent<UIDocument>().rootVisualElement;

        barresMicro = new VisualElement[5];
        for (int i = 0; i < 5; i++)
            barresMicro[i] = racine.Q<VisualElement>("Barre" + (i + 1));

        labelTimer = racine.Q<Label>("Timer");
    }

    // Appelée par NavigationEtudiant quand on entre dans l'entrevue.
    public void Demarrer()
    {
      // DemarrerWebcam();
      // DemarrerMicro();

        tempsEcoule = 0f;
        minuteurEnCours = true;
        MettreAJourMinuteur();
    }

    // Appelée par NavigationEtudiant quand on quitte l'entrevue.
    public void ArreterMinuteur()
    {
        minuteurEnCours = false;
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
        if (webcam != null && webcam.isPlaying)
            webcam.Stop();

        if (micDevice != null && Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);
    }
}
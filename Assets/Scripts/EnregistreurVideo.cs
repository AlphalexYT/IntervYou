using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// Enregistre l'entrevue :
//   - l'ÉCRAN du jeu (scène 3D + questions) à gauche
//   - la WEBCAM de l'étudiant (en plus grand) à droite
//   - la voix de l'étudiant + le son du jeu (le recruteur)
// - Les images sont envoyées en direct à FFmpeg (étape 1 : une vidéo pour l'écran, une pour la webcam).
// - Le son est écrit dans des petits fichiers pendant l'entrevue.
// - À la fin, FFmpeg colle le tout dans un seul .mp4 (étape 2).
// Ce n'est pas un MonoBehaviour : EntrevueController en crée un nouveau à chaque enregistrement.
public class EnregistreurVideo
{
    public enum Statut { EnCours, Sauvegarde, Termine, Erreur }

    private struct ImageEnvoyee
    {
        public Color32[] pixels;
        public int fois; // combien de fois on écrit cette image (pour garder 24 images/s)
    }

    private struct ImageEcran
    {
        public byte[] octets;
        public int fois;
    }

    // ---- Infos pour EntrevueController ----
    private volatile Statut statut = Statut.EnCours;
    public Statut EtatActuel { get { return statut; } }
    public string FichierFinal { get; private set; }
    public string MessageErreur { get; private set; }

    public float Duree
    {
        get
        {
            if (statut == Statut.EnCours)
                return (float)(Time.unscaledTimeAsDouble - debut);
            return dureeFinale;
        }
    }

    // ---- Réglages ----
    private readonly WebCamTexture webcam;
    private readonly string ffmpeg;
    private readonly int fps;
    private readonly string dossierTemp;
    private readonly string fichierVideoTemp;   // vidéo de la webcam
    private readonly string fichierEcranTemp;    // vidéo de l'écran
    private readonly bool inverserEcran;
    private readonly string fichierMicPcm;
    private readonly string fichierJeuPcm;

    private int largeur;
    private int hauteur;
    private double debut;
    private float dureeFinale;

    // ---- Images ----
    private readonly ConcurrentQueue<ImageEnvoyee> aEcrire = new ConcurrentQueue<ImageEnvoyee>();
    private readonly ConcurrentQueue<Color32[]> libres = new ConcurrentQueue<Color32[]>();
    private Color32[] courante;
    private long repetitions;
    private long imagesComptees;
    private System.Diagnostics.Process processus;
    private Stream fluxVideo;
    private Thread fil;
    private volatile bool fini;
    private readonly StringBuilder erreursFfmpeg = new StringBuilder();

    // ---- Écran (scène 3D + questions) ----
    private const int LargeurEcran = 1280;
    private int hauteurEcran = 720;   // calculée pour garder les proportions de la fenêtre de jeu
    private readonly ConcurrentQueue<ImageEcran> aEcrireEcran = new ConcurrentQueue<ImageEcran>();
    private readonly ConcurrentQueue<byte[]> libresEcran = new ConcurrentQueue<byte[]>();
    private RenderTexture ecranGrand;   // capture de l'écran à sa taille réelle
    private RenderTexture ecranPetit;   // copie réduite en 1280x720
    private System.Diagnostics.Process processusEcran;
    private Stream fluxEcran;
    private Thread filEcran;
    private volatile bool finiEcran;
    private volatile bool ecranActif;
    private bool ecranEcritureOk = true;
    private long imagesEcranEcrites;
    private long indexEcran;
    private int enVolEcran;
    private double prochaineCaptureEcran;

    // ---- Micro (voix de l'étudiant) ----
    private readonly AudioClip micClip;
    private readonly string micDevice;
    private FileStream fluxMic;
    private int dernierePosMic;
    private int frequenceMic;
    private int canauxMic;
    private long octetsMic;

    // ---- Son du jeu (voix du recruteur) ----
    private readonly CaptureAudioJeu audioJeu;
    private FileStream fluxJeu;
    private int frequenceJeu;
    private int canauxJeu = 2;
    private long octetsJeu;

    public EnregistreurVideo(WebCamTexture webcam, AudioClip micClip, string micDevice,
        CaptureAudioJeu audioJeu, string ffmpeg, string dossierSortie, string horodatage, int fps,
        bool inverserEcran)
    {
        this.inverserEcran = inverserEcran;
        this.webcam = webcam;
        this.micClip = micClip;
        this.micDevice = micDevice;
        this.audioJeu = audioJeu;
        this.ffmpeg = ffmpeg;
        this.fps = fps;

        dossierTemp = Path.Combine(dossierSortie, "tmp_" + horodatage);
        fichierVideoTemp = Path.Combine(dossierTemp, "camera.mp4");
        fichierEcranTemp = Path.Combine(dossierTemp, "ecran.mp4");
        fichierMicPcm = Path.Combine(dossierTemp, "mic.pcm");
        fichierJeuPcm = Path.Combine(dossierTemp, "jeu.pcm");
        FichierFinal = Path.Combine(dossierSortie, "interview_" + horodatage + ".mp4");
    }

    // Retourne false si on ne peut pas démarrer (le message est dans MessageErreur)
    public bool Demarrer()
    {
        try
        {
            if (!File.Exists(ffmpeg))
                return Echec("ffmpeg was not found. It must be here: " + ffmpeg);

            largeur = webcam.width;
            hauteur = webcam.height;
            if (largeur < 64 || hauteur < 64)
                return Echec("The camera is not ready yet, try again in a second.");

            // Vie privée : les dossiers tmp_ d'anciennes entrevues (assemblage raté ou jeu fermé
            // pendant l'enregistrement) contiennent la voix brute. On les retire avant d'en créer un nouveau.
            SupprimerAnciensTemporaires(Path.GetDirectoryName(dossierTemp), dossierTemp);
            Directory.CreateDirectory(dossierTemp);

            // Quelques tampons pour envoyer les images sans ralentir le jeu
            for (int i = 0; i < 6; i++)
                libres.Enqueue(new Color32[largeur * hauteur]);

            libres.TryDequeue(out courante);
            webcam.GetPixels32(courante);

            // Étape 1 : ffmpeg reçoit les images en direct et fabrique la vidéo (sans son)
            // vflip : les pixels de Unity sont à l'envers (sauf si la caméra est déjà inversée)
            string retourner = webcam.videoVerticallyMirrored ? "" : "vflip,";
            string args = "-y -loglevel error -f rawvideo -pix_fmt rgba"
                + " -s " + largeur + "x" + hauteur
                + " -framerate " + fps
                + " -i - -vf \"" + retourner + "scale=trunc(iw/2)*2:trunc(ih/2)*2\""
                + " -c:v libx264 -preset ultrafast -crf 23 -threads 2 -pix_fmt yuv420p"
                + " \"" + fichierVideoTemp + "\"";

            var infos = new System.Diagnostics.ProcessStartInfo(ffmpeg, args);
            infos.UseShellExecute = false;
            infos.CreateNoWindow = true;
            infos.RedirectStandardInput = true;
            infos.RedirectStandardError = true;

            processus = System.Diagnostics.Process.Start(infos);
            processus.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null)
                {
                    lock (erreursFfmpeg)
                        erreursFfmpeg.AppendLine(e.Data);
                }
            };
            processus.BeginErrorReadLine();
            fluxVideo = processus.StandardInput.BaseStream;

            // Étape 1 (bis) : la vidéo de l'écran. Si ça rate, on continue avec la webcam seule.
            DemarrerEcran();

            // Voix de l'étudiant : on repart de la position actuelle du micro
            if (micClip != null && micDevice != null && Microphone.IsRecording(micDevice))
            {
                fluxMic = new FileStream(fichierMicPcm, FileMode.Create);
                frequenceMic = micClip.frequency;
                canauxMic = micClip.channels;
                dernierePosMic = Microphone.GetPosition(micDevice);
            }

            // Son du jeu (recruteur)
            if (audioJeu != null)
            {
                fluxJeu = new FileStream(fichierJeuPcm, FileMode.Create);
                frequenceJeu = AudioSettings.outputSampleRate;
                audioJeu.Demarrer();
            }

            debut = Time.unscaledTimeAsDouble;
            imagesComptees = 0;
            repetitions = 0;

            if (ecranActif)
            {
                filEcran = new Thread(EcrireImagesEcran);
                filEcran.IsBackground = true;
                filEcran.Start();
            }

            fil = new Thread(EcrireImages);
            fil.IsBackground = true;
            fil.Start();
            return true;
        }
        catch (System.Exception e)
        {
            try
            {
                if (processus != null && !processus.HasExited)
                    processus.Kill();
                if (processusEcran != null && !processusEcran.HasExited)
                    processusEcran.Kill();
            }
            catch (System.Exception) { }

            return Echec("Could not start the recording: " + e.Message);
        }
    }

    // À appeler à chaque image du jeu (Update)
    public void MettreAJour()
    {
        if (statut != Statut.EnCours) return;

        CompterImagesDues();

        // Nouvelle image de la webcam ? Alors l'ancienne part vers ffmpeg.
        if (webcam.didUpdateThisFrame && webcam.width == largeur && webcam.height == hauteur)
        {
            Color32[] libre;
            if (libres.TryDequeue(out libre))
            {
                EnvoyerImageCourante();
                courante = libre;
                webcam.GetPixels32(courante);
            }
        }

        LireMicro();
        LireSonJeu();
    }

    // Arrête l'enregistrement : la vidéo se termine en arrière-plan
    public void Arreter()
    {
        if (statut != Statut.EnCours) return;

        CompterImagesDues();
        EnvoyerImageCourante();
        LireMicro();
        LireSonJeu();

        if (audioJeu != null)
            audioJeu.Arreter();
        if (fluxMic != null)
            fluxMic.Close();
        if (fluxJeu != null)
            fluxJeu.Close();

        dureeFinale = (float)(Time.unscaledTimeAsDouble - debut);
        statut = Statut.Sauvegarde;
        finiEcran = true;
        fini = true;

        if (ecranGrand != null) UnityEngine.Object.Destroy(ecranGrand);
        if (ecranPetit != null) UnityEngine.Object.Destroy(ecranPetit);
        ecranGrand = null;
        ecranPetit = null;
    }

    // ---------------- Écran ----------------

    private void DemarrerEcran()
    {
        try
        {
            // Même forme que la fenêtre de jeu (pour ne pas écraser l'image)
            hauteurEcran = Mathf.Clamp(Mathf.RoundToInt(LargeurEcran * (float)Screen.height / Screen.width), 360, 1080);
            hauteurEcran = (hauteurEcran / 2) * 2;

            ecranPetit = new RenderTexture(LargeurEcran, hauteurEcran, 0, RenderTextureFormat.ARGB32);
            ecranPetit.Create();

            // 4 octets par pixel : quelques tampons pour ne pas ralentir le jeu
            for (int i = 0; i < 8; i++)
                libresEcran.Enqueue(new byte[LargeurEcran * hauteurEcran * 4]);

            string retourner = inverserEcran ? "vflip," : "";
            string args = "-y -loglevel error -f rawvideo -pix_fmt rgba"
                + " -s " + LargeurEcran + "x" + hauteurEcran
                + " -framerate " + fps
                + " -i - -vf \"" + retourner + "scale=trunc(iw/2)*2:trunc(ih/2)*2\""
                + " -c:v libx264 -preset ultrafast -crf 20 -threads 2 -pix_fmt yuv420p"
                + " \"" + fichierEcranTemp + "\"";

            var infos = new System.Diagnostics.ProcessStartInfo(ffmpeg, args);
            infos.UseShellExecute = false;
            infos.CreateNoWindow = true;
            infos.RedirectStandardInput = true;
            infos.RedirectStandardError = true;

            processusEcran = System.Diagnostics.Process.Start(infos);
            processusEcran.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null)
                {
                    lock (erreursFfmpeg)
                        erreursFfmpeg.AppendLine(e.Data);
                }
            };
            processusEcran.BeginErrorReadLine();
            fluxEcran = processusEcran.StandardInput.BaseStream;

            prochaineCaptureEcran = Time.unscaledTimeAsDouble;
            ecranActif = true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Enregistrement] Capture de l'écran impossible, on garde la webcam seule : " + e.Message);
            ecranActif = false;
        }
    }

    // À appeler à la FIN de chaque image (coroutine avec WaitForEndOfFrame)
    public void CapturerEcran()
    {
        if (statut != Statut.EnCours || !ecranActif || ecranPetit == null) return;

        double maintenant = Time.unscaledTimeAsDouble;
        if (maintenant < prochaineCaptureEcran || enVolEcran >= 3) return;

        prochaineCaptureEcran += 1.0 / fps;
        if (prochaineCaptureEcran < maintenant)
            prochaineCaptureEcran = maintenant;

        // Taille de la fenêtre de jeu (peut changer si on la redimensionne)
        if (ecranGrand == null || ecranGrand.width != Screen.width || ecranGrand.height != Screen.height)
        {
            if (ecranGrand != null) UnityEngine.Object.Destroy(ecranGrand);
            ecranGrand = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            ecranGrand.Create();
        }

        ScreenCapture.CaptureScreenshotIntoRenderTexture(ecranGrand);
        Graphics.Blit(ecranGrand, ecranPetit);

        enVolEcran++;
        AsyncGPUReadback.Request(ecranPetit, 0, TextureFormat.RGBA32, ApresLectureEcran);
    }

    // Appelée par Unity (thread principal) quand la carte graphique a fini de copier l'image
    private void ApresLectureEcran(AsyncGPUReadbackRequest requete)
    {
        enVolEcran--;

        if (statut != Statut.EnCours || requete.hasError) return;

        // Combien d'images auraient dû être écrites jusqu'ici ? (garde la vidéo à la bonne vitesse)
        long dues = (long)((Time.unscaledTimeAsDouble - debut) * fps) - indexEcran;
        if (dues < 1) return;

        byte[] tampon;
        if (!libresEcran.TryDequeue(out tampon)) return; // l'écriture est en retard : on saute cette image

        NativeArray<byte> donnees = requete.GetData<byte>();
        if (donnees.Length != tampon.Length)
        {
            libresEcran.Enqueue(tampon);
            return;
        }

        donnees.CopyTo(tampon);
        aEcrireEcran.Enqueue(new ImageEcran { octets = tampon, fois = (int)dues });
        indexEcran += dues;
    }

    // Tourne dans un autre thread : envoie les images de l'écran à ffmpeg
    private void EcrireImagesEcran()
    {
        bool ok = true;

        while (true)
        {
            bool etaitFini = finiEcran;
            ImageEcran item;

            if (aEcrireEcran.TryDequeue(out item))
            {
                if (ok)
                {
                    try
                    {
                        for (int i = 0; i < item.fois; i++)
                        {
                            fluxEcran.Write(item.octets, 0, item.octets.Length);
                            imagesEcranEcrites++;
                        }
                    }
                    catch (System.Exception)
                    {
                        ok = false;
                    }
                }
                libresEcran.Enqueue(item.octets);
                continue;
            }

            if (etaitFini) break;
            Thread.Sleep(2);
        }

        ecranEcritureOk = ok;
    }

    // ---------------- Images ----------------

    // Combien d'images auraient dû être écrites depuis le début ? (garde la vidéo à la bonne vitesse)
    private void CompterImagesDues()
    {
        double ecoule = Time.unscaledTimeAsDouble - debut;
        long prevues = (long)(ecoule * fps);
        repetitions += prevues - imagesComptees;
        imagesComptees = prevues;
    }

    private void EnvoyerImageCourante()
    {
        if (courante == null) return;

        if (repetitions > 0)
        {
            aEcrire.Enqueue(new ImageEnvoyee { pixels = courante, fois = (int)repetitions });
        }
        else
        {
            libres.Enqueue(courante);
        }

        courante = null;
        repetitions = 0;
    }

    // Tourne dans un autre thread : envoie les images à ffmpeg
    private void EcrireImages()
    {
        bool ecritureOk = true;

        while (true)
        {
            bool etaitFini = fini;
            ImageEnvoyee item;

            if (aEcrire.TryDequeue(out item))
            {
                if (ecritureOk)
                {
                    try
                    {
                        var octets = MemoryMarshal.AsBytes(new System.Span<Color32>(item.pixels));
                        for (int i = 0; i < item.fois; i++)
                            fluxVideo.Write(octets);
                    }
                    catch (System.Exception)
                    {
                        ecritureOk = false;
                    }
                }
                libres.Enqueue(item.pixels);
                continue;
            }

            if (etaitFini) break;
            Thread.Sleep(2);
        }

        Assembler(ecritureOk);
    }

    // ---------------- Son ----------------

    // Copie dans un fichier ce que le micro a enregistré depuis la dernière fois
    private void LireMicro()
    {
        if (fluxMic == null || micClip == null) return;

        int pos = Microphone.GetPosition(micDevice);
        if (pos == dernierePosMic) return;

        if (pos > dernierePosMic)
        {
            EcrireMicro(dernierePosMic, pos - dernierePosMic);
        }
        else
        {
            // le micro est revenu au début de son tampon
            EcrireMicro(dernierePosMic, micClip.samples - dernierePosMic);
            EcrireMicro(0, pos);
        }
        dernierePosMic = pos;
    }

    private void EcrireMicro(int debutEchantillon, int nbEchantillons)
    {
        if (nbEchantillons <= 0) return;

        float[] donnees = new float[nbEchantillons * canauxMic];
        micClip.GetData(donnees, debutEchantillon);

        byte[] octets = new byte[donnees.Length * 2];
        for (int i = 0; i < donnees.Length; i++)
        {
            short v = (short)(Mathf.Clamp(donnees[i], -1f, 1f) * 32767f);
            octets[2 * i] = (byte)(v & 0xFF);
            octets[2 * i + 1] = (byte)((v >> 8) & 0xFF);
        }

        fluxMic.Write(octets, 0, octets.Length);
        octetsMic += octets.Length;
    }

    private void LireSonJeu()
    {
        if (fluxJeu == null || audioJeu == null) return;

        short[] bloc;
        while (audioJeu.Blocs.TryDequeue(out bloc))
        {
            canauxJeu = audioJeu.Canaux;

            byte[] octets = new byte[bloc.Length * 2];
            System.Buffer.BlockCopy(bloc, 0, octets, 0, octets.Length);
            fluxJeu.Write(octets, 0, octets.Length);
            octetsJeu += octets.Length;
        }
    }

    // ---------------- Fin : on colle l'image et le son ----------------

    // Tourne dans un autre thread
    private void Assembler(bool ecritureOk)
    {
        try
        {
            // Fin de l'étape 1 : on ferme l'entrée de ffmpeg, il termine les fichiers vidéo
            try { fluxVideo.Close(); } catch (System.Exception) { }
            processus.WaitForExit();

            bool ecranOk = false;
            if (ecranActif)
            {
                filEcran.Join();
                try { fluxEcran.Close(); } catch (System.Exception) { }
                processusEcran.WaitForExit();

                ecranOk = ecranEcritureOk && processusEcran.ExitCode == 0
                    && imagesEcranEcrites > 0 && File.Exists(fichierEcranTemp);

                if (!ecranOk)
                    Debug.LogWarning("[Enregistrement] La vidéo de l'écran n'a pas marché, on garde la webcam seule. " + erreursFfmpeg);
            }

            if (!ecritureOk || processus.ExitCode != 0)
            {
                Echec("ffmpeg could not create the video. " + erreursFfmpeg
                    + " (files kept in: " + dossierTemp + ")");
                return;
            }

            // Étape 2 : on colle l'écran + la webcam, et on ajoute le son
            bool avecMic = octetsMic > 0;
            bool avecJeu = octetsJeu > 0;

            if (!ecranOk && !avecMic && !avecJeu)
            {
                File.Move(fichierVideoTemp, FichierFinal);
            }
            else
            {
                string args = "-y -loglevel error";
                int nbEntrees = 0;

                if (ecranOk)
                {
                    args += " -i \"" + fichierEcranTemp + "\"";   // entrée 0 : écran
                    nbEntrees++;
                }
                // La webcam est déjà visible dans l'écran (panneau Webcam) : on ne la rajoute que si l'écran a raté
                int indexCamera = -1;
                if (!ecranOk)
                {
                    args += " -i \"" + fichierVideoTemp + "\"";
                    indexCamera = nbEntrees;
                    nbEntrees++;
                }

                int indexMic = -1;
                int indexJeu = -1;
                if (avecMic)
                {
                    args += " -f s16le -ar " + frequenceMic + " -ac " + canauxMic + " -i \"" + fichierMicPcm + "\"";
                    indexMic = nbEntrees++;
                }
                if (avecJeu)
                {
                    args += " -f s16le -ar " + frequenceJeu + " -ac " + canauxJeu + " -i \"" + fichierJeuPcm + "\"";
                    indexJeu = nbEntrees++;
                }

                string filtre = "";
                string cartes = "";

                // Image : juste l'écran de l'app (la webcam y est déjà dans le panneau de droite)
                if (ecranOk)
                {
                    filtre += "[0:v]scale=" + LargeurEcran + ":720:force_original_aspect_ratio=decrease,"
                        + "pad=" + LargeurEcran + ":720:(ow-iw)/2:(oh-ih)/2:color=0x14233F,setsar=1[v]";
                    cartes = " -map \"[v]\" -c:v libx264 -preset veryfast -crf 23 -pix_fmt yuv420p";
                }
                else
                {
                    cartes = " -map " + indexCamera + ":v -c:v copy";
                }

                // Son : dynaudnorm remonte la voix si elle est faible. amix mélange les deux sons.
                if (avecMic || avecJeu)
                {
                    if (filtre != "") filtre += ";";

                    if (avecMic && avecJeu)
                        filtre += "[" + indexMic + ":a]aresample=48000,dynaudnorm=m=8[m];"
                            + "[" + indexJeu + ":a]aresample=48000[g];"
                            + "[m][g]amix=inputs=2:duration=longest,volume=2,alimiter=limit=0.95[a]";
                    else if (avecMic)
                        filtre += "[" + indexMic + ":a]aresample=48000,dynaudnorm=m=8[a]";
                    else
                        filtre += "[" + indexJeu + ":a]aresample=48000[a]";

                    cartes += " -map \"[a]\" -c:a aac -b:a 160k -shortest";
                }

                if (filtre != "")
                    args += " -filter_complex \"" + filtre + "\"";
                args += cartes + " -movflags +faststart \"" + FichierFinal + "\"";

                string erreurs;
                if (!LancerFfmpeg(args, out erreurs))
                {
                    Echec("ffmpeg could not assemble the final video. " + erreurs
                        + " (files kept in: " + dossierTemp + ")");
                    return;
                }
            }

            Directory.Delete(dossierTemp, true); // on supprime les fichiers temporaires
            statut = Statut.Termine;
            Debug.Log("[Enregistrement] Vidéo prête : " + FichierFinal);
        }
        catch (System.Exception e)
        {
            Echec("Error while saving: " + e.Message + " (files kept in: " + dossierTemp + ")");
        }
    }

    private bool LancerFfmpeg(string args, out string erreurs)
    {
        var infos = new System.Diagnostics.ProcessStartInfo(ffmpeg, args);
        infos.UseShellExecute = false;
        infos.CreateNoWindow = true;
        infos.RedirectStandardError = true;

        using (var p = System.Diagnostics.Process.Start(infos))
        {
            erreurs = p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode == 0;
        }
    }

    // Supprime les dossiers "tmp_*" laissés par les entrevues précédentes (sauf celui à garder).
    // Les vidéos finales (interview_*.mp4) ne sont jamais touchées ici.
    private static void SupprimerAnciensTemporaires(string dossierSortie, string aGarder)
    {
        if (string.IsNullOrEmpty(dossierSortie) || !Directory.Exists(dossierSortie)) return;

        int supprimes = 0;
        foreach (string dossier in Directory.GetDirectories(dossierSortie, "tmp_*"))
        {
            if (string.Equals(Path.GetFullPath(dossier), Path.GetFullPath(aGarder), System.StringComparison.OrdinalIgnoreCase))
                continue;
            try
            {
                Directory.Delete(dossier, true);
                supprimes++;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Enregistrement] Dossier temporaire impossible à supprimer (" + dossier + ") : " + e.Message);
            }
        }
        if (supprimes > 0)
            Debug.Log("[Enregistrement] " + supprimes + " ancien(s) dossier(s) temporaire(s) supprimé(s).");
    }

    private bool Echec(string message)
    {
        MessageErreur = message;
        Debug.LogError("[Enregistrement] " + message);
        statut = Statut.Erreur;
        return false;
    }
}
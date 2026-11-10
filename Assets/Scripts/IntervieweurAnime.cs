using System.Collections.Generic;
using UnityEngine;

// Rend les intervieweurs vivants pendant l'entrevue (ajouté par le code : la scène Prototype n'est pas modifiée).
//  Regard   : ils regardent le candidat (la caméra affichée) ; quand un collègue commence à parler,
//             les autres le regardent un moment ; de temps en temps, un coup d'œil aux notes ou à un collègue.
//  Parole   : celui qui parle joue "Talking" si son Animator l'a, sinon il hoche et incline la tête au rythme
//             de la voix ; à la fin de sa question, un petit hochement ("à vous").
//  Écoute   : quand le candidat parle (micro), ils hochent la tête de temps en temps et penchent la tête.
//  Posture  : respiration, petits mouvements de tête, changements de posture lents.
//  Voix     : chaque intervieweur a sa propre hauteur de voix, qui vient de sa place (gauche/droite).
// Ne fait que corriger le cou, la tête et le buste APRÈS l'Animator : l'animation de base continue de jouer.
public class IntervieweurAnime : MonoBehaviour
{
    // ---------------- Partagé entre tous les intervieweurs ----------------

    private static readonly List<IntervieweurAnime> tous = new List<IntervieweurAnime>();
    private static volatile object parleur;      // GameObject qui parle (peut être écrit hors du thread principal)
    private static Transform cible;              // caméra du candidat
    private static readonly float[] echantillons = new float[256];
    private static int imageVolume = -1;
    private static float volumeVoix;

    // Micro du candidat (écoute active)
    private static EntrevueController entrevue;
    private static float prochaineRecherche;
    private static int imageMicro = -1;
    private static float niveauMicro;
    private static float finParoleCandidat;

    // Appelée quand la caméra de la salle est affichée : seuls les intervieweurs présents s'animent
    public static void Installer(GameObject[] presents, Transform cameraCandidat)
    {
        cible = cameraCandidat;
        foreach (IntervieweurAnime a in tous)
            if (a != null) a.present = false;

        if (presents == null) return;
        foreach (GameObject go in presents)
        {
            if (go == null) continue;
            IntervieweurAnime a = go.GetComponent<IntervieweurAnime>();
            if (a == null) a = go.AddComponent<IntervieweurAnime>();
            a.present = true;
        }
    }

    // Appelées par S_Controler2 autour de la lecture vocale d'une question
    public static void Parole(GameObject qui, bool parle)
    {
        if (parle) parleur = qui;
        else if (ReferenceEquals(parleur, qui)) parleur = null;
    }

    public static void Silence()
    {
        parleur = null;
    }

    // Tête de l'intervieweur qui parle (null si personne) : utilisée par CameraVivante
    public static Transform TeteDuParleur()
    {
        GameObject g = parleur as GameObject;
        if (g == null) return null;
        IntervieweurAnime a = g.GetComponent<IntervieweurAnime>();
        return a != null && a.present ? a.tete : null;
    }

    // true quand le candidat parle (micro de l'entrevue) et qu'aucun intervieweur ne parle
    public static bool CandidatParle()
    {
        if (parleur != null) return false;
        return Time.time < finParoleCandidat || NiveauMicro() > 0.02f;
    }

    // ---------------- Voix ----------------

    private static readonly Dictionary<GameObject, float> hauteurs = new Dictionary<GameObject, float>();

    // Appelée par TextToSpeechService quand la lecture d'une question commence
    public static void AppliquerVoix(AudioSource source)
    {
        if (source == null) return;

        GameObject qui = parleur as GameObject;
        if (qui == null)
        {
            source.pitch = 1f;
            source.panStereo = 0f;
            return;
        }

        source.pitch = HauteurVoix(qui);

        // Gauche / droite selon la place de l'intervieweur à l'écran
        float pan = 0f;
        Camera cam = cible != null ? cible.GetComponent<Camera>() : null;
        IntervieweurAnime a = qui.GetComponent<IntervieweurAnime>();
        if (cam != null && a != null && a.tete != null)
        {
            Vector3 v = cam.WorldToViewportPoint(a.tete.position);
            if (v.z > 0f) pan = Mathf.Clamp((v.x - 0.5f) * 0.9f, -0.45f, 0.45f);
        }
        source.panStereo = pan;
    }

    // Hauteur fixe par personne : réglée dans IntervieweurVoix, sinon répartie entre les personnes du même genre
    public static float HauteurVoix(GameObject qui)
    {
        if (hauteurs.TryGetValue(qui, out float h)) return h;

        IntervieweurVoix fiche = qui.GetComponent<IntervieweurVoix>();
        if (fiche != null && fiche.Hauteur > 0.5f)
            return hauteurs[qui] = fiche.Hauteur;

        bool femme = fiche != null && fiche.Genre == InterviewerGender.Female;
        var memeGenre = new List<IntervieweurVoix>();
        foreach (IntervieweurVoix v in FindObjectsByType<IntervieweurVoix>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if ((v.Genre == InterviewerGender.Female) == femme) memeGenre.Add(v);
        memeGenre.Sort((x, y) => string.CompareOrdinal(x.gameObject.name, y.gameObject.name));

        int i = fiche != null ? memeGenre.IndexOf(fiche) : -1;
        int n = memeGenre.Count;
        float basse = femme ? 0.95f : 0.91f, haute = femme ? 1.06f : 1.07f;
        h = (i < 0 || n <= 1) ? 1f : Mathf.Lerp(basse, haute, (float)i / (n - 1));
        return hauteurs[qui] = h;
    }

    // ---------------- Réglages ----------------

    [SerializeField] private float angleMax = 65f;          // rotation maximale de la tête vers la cible
    [SerializeField] private float vitesseRegard = 4f;      // plus grand = regard plus rapide
    [SerializeField] private float amplitudeGestes = 7f;    // degrés des hochements quand il parle
    [SerializeField] private float dureeRegardCollegue = 1.6f;

    // ---------------- État ----------------

    private bool present;
    private Animator animator;
    private Transform tete, cou, buste, colonne;
    private Vector3 axeTete;                     // "devant" de la tête, dans le repère de l'os
    private bool calibre;
    private bool aParamTalking;
    private static readonly int HashTalking = Animator.StringToHash("Talking");

    private float poids;                         // 0 = animation d'origine, 1 = regard complet
    private Vector3 regardLisse;
    private float force;                         // intensité des gestes de parole (0..1)
    private float phase;
    private bool parlaitAvant;
    private object dernierParleur;
    private float debutParoleAutre;

    // Hochement en cours (fin de question ou écoute)
    private float debutHochement = -10f, dureeHochement = 0.7f, amplitudeHochement;
    private float prochainHochementEcoute;
    private float inclinaisonEcoute, inclinaisonEcouteVoulue;

    // Coups d'œil (notes ou collègue)
    private float prochainCoupOeil, finCoupOeil;
    private Vector3 pointCoupOeil;

    // Posture
    private float prochainePosture;
    private Vector2 posture, postureVoulue;      // x = rotation du buste (gauche/droite), y = inclinaison

    // Pour ne jamais cumuler nos corrections si l'Animator n'a pas réécrit les os (personnage hors caméra)
    private readonly Transform[] osTouches = new Transform[4];
    private readonly Quaternion[] osBase = new Quaternion[4];
    private readonly Quaternion[] osEcrit = new Quaternion[4];
    private bool aEcrit;

    private void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            tete = animator.GetBoneTransform(HumanBodyBones.Head);
            cou = animator.GetBoneTransform(HumanBodyBones.Neck);
            buste = animator.GetBoneTransform(HumanBodyBones.Chest);
            colonne = animator.GetBoneTransform(HumanBodyBones.Spine);
        }
        if (tete == null) tete = ChercherOs(transform, "Head");
        if (cou == null) cou = ChercherOs(transform, "Neck");
        if (buste == null) buste = ChercherOs(transform, "Spine1");
        if (colonne == null) colonne = ChercherOs(transform, "Spine");

        osTouches[0] = colonne; osTouches[1] = buste; osTouches[2] = cou; osTouches[3] = tete;

        if (animator != null && animator.runtimeAnimatorController != null)
            foreach (AnimatorControllerParameter p in animator.parameters)
                if (p.nameHash == HashTalking && p.type == AnimatorControllerParameterType.Bool)
                    aParamTalking = true;

        phase = Random.value * 100f;
        prochainCoupOeil = Time.time + Random.Range(4f, 10f);
        prochainePosture = Time.time + Random.Range(5f, 12f);
        tous.Add(this);

        if (tete == null)
            Debug.LogWarning("[3D] " + name + " : os de la tête introuvable, pas de regard animé.");
    }

    private void OnDestroy()
    {
        tous.Remove(this);
    }

    private void OnDisable()
    {
        if (aParamTalking && animator != null && animator.isActiveAndEnabled)
            animator.SetBool(HashTalking, false);
    }

    private void Update()
    {
        // L'animation de parole doit être demandée AVANT l'évaluation de l'Animator
        bool jeParle = present && ReferenceEquals(parleur, gameObject);
        if (aParamTalking && animator != null && animator.isActiveAndEnabled)
            animator.SetBool(HashTalking, jeParle);
    }

    private void LateUpdate()
    {
        if (tete == null) return;
        float dt = Time.deltaTime;
        float maintenant = Time.time;

        // L'Animator n'a pas réécrit les os depuis notre dernière correction : on repart de sa pose
        if (aEcrit)
        {
            for (int i = 0; i < osTouches.Length; i++)
                if (osTouches[i] != null && osTouches[i].localRotation == osEcrit[i])
                    osTouches[i].localRotation = osBase[i];
            aEcrit = false;
        }

        if (!calibre)
        {
            // Dans la pose assise, la tête regarde à peu près devant le personnage
            axeTete = Quaternion.Inverse(tete.rotation) * transform.forward;
            calibre = true;
        }

        bool jeParle = present && ReferenceEquals(parleur, gameObject);
        bool candidatParle = present && CandidatParle();

        PlanifierComportements(jeParle, candidatParle, maintenant);
        Vector3? point = PointRegarde(jeParle, maintenant);

        // Poids du regard : 0 si absent, sans cible, ou cible trop derrière l'épaule
        float poidsVoulu = 0f;
        Vector3 dir = Vector3.zero;
        if (present && point.HasValue)
        {
            dir = point.Value - tete.position;
            if (dir.sqrMagnitude > 0.0001f)
            {
                dir.Normalize();
                float angleHorizontal = Vector3.Angle(Plat(transform.forward), Plat(dir));
                poidsVoulu = angleHorizontal < 95f ? 1f : 0f;
            }
        }
        poids = Mathf.MoveTowards(poids, poidsVoulu, dt * 1.5f);
        force = Mathf.MoveTowards(force, jeParle ? 1f : 0f, dt * 2.5f);

        if (jeParle != parlaitAvant)
        {
            if (parlaitAvant) Hocher(9f, 0.7f, maintenant);      // fin de la question : "à vous"
            parlaitAvant = jeParle;
        }

        if (!present && poids <= 0.001f && force <= 0.001f && maintenant > debutHochement + dureeHochement)
            return;

        for (int i = 0; i < osTouches.Length; i++)
            if (osTouches[i] != null) osBase[i] = osTouches[i].localRotation;

        // 1. Posture et respiration (buste), avant le regard pour que la tête compense
        AppliquerPosture(dt, maintenant);

        // 2. Regard : correction partagée entre le cou (40 %) et la tête (60 %)
        if (dir != Vector3.zero)
            regardLisse = regardLisse == Vector3.zero ? dir : Vector3.Slerp(regardLisse, dir, 1f - Mathf.Exp(-vitesseRegard * dt));
        if (regardLisse == Vector3.zero)
            regardLisse = tete.rotation * axeTete;

        Vector3 devant = tete.rotation * axeTete;
        Quaternion delta = Quaternion.FromToRotation(devant, regardLisse);
        delta.ToAngleAxis(out float angle, out Vector3 axe);
        if (angle > 180f) angle -= 360f;
        if (float.IsNaN(axe.x) || axe == Vector3.zero) { angle = 0f; axe = Vector3.up; }
        angle = Mathf.Clamp(angle, -angleMax, angleMax) * poids;

        if (cou != null)
        {
            cou.rotation = Quaternion.AngleAxis(angle * 0.4f, axe) * cou.rotation;
            tete.rotation = Quaternion.AngleAxis(angle * 0.6f, axe) * tete.rotation;
        }
        else
        {
            tete.rotation = Quaternion.AngleAxis(angle, axe) * tete.rotation;
        }

        // 3. Gestes : parole, hochements, inclinaison d'écoute, petits mouvements naturels
        Vector3 axeHochement = Vector3.Cross(Vector3.up, regardLisse);
        if (axeHochement.sqrMagnitude < 0.0001f) axeHochement = transform.right;
        axeHochement.Normalize();

        float t = maintenant + phase;
        float vie = present ? 1f : 0f;
        float hochement = (Mathf.PerlinNoise(t * 0.35f, 1.1f) - 0.5f) * 3f * vie;     // petits mouvements de tête
        float lacet = (Mathf.PerlinNoise(2.3f, t * 0.3f) - 0.5f) * 4f * vie;
        float inclinaison = 0f;

        if (force > 0f)
        {
            float voix = jeParle ? VolumeVoix() : 0f;
            hochement += (Mathf.PerlinNoise(t * 1.7f, 0.3f) - 0.5f) * 2f * amplitudeGestes * (0.35f + voix) * force;
            inclinaison += (Mathf.PerlinNoise(0.7f, t * 0.8f) - 0.5f) * 2f * amplitudeGestes * 0.5f * force;
        }

        float u = (maintenant - debutHochement) / dureeHochement;
        if (u >= 0f && u <= 1f)
            hochement += Mathf.Sin(u * Mathf.PI) * amplitudeHochement;

        inclinaisonEcoute = Mathf.MoveTowards(inclinaisonEcoute, candidatParle ? inclinaisonEcouteVoulue : 0f, dt * 4f);
        inclinaison += inclinaisonEcoute;

        tete.rotation = Quaternion.AngleAxis(hochement, axeHochement)
                      * Quaternion.AngleAxis(lacet, Vector3.up)
                      * Quaternion.AngleAxis(inclinaison, regardLisse)
                      * tete.rotation;

        for (int i = 0; i < osTouches.Length; i++)
            if (osTouches[i] != null) osEcrit[i] = osTouches[i].localRotation;
        aEcrit = true;
    }

    // Décide des hochements d'écoute, des coups d'œil et des changements de posture
    private void PlanifierComportements(bool jeParle, bool candidatParle, float maintenant)
    {
        if (!present) return;

        // Écoute active : un hochement toutes les 2,5 à 6 secondes pendant que le candidat parle
        if (candidatParle && !jeParle)
        {
            if (maintenant >= prochainHochementEcoute)
            {
                if (prochainHochementEcoute > 0f)
                    Hocher(Random.Range(4f, 7f), Random.Range(0.5f, 0.8f), maintenant);
                prochainHochementEcoute = maintenant + Random.Range(2.5f, 6f);
                inclinaisonEcouteVoulue = Random.Range(-4f, 4f);
            }
        }
        else
        {
            // Le premier hochement viendra un peu après le début de la réponse
            prochainHochementEcoute = maintenant + Random.Range(1.2f, 3f);
        }

        // Coups d'œil : jamais pendant qu'il parle ; plus rares quand le candidat parle
        if (!jeParle && parleur == null && maintenant >= prochainCoupOeil)
        {
            bool versNotes = candidatParle || Random.value < 0.6f;
            IntervieweurAnime collegue = versNotes ? null : CollegueAuHasard();
            if (collegue != null)
                pointCoupOeil = collegue.tete.position;
            else
                pointCoupOeil = tete.position + Plat(transform.forward).normalized * 0.55f + Vector3.down * 0.65f;   // ses notes sur la table

            finCoupOeil = maintenant + Random.Range(0.8f, 1.6f);
            prochainCoupOeil = maintenant + (candidatParle ? Random.Range(9f, 16f) : Random.Range(5f, 11f));
        }

        // Posture : un léger changement toutes les 8 à 18 secondes
        if (maintenant >= prochainePosture)
        {
            postureVoulue = new Vector2(Random.Range(-3f, 3f), Random.Range(-2f, 2.5f));
            prochainePosture = maintenant + Random.Range(8f, 18f);
        }
    }

    private void AppliquerPosture(float dt, float maintenant)
    {
        if (!present) return;

        posture = Vector2.Lerp(posture, postureVoulue, 1f - Mathf.Exp(-0.8f * dt));
        float respiration = Mathf.Sin((maintenant + phase) * Mathf.PI * 2f / 4.2f) * 0.9f;   // ~14 respirations/min

        Vector3 droite = transform.right;
        if (colonne != null)
            colonne.rotation = Quaternion.AngleAxis(posture.x, Vector3.up)
                             * Quaternion.AngleAxis(posture.y, droite)
                             * colonne.rotation;
        if (buste != null)
            buste.rotation = Quaternion.AngleAxis(-respiration, droite) * buste.rotation;
    }

    private void Hocher(float amplitude, float duree, float maintenant)
    {
        amplitudeHochement = amplitude;
        dureeHochement = duree;
        debutHochement = maintenant;
    }

    // Où regarder : le candidat, le collègue qui vient de commencer à parler, ou un coup d'œil en cours
    private Vector3? PointRegarde(bool jeParle, float maintenant)
    {
        if (cible == null) return null;

        object qui = parleur;
        if (!ReferenceEquals(qui, dernierParleur))
        {
            dernierParleur = qui;
            debutParoleAutre = maintenant;
        }

        if (!jeParle && qui is GameObject collegue && collegue != null
            && maintenant - debutParoleAutre < dureeRegardCollegue)
        {
            IntervieweurAnime autre = collegue.GetComponent<IntervieweurAnime>();
            if (autre != null && autre.present && autre.tete != null)
                return autre.tete.position;
        }

        if (!jeParle && qui == null && maintenant < finCoupOeil)
            return pointCoupOeil;

        return cible.position;
    }

    private IntervieweurAnime CollegueAuHasard()
    {
        var choix = new List<IntervieweurAnime>();
        foreach (IntervieweurAnime a in tous)
            if (a != null && a != this && a.present && a.tete != null) choix.Add(a);
        return choix.Count == 0 ? null : choix[Random.Range(0, choix.Count)];
    }

    // Volume de la voix lue (0..1), mesuré une seule fois par image pour tous
    private static float VolumeVoix()
    {
        if (imageVolume == Time.frameCount) return volumeVoix;
        imageVolume = Time.frameCount;

        AudioListener.GetOutputData(echantillons, 0);
        float somme = 0f;
        foreach (float e in echantillons) somme += e * e;
        float rms = Mathf.Sqrt(somme / echantillons.Length);
        volumeVoix = Mathf.Lerp(volumeVoix, Mathf.Clamp01(rms * 8f), 0.5f);
        return volumeVoix;
    }

    // Niveau du micro du candidat (RMS), mesuré une seule fois par image
    private static float NiveauMicro()
    {
        if (imageMicro == Time.frameCount) return niveauMicro;
        imageMicro = Time.frameCount;

        if (entrevue == null && Time.unscaledTime >= prochaineRecherche)
        {
            entrevue = FindAnyObjectByType<EntrevueController>();
            prochaineRecherche = Time.unscaledTime + 2f;
        }

        AudioClip clip = entrevue != null ? entrevue.MicClip : null;
        string micro = entrevue != null ? entrevue.MicDevice : null;
        if (clip == null || string.IsNullOrEmpty(micro) || !Microphone.IsRecording(micro))
            return niveauMicro = 0f;

        int position = Microphone.GetPosition(micro) - echantillons.Length;
        if (position < 0 || position + echantillons.Length > clip.samples)
            return niveauMicro;

        clip.GetData(echantillons, position);
        float somme = 0f;
        foreach (float e in echantillons) somme += e * e;
        niveauMicro = Mathf.Sqrt(somme / echantillons.Length);

        // On garde "le candidat parle" un peu après chaque son (pauses entre les mots)
        if (niveauMicro > 0.02f) finParoleCandidat = Time.time + 0.8f;
        return niveauMicro;
    }

    private static Vector3 Plat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    // Os d'un modèle non humanoïde : "mixamorig:Head", "Head"... (jamais "HeadTop_End")
    private static Transform ChercherOs(Transform racine, string nom)
    {
        var file = new Queue<Transform>();
        file.Enqueue(racine);
        while (file.Count > 0)
        {
            Transform t = file.Dequeue();
            if (t.name == nom || t.name.EndsWith(":" + nom))
                return t;
            foreach (Transform enfant in t)
                file.Enqueue(enfant);
        }
        return null;
    }
}

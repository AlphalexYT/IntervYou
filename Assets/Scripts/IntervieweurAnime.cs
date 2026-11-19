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
//
// ===================== GUIDE POUR MODIFIER CE FICHIER =====================
// QUI L'UTILISE
//  - IntegrationScene3D.AfficherCamera() appelle Installer() : ajoute ce composant aux intervieweurs
//    présents (tirés au sort par S_Controler) et donne la caméra du candidat comme cible du regard.
//  - S_Controler2 (voix, Assets/Scripts/UI/S_Controller.cs) appelle Parole(qui, true/false) autour de
//    chaque phrase lue, et Silence() quand on coupe la voix.
//  - TextToSpeechService appelle AppliquerVoix() au début de chaque lecture (hauteur + gauche/droite).
//  - CameraVivante lit TeteDuParleur() pour se tourner vers celui qui parle.
//
// ORDRE D'EXÉCUTION À CHAQUE IMAGE (important pour comprendre les rotations)
//  1. Update()      : demande l'animation "Talking" à l'Animator (s'il a ce paramètre).
//  2. L'Animator    : Unity calcule la pose de base (assis, respiration de l'animation, etc.).
//  3. LateUpdate()  : ce script AJOUTE de petites rotations par-dessus cette pose :
//                     posture du buste -> regard (cou + tête) -> gestes (hochements, inclinaison).
//  Comme l'Animator réécrit les os à chaque image, nos corrections ne s'accumulent pas. Exception :
//  un personnage hors caméra peut ne pas être réévalué (culling) ; osTouches/osBase/osEcrit servent
//  alors à repartir de la pose de l'Animator au lieu de tourner un peu plus à chaque image.
//
// POUR CHANGER LE COMPORTEMENT
//  - Rapidité / amplitude du regard et des gestes : champs [SerializeField] de la section "Réglages"
//    (angleMax, vitesseRegard, amplitudeGestes, dureeRegardCollegue). Ils sont visibles dans
//    l'inspecteur si on met le composant à la main sur un intervieweur.
//  - Fréquence des hochements d'écoute, coups d'œil, changements de posture : PlanifierComportements()
//    (les Random.Range(min, max) sont des durées en secondes).
//  - Respiration : AppliquerPosture() (4.2 s par respiration, 0.9 degré d'amplitude).
//  - Voix : hauteur par personne dans le composant IntervieweurVoix (champ Hauteur), sinon répartie
//    automatiquement dans HauteurVoix().
//  - Nouvelle animation de parole : ajouter un paramètre bool "Talking" dans l'Animator Controller de
//    l'intervieweur ; ce script l'activera tout seul (sinon il se contente de bouger la tête).
//
// PIÈGES
//  - Les angles sont en DEGRÉS. Une valeur trop grande (ex. amplitudeGestes = 30) donne des mouvements
//    de tête irréalistes.
//  - Les os sont trouvés par le squelette humanoïde (Animator) ou, à défaut, par leur nom ("Head", "Neck",
//    "Spine1", "Spine", éventuellement préfixés "mixamorig:"). Un modèle avec d'autres noms d'os
//    n'aura pas de regard animé (un avertissement [3D] est écrit dans la console).
//  - "parleur" peut être écrit depuis la tâche de synthèse vocale (hors thread principal) : il est
//    volatile et on ne fait que le comparer, jamais l'utiliser pour appeler l'API Unity hors thread.
// ==========================================================================
public class IntervieweurAnime : MonoBehaviour
{
    // ---------------- Partagé entre tous les intervieweurs ----------------

    // Les champs "static" sont communs à tous les intervieweurs (un seul parleur, une seule caméra, etc.).
    private static readonly List<IntervieweurAnime> tous = new List<IntervieweurAnime>();   // tous les intervieweurs qui ont ce composant
    private static volatile object parleur;      // GameObject qui parle (peut être écrit hors du thread principal)
    private static Transform cible;              // caméra du candidat
    private static readonly float[] echantillons = new float[256];   // tampon audio réutilisé (évite d'allouer à chaque image)
    private static int imageVolume = -1;         // numéro d'image où volumeVoix a été mesuré (une mesure par image)
    private static float volumeVoix;             // volume lissé de la voix lue (0..1)

    // Micro du candidat (écoute active)
    private static EntrevueController entrevue;  // fournit le micro (MicClip / MicDevice) ; recherché toutes les 2 s s'il manque
    private static float prochaineRecherche;
    private static int imageMicro = -1;          // numéro d'image où niveauMicro a été mesuré
    private static float niveauMicro;            // niveau RMS du micro (environ 0.02 = voix faible)
    private static float finParoleCandidat;      // le candidat est considéré comme "en train de parler" jusqu'à ce moment

    // Appelée quand la caméra de la salle est affichée : seuls les intervieweurs présents s'animent
    // (ceux qui sont ailleurs dans la scène gardent leur animation d'origine, sans regard ni gestes).
    public static void Installer(GameObject[] presents, Transform cameraCandidat)
    {
        cible = cameraCandidat;
        // D'abord, plus personne n'est présent (nouveau tirage de salle)...
        foreach (IntervieweurAnime a in tous)
            if (a != null) a.present = false;

        if (presents == null) return;
        // ...puis on marque ceux du tirage actuel (le composant est ajouté la première fois seulement).
        foreach (GameObject go in presents)
        {
            if (go == null) continue;
            IntervieweurAnime a = go.GetComponent<IntervieweurAnime>();
            if (a == null) a = go.AddComponent<IntervieweurAnime>();
            a.present = true;
        }
    }

    // Appelées par S_Controler2 autour de la lecture vocale d'une question :
    // Parole(qui, true) au début, Parole(qui, false) à la fin. On ne remet "parleur" à null que si
    // c'est bien la même personne qui s'arrête (une autre a pu commencer entre-temps).
    public static void Parole(GameObject qui, bool parle)
    {
        if (parle) parleur = qui;
        else if (ReferenceEquals(parleur, qui)) parleur = null;
    }

    // Plus personne ne parle (voix coupée, fin de l'entrevue).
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

    // Hauteur de voix déjà calculée pour chaque intervieweur (pour qu'elle ne change pas d'une phrase à l'autre)
    private static readonly Dictionary<GameObject, float> hauteurs = new Dictionary<GameObject, float>();

    // Appelée par TextToSpeechService quand la lecture d'une question commence.
    // Règle la source audio : pitch = hauteur de voix (1 = normale, < 1 plus grave, > 1 plus aiguë)
    // et panStereo = position gauche/droite (-1 = tout à gauche, 0 = centre, 1 = tout à droite).
    public static void AppliquerVoix(AudioSource source)
    {
        if (source == null) return;

        GameObject qui = parleur as GameObject;
        if (qui == null)
        {
            // Personne d'identifié (ex. phrase lue sans intervieweur) : voix normale, au centre
            source.pitch = 1f;
            source.panStereo = 0f;
            return;
        }

        source.pitch = HauteurVoix(qui);

        // Gauche / droite selon la place de l'intervieweur à l'écran :
        // WorldToViewportPoint donne x = 0 au bord gauche de l'image et 1 au bord droit (z > 0 = devant la caméra).
        // (x - 0.5) * 0.9 transforme cela en -0.45..0.45 : un effet léger, la voix reste audible des deux côtés.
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

    // Hauteur fixe par personne : réglée dans IntervieweurVoix, sinon répartie entre les personnes du même genre.
    // Exemple sans réglage : 3 hommes -> 0.91, 0.99, 1.07 (du plus grave au plus aigu, dans l'ordre alphabétique
    // de leur nom dans la scène). Ainsi deux intervieweurs du même genre n'ont jamais exactement la même voix.
    public static float HauteurVoix(GameObject qui)
    {
        if (hauteurs.TryGetValue(qui, out float h)) return h;

        // 1. Valeur choisie à la main dans l'inspecteur (IntervieweurVoix.Hauteur, 0 = automatique)
        IntervieweurVoix fiche = qui.GetComponent<IntervieweurVoix>();
        if (fiche != null && fiche.Hauteur > 0.5f)
            return hauteurs[qui] = fiche.Hauteur;

        // 2. Répartition automatique entre "basse" et "haute" parmi les intervieweurs du même genre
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

    private bool present;                        // true = dans la salle tirée : il regarde, écoute et bouge
    private Animator animator;
    private Transform tete, cou, buste, colonne; // os modifiés (du haut vers le bas : tête, cou, poitrine, colonne)
    private Vector3 axeTete;                     // "devant" de la tête, dans le repère de l'os
    private bool calibre;                        // axeTete est calculé une seule fois, à la première image
    private bool aParamTalking;                  // l'Animator a un paramètre bool "Talking"
    private static readonly int HashTalking = Animator.StringToHash("Talking");

    private float poids;                         // 0 = animation d'origine, 1 = regard complet
    private Vector3 regardLisse;                 // direction du regard, lissée (évite les mouvements brusques)
    private float force;                         // intensité des gestes de parole (0..1)
    private float phase;                         // décalage aléatoire : tous les intervieweurs ne bougent pas en même temps
    private bool parlaitAvant;                   // pour détecter la fin d'une phrase (hochement "à vous")
    private object dernierParleur;               // parleur de l'image précédente (détecte qu'un collègue commence)
    private float debutParoleAutre;              // moment où le parleur actuel a commencé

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

    // Recherche des os et du paramètre "Talking", une seule fois quand le composant est ajouté
    private void Awake()
    {
        // Squelette humanoïde : Unity connaît les os par leur rôle (HumanBodyBones) ; sinon on les cherche par nom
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

        // Premiers événements à des moments différents pour chaque intervieweur (secondes)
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

    // Composant désactivé : on arrête l'animation de parole pour ne pas la laisser tourner en boucle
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

    // Appelé APRÈS l'Animator : c'est ici que la pose est corrigée (voir "ORDRE D'EXÉCUTION" en haut du fichier)
    private void LateUpdate()
    {
        if (tete == null) return;
        float dt = Time.deltaTime;          // durée de l'image (s) : rend les mouvements indépendants des FPS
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
        // (au-delà de 95° à l'horizontale, tourner la tête serait impossible pour un vrai humain).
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
        // MoveTowards avance d'au plus "dt * vitesse" par image : le regard s'installe en ~0.7 s,
        // les gestes de parole en ~0.4 s (pas de saut brusque quand quelqu'un commence ou s'arrête).
        poids = Mathf.MoveTowards(poids, poidsVoulu, dt * 1.5f);
        force = Mathf.MoveTowards(force, jeParle ? 1f : 0f, dt * 2.5f);

        if (jeParle != parlaitAvant)
        {
            if (parlaitAvant) Hocher(9f, 0.7f, maintenant);      // fin de la question : "à vous"
            parlaitAvant = jeParle;
        }

        // Plus rien à faire (absent et tous les effets sont retombés à 0) : on laisse l'Animator seul
        if (!present && poids <= 0.001f && force <= 0.001f && maintenant > debutHochement + dureeHochement)
            return;

        // On mémorise la pose calculée par l'Animator avant de la modifier
        for (int i = 0; i < osTouches.Length; i++)
            if (osTouches[i] != null) osBase[i] = osTouches[i].localRotation;

        // 1. Posture et respiration (buste), avant le regard pour que la tête compense
        AppliquerPosture(dt, maintenant);

        // 2. Regard : correction partagée entre le cou (40 %) et la tête (60 %)
        // Lissage exponentiel : 1 - exp(-vitesse * dt) est la part du chemin parcourue pendant cette image ;
        // le résultat est le même quel que soit le nombre d'images par seconde.
        if (dir != Vector3.zero)
            regardLisse = regardLisse == Vector3.zero ? dir : Vector3.Slerp(regardLisse, dir, 1f - Mathf.Exp(-vitesseRegard * dt));
        if (regardLisse == Vector3.zero)
            regardLisse = tete.rotation * axeTete;

        // Rotation qui amène "devant la tête" vers la direction voulue, décomposée en angle + axe.
        // L'angle est limité à ±angleMax puis multiplié par le poids (0 = pas de correction).
        Vector3 devant = tete.rotation * axeTete;
        Quaternion delta = Quaternion.FromToRotation(devant, regardLisse);
        delta.ToAngleAxis(out float angle, out Vector3 axe);
        if (angle > 180f) angle -= 360f;                                     // ramène dans -180..180
        if (float.IsNaN(axe.x) || axe == Vector3.zero) { angle = 0f; axe = Vector3.up; }   // directions identiques : rien à tourner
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
        // Les trois rotations ajoutées à la tête (en degrés) :
        //   hochement   = oui de la tête (autour de l'axe gauche-droite du regard)
        //   lacet       = petit non / regard qui flotte (autour de la verticale)
        //   inclinaison = tête penchée sur le côté (autour de l'axe du regard)
        // PerlinNoise donne un bruit doux entre 0 et 1 : (bruit - 0.5) * 2 * amplitude varie lentement
        // entre -amplitude et +amplitude, sans à-coups (contrairement à Random.value).
        Vector3 axeHochement = Vector3.Cross(Vector3.up, regardLisse);
        if (axeHochement.sqrMagnitude < 0.0001f) axeHochement = transform.right;
        axeHochement.Normalize();

        float t = maintenant + phase;
        float vie = present ? 1f : 0f;     // les petits mouvements naturels seulement dans la salle tirée
        float hochement = (Mathf.PerlinNoise(t * 0.35f, 1.1f) - 0.5f) * 3f * vie;     // petits mouvements de tête
        float lacet = (Mathf.PerlinNoise(2.3f, t * 0.3f) - 0.5f) * 4f * vie;
        float inclinaison = 0f;

        // Pendant qu'il parle : la tête bouge davantage quand la voix est plus forte (volume 0..1)
        if (force > 0f)
        {
            float voix = jeParle ? VolumeVoix() : 0f;
            hochement += (Mathf.PerlinNoise(t * 1.7f, 0.3f) - 0.5f) * 2f * amplitudeGestes * (0.35f + voix) * force;
            inclinaison += (Mathf.PerlinNoise(0.7f, t * 0.8f) - 0.5f) * 2f * amplitudeGestes * 0.5f * force;
        }

        // Hochement programmé (Hocher) : u va de 0 à 1 pendant sa durée ; sin(u * PI) monte puis redescend,
        // ce qui donne un seul mouvement "oui" qui revient à la position de départ.
        float u = (maintenant - debutHochement) / dureeHochement;
        if (u >= 0f && u <= 1f)
            hochement += Mathf.Sin(u * Mathf.PI) * amplitudeHochement;

        // Tête légèrement penchée pendant que le candidat parle (écoute attentive), redressée ensuite
        inclinaisonEcoute = Mathf.MoveTowards(inclinaisonEcoute, candidatParle ? inclinaisonEcouteVoulue : 0f, dt * 4f);
        inclinaison += inclinaisonEcoute;

        // Les rotations sont multipliées À GAUCHE : elles s'appliquent dans le repère du monde,
        // par-dessus la rotation actuelle de la tête.
        tete.rotation = Quaternion.AngleAxis(hochement, axeHochement)
                      * Quaternion.AngleAxis(lacet, Vector3.up)
                      * Quaternion.AngleAxis(inclinaison, regardLisse)
                      * tete.rotation;

        // On note ce qu'on a écrit : si l'Animator ne réécrit pas les os à la prochaine image,
        // le début de LateUpdate repartira de osBase au lieu d'ajouter encore nos rotations.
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

    // Posture lente (colonne : tourner / se pencher de quelques degrés) et respiration (poitrine)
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

    // Programme un hochement "oui" : amplitude en degrés, durée en secondes (joué dans LateUpdate)
    private void Hocher(float amplitude, float duree, float maintenant)
    {
        amplitudeHochement = amplitude;
        dureeHochement = duree;
        debutHochement = maintenant;
    }

    // Où regarder : le candidat, le collègue qui vient de commencer à parler, ou un coup d'œil en cours.
    // Priorité : 1) collègue qui commence à parler (pendant dureeRegardCollegue secondes),
    //            2) coup d'œil en cours (notes ou collègue), 3) le candidat (cas normal).
    // Retourne null s'il n'y a pas de caméra : le regard n'est alors pas corrigé.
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

    // Un autre intervieweur présent, au hasard (null s'il est seul dans la salle)
    private IntervieweurAnime CollegueAuHasard()
    {
        var choix = new List<IntervieweurAnime>();
        foreach (IntervieweurAnime a in tous)
            if (a != null && a != this && a.present && a.tete != null) choix.Add(a);
        return choix.Count == 0 ? null : choix[Random.Range(0, choix.Count)];
    }

    // Volume de la voix lue (0..1), mesuré une seule fois par image pour tous.
    // GetOutputData lit ce que l'AudioListener entend ; la moyenne quadratique (RMS) donne le volume,
    // * 8 le ramène vers 0..1 pour une voix normale, et le Lerp lisse les variations d'une image à l'autre.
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

    // Niveau du micro du candidat (RMS), mesuré une seule fois par image.
    // Le micro enregistre dans un AudioClip en boucle : on lit les 256 derniers échantillons avant la
    // position d'écriture actuelle. Seuil "le candidat parle" : 0.02 (à monter si le bruit ambiant
    // fait hocher la tête des intervieweurs alors que personne ne parle).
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

    // Même vecteur sans la composante verticale (pour comparer des directions "au sol")
    private static Vector3 Plat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    // Os d'un modèle non humanoïde : "mixamorig:Head", "Head"... (jamais "HeadTop_End")
    // Parcours en largeur (niveau par niveau) : on trouve l'os le plus proche de la racine.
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

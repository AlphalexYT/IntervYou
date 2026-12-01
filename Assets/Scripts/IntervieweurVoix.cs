using System.Collections.Generic;
using UnityEngine;

// À mettre sur CHAQUE personnage intervieweur (une seule fois, dans l'inspecteur).
// Indique quelle voix il a quand il pose une question : Female = Amy, Male = Ryan.
// Règle aussi la hauteur de sa voix et le son gauche/droite selon sa place (AppliquerVoix).
public class IntervieweurVoix : MonoBehaviour
{
    public InterviewerGender Genre = InterviewerGender.Unassigned;

    // Hauteur de la voix de CE personnage (1 = voix du modèle). 0 = automatique :
    // les intervieweurs du même genre reçoivent chacun une hauteur différente (HauteurVoix).
    [Range(0f, 1.2f)] public float Hauteur = 0f;

    // Hauteur de voix déjà calculée pour chaque intervieweur (pour qu'elle ne change pas d'une phrase à l'autre)
    private static readonly Dictionary<GameObject, float> hauteurs = new Dictionary<GameObject, float>();

    // Appelée par TextToSpeechService quand la lecture d'une question commence.
    // Règle la source audio : pitch = hauteur de voix (1 = normale, < 1 plus grave, > 1 plus aiguë)
    // et panStereo = position gauche/droite (-1 = tout à gauche, 0 = centre, 1 = tout à droite).
    // Qui parle vient de IntervieweurAnime (S_Controler2 appelle IntervieweurAnime.Parole avant de lire).
    public static void AppliquerVoix(AudioSource source)
    {
        if (source == null) return;

        GameObject qui = IntervieweurAnime.Parleur();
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
        Camera cam = IntervieweurAnime.CameraCandidat();
        Transform tete = IntervieweurAnime.TeteDe(qui);
        if (cam != null && tete != null)
        {
            Vector3 v = cam.WorldToViewportPoint(tete.position);
            if (v.z > 0f) pan = Mathf.Clamp((v.x - 0.5f) * 0.9f, -0.45f, 0.45f);
        }
        source.panStereo = pan;
    }

    // Hauteur fixe par personne : réglée dans le champ Hauteur, sinon répartie entre les personnes du même genre.
    // Exemple sans réglage : 3 hommes -> 0.91, 0.99, 1.07 (du plus grave au plus aigu, dans l'ordre alphabétique
    // de leur nom dans la scène). Ainsi deux intervieweurs du même genre n'ont jamais exactement la même voix.
    public static float HauteurVoix(GameObject qui)
    {
        if (hauteurs.TryGetValue(qui, out float h)) return h;

        // 1. Valeur choisie à la main dans l'inspecteur (Hauteur, 0 = automatique)
        IntervieweurVoix fiche = qui.GetComponent<IntervieweurVoix>();
        if (fiche != null && fiche.Hauteur > 0.5f)
            return hauteurs[qui] = fiche.Hauteur;

        // 2. Répartition automatique entre "basse" et "haute" parmi les intervieweurs du même genre
        bool femme = fiche != null && fiche.Genre == InterviewerGender.Female;
        var memeGenre = new List<IntervieweurVoix>();
        // foreach (IntervieweurVoix v in FindObjectsByType<IntervieweurVoix>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        // Code ajusté pour enveler l'obscelence
        foreach (IntervieweurVoix v in FindObjectsByType<IntervieweurVoix>(FindObjectsInactive.Include))
            if ((v.Genre == InterviewerGender.Female) == femme) memeGenre.Add(v);
        memeGenre.Sort((x, y) => string.CompareOrdinal(x.gameObject.name, y.gameObject.name));

        int i = fiche != null ? memeGenre.IndexOf(fiche) : -1;
        int n = memeGenre.Count;
        float basse = femme ? 0.95f : 0.91f, haute = femme ? 1.06f : 1.07f;
        h = (i < 0 || n <= 1) ? 1f : Mathf.Lerp(basse, haute, (float)i / (n - 1));
        return hauteurs[qui] = h;
    }
}

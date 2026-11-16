using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Fait se lever / s'asseoir un intervieweur PAR-DESSUS son Animator, sans modifier son contrôleur :
// un petit graphe mélange le contrôleur d'origine et le clip "Stand To Sit", avec un fondu.
//  - SeLever()  : le clip joué à l'envers, puis la pose debout est gardée ;
//  - SAsseoir() : le clip joué à l'endroit ; vers la fin, fondu vers l'animation assise d'origine.
// L'intervieweur reste à sa place (pas de root motion) et retrouve exactement sa position à la fin.
// Ajouté par le code (ScenarioEntrevue) : la scène n'est pas modifiée.
//
// ===================== GUIDE POUR MODIFIER CE FICHIER =====================
// PRINCIPE (Playables API de Unity)
//  Un PlayableGraph est un petit "circuit" d'animation qu'on construit par le code :
//
//      [Contrôleur d'origine de l'intervieweur] --entrée 0--\
//                                                          [Mixer] --> [Sortie vers l'Animator]
//      [Clip "Stand To Sit"]                   --entrée 1--/
//
//  Le mixer mélange ses deux entrées selon des poids : (1 - poidsClip) pour le contrôleur, poidsClip
//  pour le clip. poidsClip passe de 0 à 1 (ou de 1 à 0) en "Fondu" secondes : c'est le fondu entre
//  l'animation assise d'origine et le mouvement de se lever / s'asseoir.
//  Quand le mouvement est fini et le poids revenu à 0, le graphe est détruit (RevenirTout) et
//  l'Animator retrouve exactement son fonctionnement normal.
//
// QUI L'UTILISE
//  - ScenarioEntrevue (entrée et sortie de la salle) : De(intervieweur), puis SeLever / SAsseoir /
//    Revenir, et Termine pour attendre la fin du mouvement. RevenirTout quand on quitte l'entrevue.
//  - Le clip vient de AnimationsEntrevue (asset Resources/AnimationsEntrevue.asset).
//
// POUR CHANGER LE COMPORTEMENT
//  - Durée du fondu : constante Fondu (secondes).
//  - Moment où l'on rend la main à l'animation assise pendant SAsseoir : 0.72 (= 72 % du clip).
//    Plus petit = l'intervieweur "tombe" plus tôt dans sa pose assise ; plus grand = il risque de
//    s'asseoir trop haut, car sans root motion le bas du clip ne correspond pas à la chaise.
//  - Autre animation : changer le clip dans l'asset AnimationsEntrevue (il doit être HUMANOÏDE,
//    sinon il ne peut pas être appliqué aux intervieweurs).
//
// PIÈGES
//  - Root motion désactivé pendant le mouvement : l'intervieweur ne se déplace pas, il reste à sa place.
//    La position et la rotation d'origine sont remises exactement à la fin (RevenirTout).
//  - Un intervieweur sans squelette humanoïde ou sans Animator Controller n'est pas "Disponible" :
//    il reste simplement assis (aucune erreur).
//  - Le temps du clip ne doit jamais atteindre exactement 0 ou sa longueur : la "Marge" évite que le
//    clip boucle ou saute à la fin.
// ==========================================================================
public class PostureIntervieweur : MonoBehaviour
{
    private const float Fondu = 0.35f;     // durée du fondu contrôleur <-> clip (secondes)
    private const float Marge = 0.03f;     // marge aux extrémités du clip (secondes)

    private Animator animator;
    private PlayableGraph graphe;                 // le "circuit" d'animation (créé à la demande)
    private AnimationMixerPlayable melange;       // mixer à 2 entrées : 0 = contrôleur d'origine, 1 = clip
    private AnimationClipPlayable clipJoue;       // le clip "Stand To Sit" en cours
    private float poidsClip, poidsVoulu;          // poids actuel du clip et poids visé (0 = contrôleur seul)
    private bool aLEnvers;                        // true = clip joué à l'envers (se lever)
    private double revenirA = -1;          // temps du clip où l'on rend la main au contrôleur (s'asseoir)
    private bool rootMotionAvant;                 // réglage d'origine, remis à la fin
    private Vector3 positionAvant;                // position d'origine, remise à la fin
    private Quaternion rotationAvant;             // rotation d'origine, remise à la fin
    private bool actif;                           // true tant que le graphe existe

    // true si cet intervieweur peut se lever / s'asseoir (squelette humanoïde + Animator Controller)
    public bool Disponible => animator != null && animator.isHuman && animator.runtimeAnimatorController != null;
    public bool EstDebout { get; private set; }

    // true quand le mouvement en cours est fini (ou qu'il n'y en a pas)
    public bool Termine
    {
        get
        {
            if (!actif || !clipJoue.IsValid()) return true;
            double t = clipJoue.GetTime();
            return aLEnvers ? t <= Marge : t >= Longueur() - Marge;
        }
    }

    // Le composant de cet intervieweur (ajouté la première fois)
    public static PostureIntervieweur De(GameObject intervieweur)
    {
        PostureIntervieweur p = intervieweur.GetComponent<PostureIntervieweur>();
        if (p == null) p = intervieweur.AddComponent<PostureIntervieweur>();
        return p;
    }

    private void Awake()
    {
        animator = GetComponentInChildren<Animator>();
    }

    // Se lever : le clip "debout -> assis" part de sa fin (assis) et est lu à vitesse -1 (à l'envers),
    // il se termine donc sur la pose debout, gardée ensuite (voir Update).
    public void SeLever(AnimationClip deboutVersAssis)
    {
        if (!Jouer(deboutVersAssis)) return;
        aLEnvers = true;
        revenirA = -1;
        clipJoue.SetTime(Longueur() - Marge);
        clipJoue.SetSpeed(-1);
        EstDebout = true;
    }

    // S'asseoir : le même clip lu normalement (debout -> assis) ; à 72 % du clip, le poids redescend
    // vers 0 et l'animation assise d'origine reprend la main en douceur.
    public void SAsseoir(AnimationClip deboutVersAssis)
    {
        if (!Jouer(deboutVersAssis)) return;
        aLEnvers = false;
        clipJoue.SetTime(0);
        clipJoue.SetSpeed(1);
        // Sans root motion, la fin du clip serait un peu trop haute : on passe à l'animation assise avant
        revenirA = Longueur() * 0.72;
        EstDebout = false;
    }

    // Prépare le graphe (s'il n'existe pas encore) et y branche le clip sur l'entrée 1 du mixer.
    // Retourne false si l'intervieweur ne peut pas être animé ainsi (il restera assis).
    private bool Jouer(AnimationClip clip)
    {
        if (!Disponible || clip == null) return false;

        if (!actif)
        {
            // Construction du graphe : contrôleur d'origine sur l'entrée 0 du mixer, mixer vers l'Animator
            graphe = PlayableGraph.Create(name + "_Posture");
            graphe.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var sortie = AnimationPlayableOutput.Create(graphe, "Posture", animator);
            melange = AnimationMixerPlayable.Create(graphe, 2);
            var controleur = AnimatorControllerPlayable.Create(graphe, animator.runtimeAnimatorController);
            graphe.Connect(controleur, 0, melange, 0);
            sortie.SetSourcePlayable(melange);
            rootMotionAvant = animator.applyRootMotion;
            positionAvant = animator.transform.position;
            rotationAvant = animator.transform.rotation;
            animator.applyRootMotion = false;    // l'intervieweur reste à sa place
            poidsClip = 0f;
            actif = true;
        }

        // Un mouvement était déjà en cours (ex. se rasseoir juste après s'être levé) : on remplace son clip
        if (clipJoue.IsValid())
        {
            graphe.Disconnect(melange, 1);
            clipJoue.Destroy();
        }
        // Nouveau clip sur l'entrée 1 ; le Foot IK garde les pieds bien posés au sol pendant le mouvement
        clipJoue = AnimationClipPlayable.Create(graphe, clip);
        clipJoue.SetApplyFootIK(true);
        clipJoue.SetDuration(clip.length);
        graphe.Connect(clipJoue, 0, melange, 1);
        poidsVoulu = 1f;
        Appliquer();
        graphe.Play();
        return true;
    }

    // Rend la main au contrôleur d'origine (fondu), puis détruit le graphe
    public void Revenir()
    {
        if (actif) poidsVoulu = 0f;
        EstDebout = false;
    }

    // Retour immédiat (fin d'entrevue, changement de salle)
    public void RevenirTout()
    {
        EstDebout = false;
        if (!actif) return;
        if (graphe.IsValid()) graphe.Destroy();
        animator.applyRootMotion = rootMotionAvant;
        animator.transform.SetPositionAndRotation(positionAvant, rotationAvant);
        actif = false;
        poidsClip = poidsVoulu = 0f;
        revenirA = -1;
    }

    // Durée du clip en cours (secondes), 0 s'il n'y en a pas
    private double Longueur()
    {
        return clipJoue.IsValid() ? clipJoue.GetAnimationClip().length : 0;
    }

    // À chaque image : garder la pose finale, déclencher le retour à l'animation assise, avancer le fondu
    private void Update()
    {
        if (!actif) return;

        if (clipJoue.IsValid())
        {
            double t = clipJoue.GetTime();
            // Garder la pose finale (debout quand on joue à l'envers)
            if (aLEnvers && t <= Marge) { clipJoue.SetTime(Marge); clipJoue.SetSpeed(0); }
            if (!aLEnvers && t >= Longueur() - Marge) { clipJoue.SetTime(Longueur() - Marge); clipJoue.SetSpeed(0); }
            if (!aLEnvers && revenirA > 0 && t >= revenirA) { revenirA = -1; poidsVoulu = 0f; }
        }

        // Le poids avance de 1 en "Fondu" secondes vers sa valeur visée
        poidsClip = Mathf.MoveTowards(poidsClip, poidsVoulu, Time.deltaTime / Fondu);
        Appliquer();

        // Fondu de retour terminé : on détruit le graphe, l'Animator reprend seul
        if (poidsVoulu == 0f && poidsClip == 0f)
            RevenirTout();
    }

    // Donne les poids au mixer : la somme fait toujours 1 (contrôleur + clip)
    private void Appliquer()
    {
        if (!melange.IsValid()) return;
        melange.SetInputWeight(0, 1f - poidsClip);
        melange.SetInputWeight(1, poidsClip);
    }

    // Toujours rendre l'intervieweur dans son état d'origine (sinon le graphe resterait branché)
    private void OnDisable()
    {
        RevenirTout();
    }

    private void OnDestroy()
    {
        RevenirTout();
    }
}

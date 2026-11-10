using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Fait se lever / s'asseoir un intervieweur PAR-DESSUS son Animator, sans modifier son contrôleur :
// un petit graphe mélange le contrôleur d'origine et le clip "Stand To Sit", avec un fondu.
//  - SeLever()  : le clip joué à l'envers, puis la pose debout est gardée ;
//  - SAsseoir() : le clip joué à l'endroit ; vers la fin, fondu vers l'animation assise d'origine.
// L'intervieweur reste à sa place (pas de root motion) et retrouve exactement sa position à la fin.
// Ajouté par le code (ScenarioEntrevue) : la scène n'est pas modifiée.
public class PostureIntervieweur : MonoBehaviour
{
    private const float Fondu = 0.35f;
    private const float Marge = 0.03f;

    private Animator animator;
    private PlayableGraph graphe;
    private AnimationMixerPlayable melange;
    private AnimationClipPlayable clipJoue;
    private float poidsClip, poidsVoulu;
    private bool aLEnvers;
    private double revenirA = -1;          // temps du clip où l'on rend la main au contrôleur (s'asseoir)
    private bool rootMotionAvant;
    private Vector3 positionAvant;
    private Quaternion rotationAvant;
    private bool actif;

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

    public void SeLever(AnimationClip deboutVersAssis)
    {
        if (!Jouer(deboutVersAssis)) return;
        aLEnvers = true;
        revenirA = -1;
        clipJoue.SetTime(Longueur() - Marge);
        clipJoue.SetSpeed(-1);
        EstDebout = true;
    }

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

    private bool Jouer(AnimationClip clip)
    {
        if (!Disponible || clip == null) return false;

        if (!actif)
        {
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

        if (clipJoue.IsValid())
        {
            graphe.Disconnect(melange, 1);
            clipJoue.Destroy();
        }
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

    private double Longueur()
    {
        return clipJoue.IsValid() ? clipJoue.GetAnimationClip().length : 0;
    }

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

        poidsClip = Mathf.MoveTowards(poidsClip, poidsVoulu, Time.deltaTime / Fondu);
        Appliquer();

        if (poidsVoulu == 0f && poidsClip == 0f)
            RevenirTout();
    }

    private void Appliquer()
    {
        if (!melange.IsValid()) return;
        melange.SetInputWeight(0, 1f - poidsClip);
        melange.SetInputWeight(1, poidsClip);
    }

    private void OnDisable()
    {
        RevenirTout();
    }

    private void OnDestroy()
    {
        RevenirTout();
    }
}

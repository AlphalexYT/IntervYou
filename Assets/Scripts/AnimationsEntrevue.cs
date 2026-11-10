using UnityEngine;

// Animation utilisée par l'entrée et la sortie de l'entrevue (ScenarioEntrevue).
// L'asset est dans Assets/Resources/AnimationsEntrevue.asset (chargé avec Resources.Load).
// Un seul clip humanoïde suffit : "Stand To Sit" (Mixamo). Joué à l'endroit, l'intervieweur s'assoit ;
// joué à l'envers, il se lève. Le clip "Sit To Stand" du projet n'est pas utilisé : il s'arrête avant
// la position debout (l'intervieweur resterait penché sur la table).
[CreateAssetMenu(menuName = "Interv_You/Animations d'entrevue", fileName = "AnimationsEntrevue")]
public class AnimationsEntrevue : ScriptableObject
{
    public AnimationClip DeboutVersAssis;   // fichier "Stand To Sit.fbx"

    private static AnimationsEntrevue instance;
    private static bool cherche;

    public static AnimationsEntrevue Charger()
    {
        if (!cherche)
        {
            cherche = true;
            instance = Resources.Load<AnimationsEntrevue>("AnimationsEntrevue");
            if (instance == null || instance.DeboutVersAssis == null)
                Debug.LogWarning("[Scenario] Resources/AnimationsEntrevue introuvable : les intervieweurs restent assis.");
        }
        return instance;
    }
}

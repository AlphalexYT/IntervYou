using UnityEngine;

// Animation utilisée par l'entrée et la sortie de l'entrevue (ScenarioEntrevue).
// L'asset est dans Assets/Resources/AnimationsEntrevue.asset (chargé avec Resources.Load).
// Un seul clip humanoïde suffit : "Stand To Sit" (Mixamo). Joué à l'endroit, l'intervieweur s'assoit ;
// joué à l'envers, il se lève. Le clip "Sit To Stand" du projet n'est pas utilisé : il s'arrête avant
// la position debout (l'intervieweur resterait penché sur la table).
//
// POUR CHANGER L'ANIMATION
//  1. Importer le nouveau clip dans le projet (FBX) et, dans l'onglet "Rig" de l'import, choisir
//     Animation Type = Humanoid (obligatoire pour l'appliquer aux intervieweurs).
//  2. Sélectionner Assets/Resources/AnimationsEntrevue.asset et glisser le clip dans "Debout Vers Assis".
//     Le clip doit aller de DEBOUT à ASSIS : PostureIntervieweur le joue à l'envers pour se lever.
//  3. Ne pas déplacer l'asset hors du dossier "Resources" et ne pas le renommer : il est chargé par son
//     nom avec Resources.Load("AnimationsEntrevue").
// Pour créer un nouvel asset de ce type : clic droit dans le Project > Create > Interv_You > Animations d'entrevue.
[CreateAssetMenu(menuName = "Interv_You/Animations d'entrevue", fileName = "AnimationsEntrevue")]
public class AnimationsEntrevue : ScriptableObject
{
    public AnimationClip DeboutVersAssis;   // fichier "Stand To Sit.fbx"

    private static AnimationsEntrevue instance;   // asset chargé une seule fois
    private static bool cherche;                  // true après la première tentative (évite de recharger à chaque appel)

    // L'asset d'animations, ou null s'il manque (les intervieweurs restent alors assis, l'entrevue continue)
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

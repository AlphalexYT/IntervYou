using UnityEngine;

// À mettre sur CHAQUE personnage intervieweur (une seule fois, dans l'inspecteur).
// Indique quelle voix il a quand il pose une question : Female = Amy, Male = Ryan.
public class IntervieweurVoix : MonoBehaviour
{
    public InterviewerGender Genre = InterviewerGender.Unassigned;

    // Hauteur de la voix de CE personnage (1 = voix du modèle). 0 = automatique :
    // les intervieweurs du même genre reçoivent chacun une hauteur différente (IntervieweurAnime.HauteurVoix).
    [Range(0f, 1.2f)] public float Hauteur = 0f;
}

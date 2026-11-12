using UnityEngine;

// À mettre sur CHAQUE personnage intervieweur (une seule fois, dans l'inspecteur).
// Indique quelle voix il a quand il pose une question : Female = Amy, Male = Ryan.
public class IntervieweurVoix : MonoBehaviour
{
    public InterviewerGender Genre = InterviewerGender.Unassigned;
}

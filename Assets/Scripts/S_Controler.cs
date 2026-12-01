// S_Controler.cs
// Programme écrit dans le cadre du cours de Projet d'entreprise et interrelations professionelles
// Programme écrit par: Alexandre Bouchard

using System;
using UnityEngine;

public class S_Controler : MonoBehaviour
{
    public delegate void InitInterview();
    public InitInterview initInterview;

    // Les références aux interviewers sont définies dans l'éditeur
    [SerializeField]
    GameObject[] interviewers;

    // Variables de numéro de salle et nombre d'interviewers
    public static int numSalle;
    public static int nbIntervs;

    GameObject[] intervs;

    // Construction des salles d'interview
    public struct SalleInterview
    {
        // Caméra de l'entretien
        public Camera cameraITV;
        // Caméra de la salle d'attente
        public Camera cameraAtt;
        // Variable qui stocke le nombre maximum qu'une salle d'entretien peut avoir
        public int max_intervs;
        // Vecteur de vecteurs de position pré-réglés pour acceuillir les interviewers
        public Vector3[] pos_interv;

    }

    // Vecteur pour utiliser la construction
    static SalleInterview[] salleInt;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // Pour chaque caméra dans la scène...
        foreach (var Camera in GameObject.FindGameObjectsWithTag("Camera"))
        {
            // ...on désactive
            Camera.GetComponent<Camera>().enabled = false;
        }

        initInterview += InitRooms;
        initInterview += InitInterviewers;

        if (initInterview != null)
        {
            initInterview();
        }
    }
    /// <summary>
    /// Initialisation des paramètres des salles d'entrevue selon le vecteur salleInt de la construction SalleInterview
    /// </summary>
    public void InitRooms()
    {
        // Initialisation du nombre de salles (3)
        salleInt = new SalleInterview[3];

        // La première salle peut avoir 3 intervieweurs maximum
        salleInt[0].max_intervs = 3;
        // Initialisation du nombre de positions, égal au nombre d'intervieweurs maximum
        salleInt[0].pos_interv = new Vector3[salleInt[0].max_intervs];
        // Référence à la caméra de la première salle d'entrevue
        salleInt[0].cameraITV = GameObject.Find("Cam_Conference").GetComponent<Camera>();
        // Référence à la caméra de la première salle d'attente
        salleInt[0].cameraAtt = GameObject.Find("Cam_AttConf").GetComponent<Camera>();
        // Initiatilation des positions des interviewers
        salleInt[0].pos_interv[0] = new Vector3(94.692f, 9.615f, 42.791f);
        salleInt[0].pos_interv[1] = new Vector3(95.614f, 9.631f, 42.791f);
        salleInt[0].pos_interv[2] = new Vector3(96.665f, 9.631f, 42.791f);

        // La deuxième salle peut avoir 2 interviewers maximum
        salleInt[1].max_intervs = 2;
        // Initialisation du nombre de positions, égal au nombre d'intervieweurs maximum
        salleInt[1].pos_interv = new Vector3[salleInt[1].max_intervs];
        // Référence à la caméra de la deuxième salle d'entrevue
        salleInt[1].cameraITV = GameObject.Find("Cam_Bureau").GetComponent<Camera>();
        // Référence à la caméra de la deuxième salle d'attente
        salleInt[1].cameraAtt = GameObject.Find("Cam_AttBure").GetComponent<Camera>();
        // Initiatilation des positions des interviewers
        salleInt[1].pos_interv[0] = new Vector3(86.308f, 0.507f, 56.537f);
        salleInt[1].pos_interv[1] = new Vector3(86.308f, 0.507f, 57.849f);

        // La troisième salle peut avoir 3 intervieweurs maximum
        salleInt[2].max_intervs = 3;
        // Initialisation du nombre de positions, égal au nombre d'intervieweurs maximum
        salleInt[2].pos_interv = new Vector3[salleInt[2].max_intervs];
        // Référence à la caméra de la troisième salle d'entrevue
        salleInt[2].cameraITV = GameObject.Find("Cam_Planning").GetComponent<Camera>();
        // Référence à la caméra de la troisième salle d'attente
        salleInt[2].cameraAtt = GameObject.Find("Cam_AttPlan").GetComponent<Camera>();
        // Initialisation des positions des intervieweurs
        salleInt[2].pos_interv[0] = new Vector3(99.057f, 23f, 42.416f);
        salleInt[2].pos_interv[1] = new Vector3(100.532f, 23f, 42.387f);
        salleInt[2].pos_interv[2] = new Vector3(97.557f, 23f, 42.434f);
    }

    public void DeterminerIntervieweurs()
    {
        // Si on a pas qu'un intervieweur
        if (intervs.Length != 1)
            // Bloc try...catch qui essaie de prévenir les erreurs de dépassement du vecteur des intervieweurs de la salle
            try
            {
                // Tant que les intervieweurs ont des noms pareils (*assumant 3 intervieweurs maximum*)
                while (intervs[0].name == intervs[1].name
                    || intervs[1].name == intervs[2].name
                    || intervs[0].name == intervs[2].name)
                {
                    // ...on redétermine des nouvel intervieweur
                    intervs[1] = interviewers[UnityEngine.Random.Range(0, interviewers.Length)];
                    intervs[2] = interviewers[UnityEngine.Random.Range(0, interviewers.Length)];
                }
            }
            catch (IndexOutOfRangeException) // Si une erreur de dépassement de vecteur devrait arriver... (Donc on a que deux intervieweurs)
            {
                while (intervs[0].name == intervs[1].name)
                {
                    // On redétermine un nouvel intervieweur
                    intervs[1] = interviewers[UnityEngine.Random.Range(0, interviewers.Length)];
                }
            }
    }

    public void ResetInterviewersTransform()
    {
        foreach (GameObject i in interviewers)
        {
            i.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }
    }

    /// <summary>
    /// Initialisation de l'entrevue, détermination aléatoire de la salle, du nombre d'intervieweurs et lesquels d'entre eux vont être présents
    /// </summary>
    public void InitInterviewers()
    {
        ResetInterviewersTransform();

        // Détermination aléatoire du numéro de la salle, selon la longueur du vecteur de salleInt (le nombre de salles d'entrevue)
        numSalle = UnityEngine.Random.Range(0, salleInt.Length);
        // Détermination aléatoire du nombre d'intervieweurs, avec un minimum et 1 et un maximum égal au maximum d'intervieweurs de la salle déterminée aléatoirement
        nbIntervs = 1 + UnityEngine.Random.Range(0, salleInt[numSalle].max_intervs);
        // Initialisation du vecteur des références en GameObject des intervieweurs de la salle, ayant comme longueur le nombre d'intervieweurs présents
        intervs = new GameObject[nbIntervs];
        // Pour chaque intervieweur présent
        for (int i = 0; i < nbIntervs; i++)
        {
            // Détermination aléatoire d'un intervieweur entre ceux référencés dans l'éditeur
            intervs[i] = interviewers[UnityEngine.Random.Range(0, interviewers.Length)];
        }

        DeterminerIntervieweurs();

        // Pour chaque intervieweur déterminé...
        for (int i = 0; i < intervs.Length; i++)
        {
            // ... on replace cet intervieweur selon les positions supposées de la salle choisie...
            intervs[i].transform.position = salleInt[numSalle].pos_interv[i];
            // ...et si on est dans la deuxiéme salle...
            if (numSalle == 1)
                // On effectue une rotation du transform de cet intervieweur
                intervs[i].transform.eulerAngles = new(0, 90, 0);
        }
        // On active la caméra de la salle d'entrevue
        salleInt[numSalle].cameraITV.enabled = true;
        // On active la caméra de la salle d'attente
        salleInt[numSalle].cameraAtt.enabled = true;
    }

    // ---- Lecture seule pour l'interface étudiante (IntegrationScene3D, S_Controler2, ScenarioEntrevue) ----

    // Numéro de la salle tirée
    // public int NumSalle => numSalle;

    // Intervieweurs présents dans la salle tirée (sans doublon ; vide tant que rien n'est tiré)
    public GameObject[] IntervieweursPresents()
    {
        var presents = new System.Collections.Generic.List<GameObject>();
        if (intervs != null)
            foreach (GameObject g in intervs)
                if (g != null && !presents.Contains(g))
                    presents.Add(g);
        return presents.ToArray();
    }

    // Caméra d'une salle : celle de la salle d'attente (attente = true) ou celle de l'entrevue
    public static Camera CameraSalle(int salle, bool attente)
    {
        if (salleInt == null || salle < 0 || salle >= salleInt.Length)
            return null;
        return attente ? salleInt[salle].cameraAtt : salleInt[salle].cameraITV;
    }
}

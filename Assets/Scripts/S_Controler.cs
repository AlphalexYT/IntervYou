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
    int numSalle;
    int nbIntervs;


    GameObject[] intervs;

    // Position et rotation d'origine de chaque intervieweur (avant tout tirage).
    // À chaque tirage, tout le monde y retourne d'abord : les intervieweurs du tirage précédent
    // ne restent pas assis dans la salle, et la rotation de 90° de la salle Bureau ne les suit pas ailleurs.
    readonly System.Collections.Generic.Dictionary<GameObject, Pose> posesOrigine =
        new System.Collections.Generic.Dictionary<GameObject, Pose>();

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

    /// <summary>
    /// Initialisation de l'entrevue, détermination aléatoire de la salle, du nombre d'intervieweurs et lesquels d'entre eux vont être présents
    /// </summary>
    public void InitInterviewers()
    {
        // Détermination aléatoire du numéro de la salle, selon la longueur du vecteur de salleInt (le nombre de salles d'entrevue)
        numSalle = UnityEngine.Random.Range(0, salleInt.Length);
        // Détermination aléatoire du nombre d'intervieweurs, avec un minimum et 1 et un maximum égal au maximum d'intervieweurs de la salle déterminée aléatoirement
        nbIntervs = 1 + UnityEngine.Random.Range(0, salleInt[numSalle].max_intervs);
        // Jamais plus d'intervieweurs qu'il n'y en a dans l'éditeur (chacun ne peut être assis qu'une fois)
        nbIntervs = Mathf.Min(nbIntervs, interviewers.Length);

        // Tous les intervieweurs retournent d'abord à leur place d'origine (ceux du tirage précédent quittent la salle)
        foreach (GameObject g in interviewers)
        {
            if (g == null) continue;
            if (!posesOrigine.ContainsKey(g))
                posesOrigine[g] = new Pose(g.transform.position, g.transform.rotation);
            g.transform.SetPositionAndRotation(posesOrigine[g].position, posesOrigine[g].rotation);
        }

        // Tirage SANS remise : on mélange la liste et on prend les premiers (jamais deux fois la même personne)
        GameObject[] melange = (GameObject[])interviewers.Clone();
        for (int i = melange.Length - 1; i > 0; i--)
        {
            int k = UnityEngine.Random.Range(0, i + 1);
            GameObject temp = melange[i];
            melange[i] = melange[k];
            melange[k] = temp;
        }
        intervs = new GameObject[nbIntervs];
        Array.Copy(melange, intervs, nbIntervs);

        // Pour chaque intervieweur déterminé...
        for (int i = 0; i < intervs.Length; i++)
        {
            // ... on replace cet intervieweur selon les positions supposées de la salle choisie...
            intervs[i].transform.position = salleInt[numSalle].pos_interv[i];
            // ...et si on est dans la deuxiéme salle...
            if (numSalle == 1)
                // On effectue une rotation du transform de cet intervieweur
                intervs[i].transform.eulerAngles = new Vector3(0, 90, 0);
        }
        // On active la caméra de la salle d'entrevue
        salleInt[numSalle].cameraITV.enabled = true;
        // On active la caméra de la salle d'attente
        salleInt[numSalle].cameraAtt.enabled = true;
    }

    public void ResetInterviewersTransform()
    {
        foreach (GameObject i in interviewers)
        {
            i.transform.position = new Vector3(0, 0, 0);
        }
    }

    // Update is called once per frame
    void Update()
    {

    }
}

using System;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Windows.Speech;

public class S_Controler : MonoBehaviour
{
    [SerializeField]
    GameObject[] interviewers;

    float time;
    bool interaction = false;

    DictationRecognizer dictationRecog;
    PhraseRecognizer phraseRecog;

    int numSalle;
    int nbIntervs;

    GameObject[] intervs;

    struct SalleInterview
    {
        public Camera cameraITV;
        public Camera cameraAtt;
        public int max_intervs;
        public Vector3[] pos_interv;

    }

    static SalleInterview[] salleInt;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        dictationRecog = new DictationRecognizer();

        foreach (var item in GameObject.FindGameObjectsWithTag("Camera"))
        {
            // On désactive les caméras
            item.GetComponent<Camera>().enabled = false;
        }

        ParamsSalles();
        InitEntrevue(); // Laissé ici pour test, à retier pour le jeu officiel
    }

    void ParamsSalles()
    {
        /* ---------- SALLES D'INTERVIEW ---------- */
        salleInt = new SalleInterview[2];

        // Réglages salle de conférence
        salleInt[0].max_intervs = 3;
        salleInt[0].pos_interv = new Vector3[salleInt[0].max_intervs];
        salleInt[0].cameraITV = GameObject.Find("Cam_Conference").GetComponent<Camera>();
        // Positions salle de conférence
        salleInt[0].pos_interv[0] = new Vector3(94.692f, 9.632f, 42.791f);
        salleInt[0].pos_interv[1] = new Vector3(95.614f, 9.631f, 42.791f);
        salleInt[0].pos_interv[2] = new Vector3(96.665f, 9.631f, 42.791f);

        // Réglages salle du bureau
        salleInt[1].max_intervs = 2;
        salleInt[1].pos_interv = new Vector3[salleInt[1].max_intervs];
        salleInt[1].cameraITV = GameObject.Find("Cam_Bureau").GetComponent<Camera>();
        // Positions bureau
        salleInt[1].pos_interv[0] = new Vector3(86.308f, 0.507f, 56.537f);
        salleInt[1].pos_interv[0] = new Vector3(86.308f, 0.507f, 57.849f);
        // Ajouter les rotations de 90 degr�s en Y.

        salleInt[0].cameraAtt = GameObject.Find("Cam_AttConf").GetComponent<Camera>();
        salleInt[1].cameraAtt = GameObject.Find("Cam_AttBure").GetComponent<Camera>();
    }

    public void InitEntrevue()
    {
        numSalle = UnityEngine.Random.Range(0, salleInt.Length);
        nbIntervs = 1 + UnityEngine.Random.Range(0, salleInt[numSalle].max_intervs);
        intervs = new GameObject[nbIntervs];

        // On active les caméras qu'on a besoin
        salleInt[numSalle].cameraAtt.enabled = true;
        salleInt[numSalle].cameraITV.enabled = true;

        for (int i = 0; i < nbIntervs; i++)
        {
            intervs[i] = interviewers[UnityEngine.Random.Range(0, interviewers.Length)];
        }

        try
        {
            while (intervs[0].name == intervs[2].name || intervs[1].name == intervs[2].name)
            {
                intervs[2] = interviewers[UnityEngine.Random.Range(0, interviewers.Length)];
            }

        }
        catch (IndexOutOfRangeException)
        {

        }
        finally
        {
            if (intervs.Length != 1)
                while (intervs[0].name == intervs[1].name)
                {
                    intervs[1] = interviewers[UnityEngine.Random.Range(0, interviewers.Length)];
                }
        }

        for (int i = 0; i < intervs.Length; i++)
        {
            // On met les interviewers à la bonne place
            intervs[i].transform.position = salleInt[numSalle].pos_interv[i];
            if (numSalle == 1)
                intervs[i].transform.Rotate(new Vector3(0, 90, 0));
        }

        // On les fait regarder
        foreach (var item in GameObject.FindGameObjectsWithTag("Head"))
        {
            item.transform.LookAt(salleInt[numSalle].cameraITV.transform.position);
        }
    }

    // Update is called once per frame
    void Update()
    {

    }
}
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

    struct SalleInterview
    {
        public Camera cameraITV;
        public int max_intervs;
        public Vector3[] pos_interv;
    }

    static SalleInterview[] salleInt;

    struct SalleAttente
    {
        public Camera cameraAtt;
        public float pos_att;
    }

    SalleAttente[] salleAtt;
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        dictationRecog = new DictationRecognizer();

        ParamsSalles();
    }

    void ParamsSalles()
    {
        /* ---------- SALLES D'INTERVIEW ---------- */
        salleInt = new SalleInterview[5];

        salleInt[0].max_intervs = 3;
        salleInt[0].pos_interv = new Vector3[salleInt[0].max_intervs];
        salleInt[0].cameraITV = GameObject.Find("Cam_Conference").GetComponent<Camera>();
        salleInt[0].pos_interv[0] = new Vector3(94.692f, 9.615f, 42.791f);
        salleInt[0].pos_interv[1] = new Vector3(95.614f, 9.631f, 42.791f);
        salleInt[0].pos_interv[2] = new Vector3(96.665f, 9.631f, 42.791f);

        salleInt[1].max_intervs = 2;
        salleInt[1].pos_interv = new Vector3[salleInt[1].max_intervs];
        salleInt[1].cameraITV = GameObject.Find("Cam_Bureau").GetComponent<Camera>();
        salleInt[1].pos_interv[0] = new Vector3(86.308f, 0.507f, 56.537f);
        salleInt[1].pos_interv[0] = new Vector3(86.308f, 0.507f, 57.849f);
        // Ajouter les rotations de 90 degrés en Y.

        /* ---------- SALLES D'ATTENTES ---------- */
        salleAtt = new SalleAttente[5];

        salleAtt[0].cameraAtt = GameObject.Find("Cam_AttConf").GetComponent<Camera>();
        salleAtt[1].cameraAtt = GameObject.Find("Cam_AttBure").GetComponent<Camera>();
    }

    void Interaction()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        time = +Time.deltaTime;
        if (time < 10 && !interaction) Interaction(); 
    }
}

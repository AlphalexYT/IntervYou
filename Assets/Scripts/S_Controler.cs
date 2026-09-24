using UnityEngine;
using UnityEngine.Windows.Speech;

public class S_Controler : MonoBehaviour
{
    [SerializeField]
    GameObject Interviewer1, Interviewer2, Interviewer3;

    float time;
    bool interaction = false;

    DictationRecognizer dictationRecog;
    PhraseRecognizer phraseRecog;

    delegate void advCheckpoints();

    [SerializeField]
    public GameObject[] checkpoints;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // dictationRecog = new DictationRecognizer();
        
    }

    void Interaction()
    {
        interaction = true;
        Interviewer2.GetComponent<Animator>().SetBool("talking", true);
    }

    // Update is called once per frame
    void Update()
    {
        time = +Time.deltaTime;
        if (time < 10 && !interaction) Interaction(); 
    }
}

using UnityEngine;
using UnityEngine.Windows.Speech;

public class S_Controler : MonoBehaviour
{
    [SerializeField]
    GameObject Interviewer1, Interviewer2, Interviewer3;

    DictationRecognizer dictationRecog;
    PhraseRecognizer phraseRecog; 
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        dictationRecog = new DictationRecognizer();
    }

    

    // Update is called once per frame
    void Update()
    {
        
    }
}

using JetBrains.Rider.Unity.Editor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class S_Player : MonoBehaviour
{
    PlayerPrefs playerPrefs;

    Canvas ui;
    Component leUI;
    RawImage leFeed;
    WebCamTexture feed;
    WebCamDevice[] device;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        playerPrefs = new PlayerPrefs();

        leUI = GameObject.Find("InterviewUI").GetComponent<Canvas>();
        ui = (Canvas)leUI;

        leFeed = ui.GetComponent<RawImage>();
        
        device = new WebCamDevice[device.Length];
        feed = new WebCamTexture(device[0].name);

        leFeed.texture = feed;
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}

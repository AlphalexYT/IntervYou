using System;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

public class S_Mark : MonoBehaviour
{
    [SerializeField]
    GameObject player, head, controller;

    Vector3 destination, start, now;

    Collider collider;

    Animator anim;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        TurnToPlayer();
        controller = GameObject.Find("Controller");
        destination = controller.GetComponent<S_Controler>().checkpoints[0].transform.position;
        anim = GetComponent<Animator>();
        start = transform.position;
        anim.SetBool("walking", true);
    }

    // TurnToPlayer déclenché quand on veut que le personnage regarde le joueur.
    void TurnToPlayer()
    {
        player = GameObject.FindWithTag("Player");
        head = GameObject.Find("mixamorig7:Head");
        transform.LookAt(player.transform.position);
        new WaitForSeconds(3f);
    }

    // Called when player has acknowledged the interviewer
    void OnBouge()
    {
        transform.LookAt(destination);
        now = transform.position;
    }

    private void OnTriggerEnter(Collider other)
    {
        transform.position = controller.GetComponent<S_Controler>().checkpoints[1].transform.position;
        transform.LookAt(destination);
        anim.SetTrigger("sitting");
        anim.SetBool("walking", false);
        GetComponent<Collider>().enabled = false;
        GetComponent<Rigidbody>().useGravity = false;
    }

    // Update is called once per frame
    void Update()
    {
        OnBouge();
        if (anim.GetBool("walking"))
            transform.Translate(new Vector3(0, 0, 1) * Time.deltaTime);
    }
}

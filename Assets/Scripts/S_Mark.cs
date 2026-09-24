using UnityEngine;

public class S_Mark : MonoBehaviour
{
    [SerializeField]
    GameObject player, head, controller;

    Vector3 destination, start, now;

    Animator anim;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        TurnToPlayer();
        controller = GameObject.Find("Controller");
        destination = controller.GetComponent<S_Controler>().checkpoints[0].transform.position;
    }

    // TurnToPlayer déclenché quand on veut que le personnage regarde le joueur.
    void TurnToPlayer()
    {
        player = GameObject.FindWithTag("Player");
        head = GameObject.Find("mixamorig7:Head");
        transform.LookAt(player.transform.position);
    }

    // Called when player has acknowledged the interviewer
    void Locomotion()
    {
        transform.LookAt(destination);
        start = transform.position;

        anim.SetBool("Walking", true);

        // Brainstorm: lier la distance entre personnage et destination à une valeur de blend
        // en le reliant par rapport à la distance au point de départ
        // Calculer la distance de x et z de l'arrivée et de la destination.

        float a, b, c;
        float x1, z1, x2, z2;

        x1 = start.x;
        z1 = start.z;
        x2 = destination.x;
        z2 = destination.z;

        if (x1 > x2) a = x1 - x2; else a = x2 - x1;
        if (z1 > z2) b = z1 - z2; else b = z2 - z1;
        c = Mathf.Sqrt(Mathf.Pow(a, 2) + Mathf.Pow(b, 2));

    }

    // Update is called once per frame
    void Update()
    {
        now = transform.position;
    }
}

using JetBrains.Rider.Unity.Editor;
using UnityEngine;
using UnityEngine.InputSystem;

public class S_Player : MonoBehaviour
{
    float vitesse = 3f;
    Vector2 direction;
    PlayerPrefs playerPrefs;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }
    
    public void OnJump()
    {
        Rigidbody rb = GetComponent<Rigidbody>();
        rb.AddForce(new Vector3(0, 3, 0), ForceMode.Impulse);
    }

    public void OnMove(InputValue value)
    {
        direction = value.Get<Vector2>();
    }

    // Update is called once per frame
    void Update()
    {
        transform.Translate(new Vector3(0, 0f,direction.y) * vitesse * Time.deltaTime);
        transform.Rotate(new Vector3(0, direction.x,0) * (vitesse*50) * Time.deltaTime);
    }
}

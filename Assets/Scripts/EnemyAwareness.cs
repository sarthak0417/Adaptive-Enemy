using UnityEngine;

public class EnemyAwareness : MonoBehaviour
{
    public bool playerDetected = false;
    public Transform player;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerDetected = true;
            player = other.transform;

            Debug.Log("Player entered enemy awareness area");
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerDetected = false;
            player = null;

            Debug.Log("Player left enemy awareness area");
        }
    }
}
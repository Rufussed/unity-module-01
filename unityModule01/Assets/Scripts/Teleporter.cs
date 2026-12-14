using System.Collections.Generic;
using UnityEngine;

public class Teleporter : MonoBehaviour
{
    [SerializeField] private Teleporter partner;

    private readonly HashSet<Rigidbody> spent = new();
    private readonly Dictionary<Rigidbody, float> entrySide = new();

    // Negative on one side of the midpoint, positive on the other.
    private float SideOf(Rigidbody rb) => Vector3.Dot(rb.position - transform.position, transform.right);

    // Returns the player's Rigidbody, or null if this collider isn't a player's main collider.
    // Each player also has a tagged child collider (e.g. ClaireShape); skipping it stops double counting.
    private static Rigidbody GetPlayerBody(Collider other)
    {
        var rb = other.attachedRigidbody;
        if (rb == null || !other.CompareTag("Player") || other.gameObject != rb.gameObject)
        {
            return null;
        }

        return rb;
    }

    private void OnTriggerEnter(Collider other)
    {
        var rb = GetPlayerBody(other);
        if (rb == null)
        {
            return;
        }

        entrySide[rb] = Mathf.Sign(SideOf(rb));
    }

    private void OnTriggerStay(Collider other)
    {
        var rb = GetPlayerBody(other);
        if (rb == null || spent.Contains(rb))
        {
            return;
        }

        if (!entrySide.TryGetValue(rb, out var start))
        {
            return;
        }

        // Sign flipped: the player's midpoint has passed ours.
        if (Mathf.Sign(SideOf(rb)) != start)
        {
            Teleport(rb);
        }
    }

    private void Teleport(Rigidbody rb)
    {
        if (partner == null)
        {
            return;
        }

        // Keep the offset so tall and short players arrive at the right height.
        var offset = rb.position - transform.position;
        rb.position = partner.transform.position + offset;

        // Mark the player as spent on both ends: they arrive inside the partner's
        // trigger, and without this the partner would send them straight back.
        spent.Add(rb);
        partner.spent.Add(rb);

        // The offset is kept, so the player moved exactly teleporter-to-teleporter.
        var jump = partner.transform.position - transform.position;
        jump.z = 0f;

        // Hard-cut the camera along with the player it's following.
        if (GameManager.Instance != null && GameManager.Instance.ActivePlayerTransform == rb.transform)
        {
            Camera.main.transform.position += jump;
        }
    }

    // Leaving the trigger re-arms the teleporter for this player.
    private void OnTriggerExit(Collider other)
    {
        var rb = GetPlayerBody(other);
        if (rb == null)
        {
            return;
        }

        spent.Remove(rb);
        entrySide.Remove(rb);
    }
}

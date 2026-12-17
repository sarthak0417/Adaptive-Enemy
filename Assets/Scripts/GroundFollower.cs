using UnityEngine;

/// <summary>
/// Keeps a character standing on the arena geometry (platforms, steps, slopes)
/// and stops it walking through walls, pillars or off ledges.
/// Works with the existing transform-based movement. Added automatically by GameManager.
/// </summary>
public class GroundFollower : MonoBehaviour
{
    [Tooltip("Height of this object's pivot above its feet (the characters' root sits 1 m up).")]
    public float heightOffset = 1f;
    [Tooltip("Highest step the character can walk up (m). Anything taller blocks like a wall.")]
    public float maxStep = 0.6f;
    [Tooltip("Body radius used to detect walls.")]
    public float bodyRadius = 0.3f;
    [Tooltip("Layers that count as ground/walls (characters and UI are excluded).")]
    public LayerMask groundMask = ~((1 << 2) | (1 << 5) | (1 << 6) | (1 << 7));

    Vector3 lastValid;
    bool hasLast;
    bool everGrounded;

    void OnEnable() { hasLast = false; }

    void LateUpdate()
    {
        Vector3 p = transform.position;

        // A big jump means we were teleported (round reset): accept it.
        if (!hasLast || (p - lastValid).sqrMagnitude > 4f)
        {
            lastValid = p;
            hasLast = true;
        }

        float currentGround = lastValid.y - heightOffset;
        Vector3 origin = new Vector3(p.x, currentGround + maxStep + 2f, p.z);

        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, maxStep + 6f, groundMask, QueryTriggerInteraction.Ignore))
        {
            everGrounded = true;
            float groundY = hit.point.y;

            // Too high to step onto, or the body would be inside a wall/pillar: block the move.
            bool tooHigh = groundY - currentGround > maxStep;
            Vector3 feet = new Vector3(p.x, groundY, p.z);
            bool insideWall = Physics.CheckCapsule(
                feet + Vector3.up * (maxStep + bodyRadius),
                feet + Vector3.up * 1.7f,
                bodyRadius, groundMask, QueryTriggerInteraction.Ignore);

            if (tooHigh || insideWall)
            {
                transform.position = lastValid;
                return;
            }

            // Smoothly follow the ground height.
            float targetY = groundY + heightOffset;
            p.y = Mathf.MoveTowards(p.y, targetY, 10f * Time.deltaTime + Mathf.Abs(targetY - p.y) * 0.5f);
            transform.position = p;
            lastValid = p;
        }
        else if (everGrounded)
        {
            // No ground here (edge of the arena): don't walk off.
            transform.position = lastValid;
        }
    }
}

using UnityEngine;

/// <summary>
/// Third-person orbit camera with wall collision: when a wall, pillar or gate is
/// between the player and the camera, the camera moves in front of it instead of
/// clipping through, then eases back out when the view is clear.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    public Transform target;

    [Header("Camera Settings")]
    public float distance = 5f;
    public float height = 2f;
    public float mouseSensitivity = 1f;
    public float smoothSpeed = 10f;

    [Header("Collision")]
    [Tooltip("Size of the camera's collision probe (bigger = keeps further from walls).")]
    public float collisionRadius = 0.3f;
    [Tooltip("Closest the camera may get to the player when pushed in by a wall.")]
    public float minDistance = 0.5f;
    [Tooltip("What the camera collides with (characters, UI and triggers are ignored).")]
    public LayerMask collisionMask = ~((1 << 2) | (1 << 5) | (1 << 6) | (1 << 7));
    public float minPitch = -20f;
    public float maxPitch = 50f;

    private float yaw;
    private float pitch = 15f;
    private float currentDistance;

    // Cursor lock/unlock is handled by GameManager (menus, pause, fighting).

    void Start()
    {
        Camera cam = GetComponent<Camera>();
        if (cam != null && cam.nearClipPlane > 0.05f) cam.nearClipPlane = 0.05f;
        currentDistance = distance;
        if (target == null) return;
        yaw = target.eulerAngles.y;
    }

    /// <summary>Put the camera behind the target (used on round reset).</summary>
    public void SnapBehindTarget()
    {
        if (target == null) return;
        yaw = target.eulerAngles.y;
        pitch = 15f;
        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        currentDistance = ClearDistance(rot);
        transform.position = Focus() - rot * Vector3.forward * currentDistance;
        transform.rotation = rot;
    }

    void LateUpdate()
    {
        if (target == null) return;

        // Only rotate with the mouse while playing (cursor locked).
        if (Cursor.lockState == CursorLockMode.Locked && Time.timeScale > 0f)
        {
            yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
            pitch -= Input.GetAxis("Mouse Y") * mouseSensitivity;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);

        // Pull in instantly when something blocks the view; ease back out when clear.
        float wanted = ClearDistance(rotation);
        if (wanted < currentDistance) currentDistance = wanted;
        else currentDistance = Mathf.Lerp(currentDistance, wanted, 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime));

        Vector3 focus = Focus();
        Vector3 desired = focus - rotation * Vector3.forward * currentDistance;

        // Follow smoothly, but never let the smoothing drag the camera into a wall.
        Vector3 next = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-smoothSpeed * Time.unscaledDeltaTime));
        if (Physics.Linecast(focus, next, out RaycastHit _, collisionMask, QueryTriggerInteraction.Ignore))
            next = desired;

        transform.position = next;
        transform.rotation = rotation;
    }

    Vector3 Focus() => target.position + Vector3.up * height;

    /// <summary>How far back the camera can sit before hitting something.</summary>
    float ClearDistance(Quaternion rotation)
    {
        Vector3 focus = Focus();
        Vector3 back = rotation * Vector3.back;

        if (Physics.SphereCast(focus, collisionRadius, back, out RaycastHit hit, distance,
                               collisionMask, QueryTriggerInteraction.Ignore))
            return Mathf.Clamp(hit.distance - 0.05f, minDistance, distance);

        return distance;
    }
}

using UnityEngine;
using GravityRoguelike.World;

public class CameraFollow2D : MonoBehaviour
{
    [SerializeField] private Transform target;                 // drag the player here
    [SerializeField] private Vector3 offset = new Vector3(0f, 1f, -10f);
    [SerializeField] private float smoothTime = 0.15f;         // lower = snappier, higher = floatier

    [Header("Gravity rotation")]
    [SerializeField] private bool rotateWithGravity = true;   // keeps the player upright on screen
    [SerializeField] private float rotationSmoothTime = 0.15f; // how long the room turn takes, roughly

    private Vector3 velocity;
    [Header("Fall framing")]
    [SerializeField, Min(0)] private float lookAheadSeconds = .22f;
    [SerializeField, Min(0)] private float maxLookAhead = 3f;
    [SerializeField, Range(0,.45f)] private float safeMargin = .2f;
    [SerializeField, Min(.01f)] private float fallingDamping = .065f;
    [SerializeField, Min(.01f)] private float lookAheadDamping = .18f;
    private Rigidbody2D targetBody;
    private Vector2 lead, leadVelocity;
    private GravityBody followedBody;

    private float TargetAngle()
    {
        if (target != null && followedBody == null) target.TryGetComponent(out followedBody);
        if (followedBody != null && followedBody.Field != null)
            return Vector2.SignedAngle(Vector2.down, followedBody.Down);
        return GravityRotator.Instance != null ? GravityRotator.Instance.GravityAngle : 0f;
    }

    private float angleVelocity;
    private Camera view;
    private Rect? room;
    private float reveal;
    private const float RevealSeconds = .22f;

    public void FrameRoom(Rect bounds, bool transition)
    {
        view = GetComponent<Camera>();
        room = bounds;
        reveal = transition ? RevealSeconds : 0f;
        SetTarget(target, true);
    }

    public void ClearRoom()
    {
        room = null;
        reveal = 0f;
    }

    // Cover the teleport briefly instead of panning across unrelated rooms.
    private void OnGUI()
    {
        if (reveal <= 0f || Event.current.type != EventType.Repaint) return;
        var old = GUI.color;
        GUI.color = new Color(.05f, .02f, .09f, Mathf.SmoothStep(0f, 1f, reveal / RevealSeconds));
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = old;
    }

    public static Vector2 ClampCenter(Rect bounds, Vector2 center, Vector2 halfView)
    {
        Vector2 range = Vector2.Max(Vector2.zero, bounds.size * .5f - halfView);
        return Vector2.Min(bounds.center + range, Vector2.Max(bounds.center - range, center));
    }

    private Vector3 Framed(Vector3 desired)
    {
        if (view == null || !view.orthographic) return desired;
        float height = view.orthographicSize, width = height * view.aspect;
        float c = Mathf.Abs(transform.right.x), s = Mathf.Abs(transform.right.y);
        Vector2 center = room.HasValue ? ClampCenter(room.Value, desired, new Vector2(c * width + s * height, s * width + c * height)) : (Vector2)desired;
        // Project onto the player-safe region after room clamping, including mid-turn.
        Vector3 relative = Quaternion.Inverse(transform.rotation) * (new Vector3(center.x, center.y, desired.z) - target.position);
        float safe = 1f - 2f * safeMargin;
        relative.x = Mathf.Clamp(relative.x, -width * safe, width * safe);
        relative.y = Mathf.Clamp(relative.y, -height * safe, height * safe);
        return target.position + transform.rotation * relative;
    }

    /// <summary>Bind a late-spawned player (or a preview anchor); optionally snap using the existing offset.</summary>
    public void SetTarget(Transform newTarget, bool snap = false)
    {
        target = newTarget;
        followedBody = target != null ? target.GetComponent<GravityBody>() : null;
        targetBody = target != null ? target.GetComponent<Rigidbody2D>() : null;
        lead = leadVelocity = Vector2.zero;
        view = GetComponent<Camera>();
        if (!snap || target == null) return;
        angleVelocity = 0f;
        if (rotateWithGravity)
            transform.rotation = Quaternion.Euler(0f, 0f, TargetAngle());
        velocity = Vector3.zero;
        transform.position = Framed(target.position + transform.rotation * offset);
    }

    private void LateUpdate()
    {
        reveal = Mathf.Max(0f, reveal - Time.unscaledDeltaTime);
        if (target == null || Time.deltaTime <= 0f) return;
        if (view == null) SetTarget(target);

        if (rotateWithGravity)
        {
            float targetAngle = TargetAngle();
            float angle = Mathf.SmoothDampAngle(transform.eulerAngles.z, targetAngle, ref angleVelocity, rotationSmoothTime);
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        // LateUpdate runs after the player has moved, which avoids camera jitter.
        // The offset turns with the camera, so "above the player" stays above on screen.
        Vector3 targetPosition = target.position + transform.rotation * offset;
        Vector2 down = followedBody != null ? followedBody.Down : Physics2D.gravity.normalized;
        float falling = targetBody != null ? Mathf.Max(0,Vector2.Dot(targetBody.linearVelocity,down)) : 0;
        float distance = Mathf.Min(maxLookAhead,falling * lookAheadSeconds);
        bool reduced = GravityRotator.Instance != null && GravityRotator.Instance.ReduceMotion;
        lead = Vector2.SmoothDamp(lead,down*distance,ref leadVelocity,
            reduced ? Mathf.Max(lookAheadDamping,smoothTime)*2 : lookAheadDamping);
        float weight = maxLookAhead > 0 ? distance/maxLookAhead : 0;
        float damping = Mathf.Lerp(smoothTime,Mathf.Min(smoothTime,fallingDamping),weight);
        Vector3 desired = Framed(targetPosition+(Vector3)lead);
        Vector3 next = room.HasValue ? Vector3.SmoothDamp(transform.position,desired,ref velocity,damping) : desired;
        transform.position = Framed(next);
    }
}

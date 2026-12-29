using UnityEngine;

/// <summary>
/// Stick locomotion for the XR rig.
///
///   Left stick   fly in the direction you are looking (hold X: faster)
///   Right stick  snap turn (default) or smooth turn
///
/// <see cref="ComfortMotion"/> (0..1) reports how much artificial motion
/// is happening, for <see cref="DESIComfortVignette"/>.
/// </summary>
public class DESIVRNavigation : MonoBehaviour
{
    [Header("References")]
    public Transform xrOrigin;
    public Transform headCamera;
    public DESIControllerInput input;

    [Header("Flying (metres per second)")]
    public float movementSpeed = 1f;
    public float fastMultiplier = 5f;

    [Header("Turning")]
    public bool snapTurn = true;
    public float snapTurnDegrees = 30f;
    public float smoothTurnSpeed = 60f;

    [Range(0f, 0.5f)]
    public float stickDeadZone = 0.15f;

    public float ComfortMotion { get; private set; }

    private bool snapArmed = true;

    private void Update()
    {
        if (xrOrigin == null || headCamera == null || input == null || input.Left == null)
            return;

        Vector2 move = DeadZone(input.Left.StickValue);
        Vector2 turn = input.Right.StickValue;

        float speed = movementSpeed * (input.Left.PrimaryHeld ? fastMultiplier : 1f);

        Vector3 velocity =
            (headCamera.forward * move.y + headCamera.right * move.x) * speed;

        xrOrigin.position += velocity * Time.deltaTime;

        float motion = move.magnitude;

        if (snapTurn)
        {
            float degrees = DESIInteractionMath.SnapTurn(turn.x, ref snapArmed, snapTurnDegrees);

            if (degrees != 0f)
                xrOrigin.RotateAround(headCamera.position, Vector3.up, degrees);
        }
        else
        {
            float x = DeadZone(turn).x;
            xrOrigin.RotateAround(headCamera.position, Vector3.up, x * smoothTurnSpeed * Time.deltaTime);
            motion = Mathf.Max(motion, Mathf.Abs(x));
        }

        ComfortMotion = Mathf.Clamp01(motion);
    }

    private Vector2 DeadZone(Vector2 value)
    {
        float magnitude = value.magnitude;

        if (magnitude < stickDeadZone)
            return Vector2.zero;

        return value * ((magnitude - stickDeadZone) / (1f - stickDeadZone) / magnitude);
    }
}

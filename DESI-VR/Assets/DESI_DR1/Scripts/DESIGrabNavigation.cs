using UnityEngine;

/// <summary>
/// Grab the universe with the controller grips.
///
///   One grip   drag the dataset
///   Two grips  scale and turn it about the midpoint of your hands
///   Y (left)   reset to the starting view (Earth at the origin, scale 1)
///
/// Moves this GameObject (the dataset root), so the volume and galaxies,
/// which are children / drawn in its local space, follow.
/// </summary>
public class DESIGrabNavigation : MonoBehaviour
{
    [Header("References")]
    public DESIControllerInput input;
    public Transform leftHand;
    public Transform rightHand;

    [Header("Scale limits (1 = 1 m per 100 Mpc)")]
    public float minScale = 0.02f;
    public float maxScale = 50f;

    public bool IsGrabbing => leftHeld || rightHeld;

    private bool leftHeld;
    private bool rightHeld;
    private Vector3 leftBefore;
    private Vector3 rightBefore;

    private Vector3 homePosition;
    private Quaternion homeRotation;
    private float homeScale;

    private void Start()
    {
        homePosition = transform.position;
        homeRotation = transform.rotation;
        homeScale = transform.localScale.x;
    }

    private void Update()
    {
        if (input == null || input.Left == null || leftHand == null || rightHand == null)
            return;

        if (input.Left.SecondaryPressedThisFrame)
        {
            ResetView();
            return;
        }

        bool left = input.Left.GripHeld;
        bool right = input.Right.GripHeld;

        Vector3 leftNow = leftHand.position;
        Vector3 rightNow = rightHand.position;

        // Apply motion only while the same grip(s) were already held last
        // frame, so starting or releasing a grab never jumps.
        if (left && right && leftHeld && rightHeld)
        {
            Apply(DESIInteractionMath.TwoHandGrab(
                CurrentPose(), leftBefore, rightBefore, leftNow, rightNow, minScale, maxScale));
        }
        else if (left && !right && leftHeld && !rightHeld)
        {
            Apply(DESIInteractionMath.OneHandGrab(CurrentPose(), leftBefore, leftNow));
        }
        else if (right && !left && rightHeld && !leftHeld)
        {
            Apply(DESIInteractionMath.OneHandGrab(CurrentPose(), rightBefore, rightNow));
        }

        leftHeld = left;
        rightHeld = right;
        leftBefore = leftNow;
        rightBefore = rightNow;
    }

    public void ResetView()
    {
        transform.SetPositionAndRotation(homePosition, homeRotation);
        transform.localScale = Vector3.one * homeScale;
    }

    private DESIInteractionMath.Pose3 CurrentPose()
    {
        return new DESIInteractionMath.Pose3(
            transform.position, transform.rotation, transform.localScale.x);
    }

    private void Apply(DESIInteractionMath.Pose3 pose)
    {
        transform.SetPositionAndRotation(pose.position, pose.rotation);
        transform.localScale = Vector3.one * pose.scale;
    }
}

using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Controller buttons and sticks for both hands (Input System, OpenXR).
///
/// Bindings use control usages ({Primary2DAxis}, {GripButton}, ...) so
/// they work with any OpenXR controller profile (Quest Touch, Touch Plus,
/// Touch Pro). Poses come from TrackedPoseDriver components on the
/// controller objects in the rig, not from here.
///
/// Quest Touch: PrimaryButton = A (right) / X (left),
///              SecondaryButton = B (right) / Y (left).
/// </summary>
public class DESIControllerInput : MonoBehaviour
{
    public class Hand
    {
        public readonly InputAction Stick;
        public readonly InputAction Grip;
        public readonly InputAction Trigger;
        public readonly InputAction Primary;
        public readonly InputAction Secondary;

        public Hand(string side)
        {
            string device = $"<XRController>{{{side}}}";

            Stick = new InputAction($"{side} Stick", InputActionType.Value,
                device + "/{Primary2DAxis}", expectedControlType: "Vector2");
            Grip = new InputAction($"{side} Grip", InputActionType.Button,
                device + "/{GripButton}");
            Trigger = new InputAction($"{side} Trigger", InputActionType.Button,
                device + "/{TriggerButton}");
            Primary = new InputAction($"{side} Primary", InputActionType.Button,
                device + "/{PrimaryButton}");
            Secondary = new InputAction($"{side} Secondary", InputActionType.Button,
                device + "/{SecondaryButton}");
        }

        public InputAction[] All => new[] { Stick, Grip, Trigger, Primary, Secondary };

        public Vector2 StickValue => Stick.ReadValue<Vector2>();
        public bool GripHeld => Grip.IsPressed();
        public bool PrimaryHeld => Primary.IsPressed();
        public bool TriggerPressedThisFrame => Trigger.WasPressedThisFrame();
        public bool PrimaryPressedThisFrame => Primary.WasPressedThisFrame();
        public bool SecondaryPressedThisFrame => Secondary.WasPressedThisFrame();
    }

    public Hand Left { get; private set; }
    public Hand Right { get; private set; }

    private void Awake()
    {
        Left = new Hand("LeftHand");
        Right = new Hand("RightHand");
    }

    private void OnEnable()
    {
        foreach (InputAction action in Left.All) action.Enable();
        foreach (InputAction action in Right.All) action.Enable();
    }

    private void OnDisable()
    {
        foreach (InputAction action in Left.All) action.Disable();
        foreach (InputAction action in Right.All) action.Disable();
    }

    private void OnDestroy()
    {
        foreach (InputAction action in Left.All) action.Dispose();
        foreach (InputAction action in Right.All) action.Dispose();
    }
}

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Wrist panel on the left controller: controls help, the selected
/// galaxy, and the current view mode. B (right) toggles it.
/// </summary>
public class DESIInfoPanel : MonoBehaviour
{
    public const string HelpText =
        "<b>DESI VR</b>  (B: hide this panel)\n" +
        "Left stick: fly  -  hold X: faster\n" +
        "Right stick: turn\n" +
        "Grip: grab and move the universe\n" +
        "Both grips: scale and turn it\n" +
        "Right trigger: select a galaxy\n" +
        "A: change view  -  Y: reset view";

    public DESIControllerInput input;
    public Text text;

    [Tooltip("Object shown/hidden by B (the panel canvas).")]
    public GameObject panelRoot;

    private void Start()
    {
        ShowMessage(HelpText);
    }

    private void Update()
    {
        if (input != null && input.Right != null && input.Right.SecondaryPressedThisFrame && panelRoot != null)
            panelRoot.SetActive(!panelRoot.activeSelf);
    }

    public string CurrentText => text != null ? text.text : string.Empty;

    public void ShowMessage(string message)
    {
        if (text != null)
            text.text = message;

        if (panelRoot != null)
            panelRoot.SetActive(true);
    }
}

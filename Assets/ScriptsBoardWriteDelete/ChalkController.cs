using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Put this on the chalk (tabachir).
/// GRAB / SELECT: the chalk only works while held in a VR hand.
/// PROCEDURE: Write() tells the BlackboardManager where to draw.
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
public class ChalkController : MonoBehaviour
{
    [Header("Chalk tip")]
    [Tooltip("Empty child at the chalk tip. Its blue arrow (Z) must point OUT of the chalk.")]
    public Transform tip;
    public float touchDistance = 0.03f;

    [Header("Drawing")]
    public Color chalkColor = Color.white;
    [Range(1, 32)] public int brushSize = 4;
    [Tooltip("If ON, you must also press the trigger to write.")]
    public bool requireTrigger = false;

    XRGrabInteractable grab;
    bool isHeld;
    bool isActivated;
    Vector2? lastUV;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        if (tip == null) tip = transform;
    }

    // ================== GRAB / SELECT ==================
    void OnEnable()
    {
        grab.selectEntered.AddListener(OnGrab);
        grab.selectExited.AddListener(OnRelease);
        grab.activated.AddListener(OnTriggerDown);
        grab.deactivated.AddListener(OnTriggerUp);
    }

    void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnGrab);
        grab.selectExited.RemoveListener(OnRelease);
        grab.activated.RemoveListener(OnTriggerDown);
        grab.deactivated.RemoveListener(OnTriggerUp);
    }

    void OnGrab(SelectEnterEventArgs args) { isHeld = true; }
    void OnRelease(SelectExitEventArgs args) { isHeld = false; isActivated = false; lastUV = null; }
    void OnTriggerDown(ActivateEventArgs args) { isActivated = true; }
    void OnTriggerUp(DeactivateEventArgs args) { isActivated = false; lastUV = null; }

    void Update()
    {
        if (isHeld && (!requireTrigger || isActivated)) Write();
        else lastUV = null;
    }

    // ================== PROCEDURE: WRITE ==================
    void Write()
    {
        if (Physics.Raycast(tip.position, tip.forward, out RaycastHit hit, touchDistance,
                            ~0, QueryTriggerInteraction.Ignore)
            && hit.collider.TryGetComponent(out BlackboardManager board))
        {
            Vector2 uv = hit.textureCoord;
            board.Draw(lastUV ?? uv, uv, brushSize, chalkColor);
            lastUV = uv;
        }
        else
        {
            lastUV = null; // lifted off the board -> new stroke next time
        }
    }
}

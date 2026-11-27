using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Put this on the Sponge.
/// GRAB / SELECT: the sponge only works while held in a VR hand.
/// PROCEDURE: Erase() tells the BlackboardManager where to erase.
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
public class SpongeEraser : MonoBehaviour
{
    [Header("Sponge face")]
    [Tooltip("Empty child on the wiping face. Its blue arrow (Z) must point TOWARD the board.")]
    public Transform wipeFace;
    public float touchDistance = 0.04f;

    [Header("Erasing")]
    [Range(4, 128)] public int eraseSize = 30;
    [Tooltip("If ON, you must also press the trigger to erase.")]
    public bool requireTrigger = false;

    XRGrabInteractable grab;
    bool isHeld;
    bool isActivated;
    Vector2? lastUV;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        if (wipeFace == null) wipeFace = transform;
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
        if (isHeld && (!requireTrigger || isActivated)) Erase();
        else lastUV = null;
    }

    // ================== PROCEDURE: ERASE ==================
    void Erase()
    {
        if (Physics.Raycast(wipeFace.position, wipeFace.forward, out RaycastHit hit, touchDistance,
                            ~0, QueryTriggerInteraction.Ignore)
            && hit.collider.TryGetComponent(out BlackboardManager board))
        {
            Vector2 uv = hit.textureCoord;
            board.Erase(lastUV ?? uv, uv, eraseSize);
            lastUV = uv;
        }
        else
        {
            lastUV = null;
        }
    }
}

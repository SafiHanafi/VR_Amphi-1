using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Video;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// Put this on the seat, next to an XR Simple Interactable and a (non-trigger) Collider.
/// Sit down (select the seat with the controller, or press F in the Editor):
///   the player is moved to the seat, turned to face the screen, lowered to sitting height,
///   the ambient music / speech stop and the video plays.
/// Stand up (B button on the right controller, select the seat again, or press F again):
///   the video pauses, the player stands back up, can move again, and the ambient music comes back.
[RequireComponent(typeof(XRSimpleInteractable))]
public class SeatInteraction : MonoBehaviour
{
    [Header("Seat")]
    [Tooltip("Where the player's feet go when sitting. If empty, this object's position is used.")]
    public Transform seatPoint;

    [Tooltip("The screen the player should face once seated.")]
    public Transform screen;

    [Tooltip("How much lower the head goes when sitting (metres).")]
    public float sitHeightDrop = 0.5f;

    [Tooltip("Stop teleport/turn/move while seated so the player stays on the seat.")]
    public bool freezeLocomotionWhileSeated = true;

    [Header("Video")]
    public VideoPlayer videoPlayer;

    [Tooltip("Restart the video from the beginning every time the player sits. If off, it continues where it was paused.")]
    public bool restartVideo = false;

    [Header("Audio")]
    [Tooltip("Sounds to stop when the video starts (ambient music, character speech) so nothing overlaps.")]
    public AudioSource[] stopOnSit;

    [Tooltip("Sounds to play again when the player stands up (usually the ambient music).")]
    public AudioSource[] playOnStand;

    [Header("Controls")]
    [Tooltip("Controller button(s) that make the player stand up while seated.")]
    public string[] standUpBindings = { "<XRController>{RightHand}/secondaryButton" };

    [Tooltip("In the Editor, this key sits down / stands up (testing without a headset).")]
    public Key testSitKey = Key.F;

    XRSimpleInteractable interactable;
    XROrigin origin;
    InputAction standUpAction;
    readonly List<Behaviour> frozenProviders = new List<Behaviour>();
    bool seated;
    bool videoStarted;

    public bool IsSeated => seated;

    void Awake()
    {
        interactable = GetComponent<XRSimpleInteractable>();

        standUpAction = new InputAction("Stand Up", InputActionType.Button);
        foreach (string binding in standUpBindings)
            if (!string.IsNullOrEmpty(binding)) standUpAction.AddBinding(binding);
    }

    void OnEnable()
    {
        interactable.selectEntered.AddListener(OnSeatSelected);
        standUpAction.performed += OnStandUpPressed;
        standUpAction.Enable();
    }

    void OnDisable()
    {
        interactable.selectEntered.RemoveListener(OnSeatSelected);
        standUpAction.performed -= OnStandUpPressed;
        standUpAction.Disable();
    }

    void OnDestroy()
    {
        standUpAction?.Dispose();
        ClearScreen();   // so the screen is black again after you stop the game
    }

    void Start()
    {
        origin = FindFirstObjectByType<XROrigin>();
        ClearScreen();   // the Render Texture keeps its last image between plays: start from black
        if (videoPlayer != null)
        {
            videoPlayer.prepareCompleted += vp => { if (!videoStarted) ClearScreen(); };
            videoPlayer.Prepare();   // preload so it starts without lag
        }
    }

    // Paints the video's Render Texture black.
    void ClearScreen()
    {
        if (videoPlayer == null || videoPlayer.targetTexture == null) return;
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = videoPlayer.targetTexture;
        GL.Clear(true, true, Color.black);
        RenderTexture.active = previous;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    void Update()
    {
        if (Keyboard.current != null && Keyboard.current[testSitKey].wasPressedThisFrame)
        {
            if (seated) StandUp(); else SitDown();
        }
    }
#endif

    // Selecting the seat with the controller toggles: sit if standing, stand if seated.
    void OnSeatSelected(SelectEnterEventArgs args)
    {
        if (seated) StandUp(); else SitDown();
    }

    void OnStandUpPressed(InputAction.CallbackContext ctx)
    {
        if (seated) StandUp();
    }

    public void SitDown()
    {
        if (seated) return;
        if (origin == null || origin.Camera == null)
        {
            Debug.LogWarning("SeatInteraction: no XR Origin found in the scene.");
            return;
        }
        seated = true;

        Transform rig = origin.transform;
        Transform cam = origin.Camera.transform;
        Vector3 seatPos = seatPoint != null ? seatPoint.position : transform.position;

        // The CharacterController would fight a direct position change, so switch it off while we move.
        var body = rig.GetComponent<CharacterController>();
        if (body != null) body.enabled = false;

        // 1. Face the screen (horizontal direction only).
        if (screen != null)
        {
            Vector3 toScreen = screen.position - seatPos;
            toScreen.y = 0f;
            if (toScreen.sqrMagnitude > 0.001f)
                origin.MatchOriginUpCameraForward(Vector3.up, toScreen.normalized);
        }

        // 2. Sitting eye height: lower the camera offset instead of pushing the rig into the floor.
        SetCameraDrop(-sitHeightDrop);

        // 3. Put the head above the seat point and the rig's floor on the seat point's floor.
        Vector3 delta = seatPos - cam.position;
        delta.y = seatPos.y - rig.position.y;
        rig.position += delta;

        if (body != null) body.enabled = true;

        // 4. Keep the player on the seat.
        frozenProviders.Clear();
        if (freezeLocomotionWhileSeated)
            foreach (var provider in origin.GetComponentsInChildren<LocomotionProvider>())
                if (provider.enabled) { provider.enabled = false; frozenProviders.Add(provider); }

        // 5. Sound off, video on.
        if (stopOnSit != null)
            foreach (var source in stopOnSit)
                if (source != null) source.Stop();

        if (videoPlayer != null)
        {
            if (restartVideo || !videoStarted) { videoPlayer.Stop(); videoPlayer.time = 0; }
            videoPlayer.Play();
            videoStarted = true;
        }
    }

    public void StandUp()
    {
        if (!seated) return;
        seated = false;

        if (videoPlayer != null) videoPlayer.Pause();

        SetCameraDrop(+sitHeightDrop);

        foreach (var provider in frozenProviders)
            if (provider != null) provider.enabled = true;
        frozenProviders.Clear();

        if (playOnStand != null)
            foreach (var source in playOnStand)
                if (source != null && !source.isPlaying) source.Play();
    }

    void SetCameraDrop(float amount)
    {
        if (origin != null && origin.CameraFloorOffsetObject != null && amount != 0f)
            origin.CameraFloorOffsetObject.transform.localPosition += Vector3.up * amount;
    }

    // Shows the seat in the Scene view as a green box, with a line towards the screen.
    void OnDrawGizmos()
    {
        Vector3 p = seatPoint != null ? seatPoint.position : transform.position;
        Gizmos.color = Color.green;
        Gizmos.DrawWireCube(p + Vector3.up * 0.5f, new Vector3(0.8f, 1f, 0.8f));
        Gizmos.DrawSphere(p + Vector3.up * 1.1f, 0.15f);
        if (screen != null) Gizmos.DrawLine(p + Vector3.up * 1.1f, screen.position);
    }
}

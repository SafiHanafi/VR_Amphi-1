using System.Collections;
using TMPro;
using UnityEngine;

/// Put this on the object that has the Sphere Collider (Is Trigger = ON).
/// Outside the bubble: background music plays.
/// Inside the bubble: music pauses, the character plays its presentation animation, speaks, and the speech shows as text.
/// Leaving the bubble: speech and text stop, and the music resumes.
public class CharacterTalkZone : MonoBehaviour
{
    [Header("Audio")]
    [Tooltip("The AudioSource on the character (with the speech clip assigned).")]
    public AudioSource speechSource;

    [Tooltip("The background music AudioSource (Loop on, Spatial Blend 2D).")]
    public AudioSource backgroundMusic;

    [Tooltip("Tick this if the speech should play only the first time the player enters.")]
    public bool playOnlyOnce = false;

    [Header("Animation")]
    [Tooltip("The character's Animator. If empty, it is found on the parent character.")]
    public Animator characterAnimator;

    [Tooltip("Bool parameter in the Animator Controller: true while the character is presenting.")]
    public string talkingParameter = "IsTalking";

    [Header("Subtitles")]
    [Tooltip("The panel (or any object) that holds the text. It is hidden until the speech starts.")]
    public GameObject subtitlePanel;

    [Tooltip("The TextMeshPro text that shows the speech.")]
    public TMP_Text subtitleText;

    [Tooltip("The speech, one sentence per line. Each line is shown in turn while the audio plays.")]
    [TextArea(4, 12)]
    public string speechText;

    int collidersInside;   // the rig can have several colliders, so we count them
    bool hasPlayed;
    Coroutine subtitleRoutine;
    Coroutine speechEndRoutine;

    void Start()
    {
        if (characterAnimator == null) characterAnimator = GetComponentInParent<Animator>();
        SetSubtitleVisible(false);

        if (backgroundMusic != null && !backgroundMusic.isPlaying)
            backgroundMusic.Play();
    }

    void OnTriggerEnter(Collider other)
    {
        if (!IsPlayer(other)) return;

        collidersInside++;
        if (collidersInside != 1) return;   // player was already inside

        if (backgroundMusic != null) backgroundMusic.Pause();

        if (speechSource != null && !(playOnlyOnce && hasPlayed))
        {
            speechSource.Stop();
            speechSource.Play();
            hasPlayed = true;
            StartSubtitles();
            SetTalking(true);
            if (speechEndRoutine != null) StopCoroutine(speechEndRoutine);
            speechEndRoutine = StartCoroutine(StopTalkingWhenSpeechEnds());
        }
    }

    // Puts the character back to idle once the speech clip has finished.
    IEnumerator StopTalkingWhenSpeechEnds()
    {
        yield return null;
        while (speechSource != null && speechSource.isPlaying) yield return null;
        SetTalking(false);
        speechEndRoutine = null;
    }

    void SetTalking(bool talking)
    {
        if (characterAnimator != null && !string.IsNullOrEmpty(talkingParameter))
            characterAnimator.SetBool(talkingParameter, talking);
    }

    void OnTriggerExit(Collider other)
    {
        if (!IsPlayer(other)) return;

        collidersInside = Mathf.Max(0, collidersInside - 1);
        if (collidersInside != 0) return;   // still inside with another collider

        if (speechSource != null) speechSource.Stop();
        if (speechEndRoutine != null) StopCoroutine(speechEndRoutine);
        speechEndRoutine = null;
        SetTalking(false);
        StopSubtitles();
        if (backgroundMusic != null) backgroundMusic.UnPause();
    }

    void StartSubtitles()
    {
        StopSubtitles();
        if (subtitleText == null || string.IsNullOrWhiteSpace(speechText)) return;
        subtitleRoutine = StartCoroutine(PlaySubtitles());
    }

    void StopSubtitles()
    {
        if (subtitleRoutine != null) StopCoroutine(subtitleRoutine);
        subtitleRoutine = null;
        SetSubtitleVisible(false);
    }

    // Shows one line at a time. Longer lines stay on screen longer, so the text follows the audio length.
    IEnumerator PlaySubtitles()
    {
        string[] lines = speechText.Split(new[] { '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) yield break;

        float totalChars = 0f;
        foreach (string line in lines) totalChars += line.Length;

        float duration = (speechSource != null && speechSource.clip != null)
            ? speechSource.clip.length
            : lines.Length * 4f;

        SetSubtitleVisible(true);
        foreach (string line in lines)
        {
            subtitleText.text = line.Trim();
            yield return new WaitForSeconds(duration * line.Length / totalChars);
        }

        SetSubtitleVisible(false);   // speech is over
        subtitleRoutine = null;
    }

    void SetSubtitleVisible(bool visible)
    {
        if (subtitlePanel != null) subtitlePanel.SetActive(visible);
        else if (subtitleText != null) subtitleText.gameObject.SetActive(visible);
    }

    // The XR Origin (XR Rig) has a CharacterController on its root, so we use that to recognise the player.
    bool IsPlayer(Collider other)
    {
        return other.GetComponentInParent<CharacterController>() != null;
    }
}

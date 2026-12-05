using System;
using UnityEngine;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerDash))]
public class PlayerParry : MonoBehaviour
{
    [Header("Timing")]
    [SerializeField, Min(0f)] private float maxTapSeconds;
    [SerializeField, Min(0f)] private float parryWindowSeconds;
    [SerializeField, Min(0f)] private float failedParryStaggerSeconds;
    [SerializeField, Min(0f)] private float hitStopSeconds;

    [Header("Warning")]
    [SerializeField] private GameObject playerWarning;
    [SerializeField, Min(0f)] private float warningFlashSeconds;

    [Header("Parry poses")]
    [SerializeField] private Sprite parryAttemptSprite;
    [SerializeField, Min(0f)] private float parryAttemptPoseSeconds;
    [FormerlySerializedAs("parrySprite")]
    [SerializeField] private Sprite parryHitSprite;
    [FormerlySerializedAs("parryPoseSeconds")]
    [SerializeField, Min(0f)] private float parryHitPoseSeconds;
    [SerializeField] private Sprite parryMissSprite;
    [SerializeField, Min(0f)] private float parryMissPoseSeconds;
    [SerializeField] private AudioClip parrySfx;

    public bool IsHitStopping => isHitStopping;
    public bool IsSuccessfulAttempt => isAttempting && attemptSucceeded;

    private PlayerDash dash;
    private Action<bool> resolveAttack;
    private GameObject attackerWarning;
    private float impactAt;
    private float windowStartsAt;
    private bool isAttempting;
    private bool attemptSucceeded;
    private float attemptEndsAt;
    private bool isHitStopping;
    private float hitStopEndsAt;
    private float previousTimeScale;

    private void Awake()
    {
        dash = GetComponent<PlayerDash>();
    }

    private void OnEnable()
    {
        ShowWarnings(false);
    }

    // If the player leaves the scene, hide the warnings and restore the usual game speed.
    private void OnDisable()
    {
        ClearAttack();
        isAttempting = false;
        EndHitStop();
    }

    private void Update()
    {
        // Use real time to end the freeze. The game clock stays still during it.
        if (isHitStopping && Time.unscaledTime >= hitStopEndsAt)
            EndHitStop();

        float now = Time.time;
        if (isAttempting && now >= attemptEndsAt)
            FinishAttempt();

        if (resolveAttack == null || (isAttempting && attemptSucceeded))
            return;

        if (now >= impactAt)
        {
            FinishAttack(false);
            return;
        }

        ShowWarnings(parryWindowSeconds > 0f && now >= windowStartsAt
            && now < windowStartsAt + warningFlashSeconds);
    }

    // Only accept one waiting shot. Other rangers can charge while they wait their turn.
    // The warning starts when the player can first parry this shot.
    public bool TryScheduleAttack(float windupSeconds, Action<bool> onResolved, GameObject sourceWarning = null)
    {
        if (!isActiveAndEnabled || !dash.isActiveAndEnabled || isHitStopping
            || resolveAttack != null || onResolved == null || windupSeconds <= 0f)
            return false;

        resolveAttack = onResolved;
        attackerWarning = sourceWarning;
        float now = Time.time;
        impactAt = now + windupSeconds;
        windowStartsAt = Mathf.Max(now, impactAt - parryWindowSeconds);
        return true;
    }

    // Cancel the named attack only, so taking out one ranger never clears another's shot.
    public void CancelAttack(Action<bool> onResolved)
    {
        if (resolveAttack == onResolved)
            ClearAttack();
    }

    // Judge the tap when it happens, then show the attempt pose before revealing the result.
    // A correctly timed tap already stopped the shot, even while the pose is showing.
    public void TryTap(float heldSeconds)
    {
        if (isAttempting || isHitStopping || (maxTapSeconds > 0f && heldSeconds > maxTapSeconds)
            || !dash.TryInterruptForParry())
            return;

        float now = Time.time;
        attemptSucceeded = resolveAttack != null && now >= windowStartsAt && now < impactAt;
        if (attemptSucceeded)
            ShowWarnings(false);

        isAttempting = true;
        attemptEndsAt = now + parryAttemptPoseSeconds;
        dash.ShowParryPose(parryAttemptSprite, parryAttemptPoseSeconds);
        if (parryAttemptPoseSeconds <= 0f)
            FinishAttempt();
    }

    // A swipe can cut a successful parry pose short. Finish stopping the shot first,
    // then let PlayerDash keep the swipe until the brief freeze is over.
    public bool TryAllowDash()
    {
        if (!isAttempting)
            return true;
        if (!attemptSucceeded)
            return false;

        FinishAttempt();
        return true;
    }

    private void FinishAttempt()
    {
        isAttempting = false;
        if (!attemptSucceeded)
        {
            dash.ResolveParry(false, failedParryStaggerSeconds, parryMissPoseSeconds, parryMissSprite, null);
            return;
        }

        dash.ResolveParry(true, 0f, parryHitPoseSeconds, parryHitSprite, parrySfx);
        if (hitStopSeconds > 0f)
        {
            previousTimeScale = Time.timeScale;
            hitStopEndsAt = Time.unscaledTime + hitStopSeconds;
            isHitStopping = true;
            Time.timeScale = 0f;
        }

        FinishAttack(true);
    }

    private void FinishAttack(bool wasParried)
    {
        Action<bool> onResolved = resolveAttack;
        ClearAttack();
        onResolved?.Invoke(wasParried);
    }

    private void ClearAttack()
    {
        ShowWarnings(false);
        resolveAttack = null;
        attackerWarning = null;
    }

    private void EndHitStop()
    {
        if (!isHitStopping)
            return;

        isHitStopping = false;
        Time.timeScale = previousTimeScale;
    }

    private void ShowWarnings(bool visible)
    {
        SetWarning(playerWarning, visible);
        SetWarning(attackerWarning, visible);
    }

    private static void SetWarning(GameObject marker, bool visible)
    {
        if (marker != null && marker.activeSelf != visible)
            marker.SetActive(visible);
    }
}

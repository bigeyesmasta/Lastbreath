using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(StandardGoon))]
public class RangerGoon : MonoBehaviour
{
    [Header("Shot timing")]
    [SerializeField, Min(0f)] private float shotRange;
    [SerializeField, Min(0f)] private float chargeSeconds;
    [SerializeField, Min(0f)] private float shotWindupSeconds;

    [Header("Appearance")]
    [SerializeField] private SpriteRenderer visual;
    [SerializeField] private Sprite chargeSprite;
    [SerializeField] private Sprite standardGoonSprite;
    [SerializeField] private GameObject rangerWarning;

    private StandardGoon goon;
    private PlayerParry targetParry;
    private Sprite approachSprite;
    private bool isCharging;
    private bool shotScheduled;
    private float chargeEndsAt;

    private void Awake()
    {
        goon = GetComponent<StandardGoon>();
        if (visual == null)
            visual = GetComponentInChildren<SpriteRenderer>();
        if (visual != null)
            approachSprite = visual.sprite;

        HideWarning();
    }

    private void Update()
    {
        PlayerDash target = goon.Target;
        if (goon.IsDefeated || target == null || !target.isActiveAndEnabled
            || shotRange <= 0f || shotWindupSeconds <= 0f)
            return;

        if (targetParry == null)
            targetParry = target.GetComponent<PlayerParry>();
        if (targetParry == null || !targetParry.isActiveAndEnabled)
            return;

        if (!isCharging)
        {
            if ((target.transform.position - transform.position).sqrMagnitude > shotRange * shotRange)
                return;

            // Close enough to shoot. Stop running and show the charge pose.
            isCharging = true;
            chargeEndsAt = Time.time + chargeSeconds;
            goon.SetMovementPaused(true);
            if (visual != null && chargeSprite != null)
                visual.sprite = chargeSprite;
        }

        if (!shotScheduled && Time.time >= chargeEndsAt)
            shotScheduled = targetParry.TryScheduleAttack(shotWindupSeconds, ResolveShot, rangerWarning);
    }

    // The player must parry this targeted shot, even during a dash.
    // The ranger goes back to normal chasing after its one shot.
    private void ResolveShot(bool wasParried)
    {
        PlayerDash target = goon.Target;
        if (visual != null)
            visual.sprite = standardGoonSprite != null ? standardGoonSprite : approachSprite;

        enabled = false;
        if (!wasParried && target != null)
            target.RestartRun();
    }

    // A ranger defeated during its charge drops its own shot and warning right away.
    private void OnDisable()
    {
        if (targetParry != null && shotScheduled)
            targetParry.CancelAttack(ResolveShot);

        HideWarning();
        if (goon != null && !goon.IsDefeated)
            goon.SetMovementPaused(false);

        isCharging = false;
        shotScheduled = false;
    }

    private void HideWarning()
    {
        if (rangerWarning != null)
            rangerWarning.SetActive(false);
    }
}

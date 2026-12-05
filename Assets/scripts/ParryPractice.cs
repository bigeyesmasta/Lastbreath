using UnityEngine;

[DisallowMultipleComponent]
public class ParryPractice : MonoBehaviour
{
    // Set these values in the Inspector. The practice attack gives you a warning
    // and a chance to parry without ending the run.
    [SerializeField] private PlayerParry playerParry;
    [SerializeField, Min(0f)] private float secondsBetweenAttacks;
    [SerializeField, Min(0f)] private float windupSeconds;

    private float nextAttackAt;

    // Start the countdown when the practice object is enabled. The first practice
    // attack waits the number of seconds you set in the Inspector.
    private void OnEnable()
    {
        nextAttackAt = Time.time + secondsBetweenAttacks;
    }

    // If you turn practice off, cancel any practice attack still waiting. This also
    // clears the warning flash for that attack.
    private void OnDisable()
    {
        if (playerParry != null)
            playerParry.CancelAttack(ResolvePracticeAttack);

    }

    private void Update()
    {
        if (playerParry == null || secondsBetweenAttacks <= 0f
            || windupSeconds <= 0f || Time.time < nextAttackAt)
            return;

        // When the wait is over, ask Player Parry to start a practice attack.
        // It uses the same timing check as any other parryable attack.
        if (playerParry.TryScheduleAttack(windupSeconds, ResolvePracticeAttack))
            nextAttackAt = Time.time + windupSeconds + secondsBetweenAttacks;
    }

    // Once the player succeeds or the timing window expires, schedule the next try.
    // Write the result to Unity's Console so you can check your timing.
    private void ResolvePracticeAttack(bool wasParried)
    {
        nextAttackAt = Time.time + secondsBetweenAttacks;
        Debug.Log(wasParried ? "Practice attack parried." : "Practice attack missed.", this);
    }
}

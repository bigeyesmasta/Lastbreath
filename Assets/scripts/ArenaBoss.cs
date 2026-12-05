using UnityEngine;

[DisallowMultipleComponent]
public class ArenaBoss : MonoBehaviour
{
    [Header("Attack timing")]
    [SerializeField, Min(0f)] private float secondsBetweenAttacks;
    [SerializeField, Range(0f, 1f)] private float shotChance;
    [SerializeField, Min(0f)] private float shotWindupSeconds;
    [SerializeField] private GameObject attackWarning;

    [Header("Directional dash")]
    [SerializeField, Min(0f)] private float dashStartWidth;
    [SerializeField, Min(0f)] private float dashStartHeight;
    [SerializeField, Min(0f)] private float dashCounterSeconds;
    [SerializeField, Range(0f, 90f)] private float counterAngleDegrees;
    [SerializeField, Min(0f)] private float clashSeconds;

    private const int HitsToDefeat = 3;
    private static readonly Vector2[] DashLanes =
    {
        Vector2.left, Vector2.right, Vector2.up, new Vector2(-1f, 1f), new Vector2(1f, 1f)
    };

    private enum DuelState { Idle, Waiting, Dashing, Clash, Shot, ParryFreeze, Tapping, Ended }

    public bool IsDefeated { get; private set; }

    private PlayerDash player;
    private PlayerParry parry;
    private BossTapChallenge tapChallenge;
    private DuelState state;
    private Vector3 arenaCentre;
    private Vector3 home;
    private Vector3 moveStart;
    private Vector3 moveTarget;
    private Vector2 expectedSwipe;
    private float moveStartedAt;
    private float nextAttackAt;
    private int successfulChallenges;

    public void BeginDuel(PlayerDash target, Vector3 centre, BossTapChallenge challenge)
    {
        player = target;
        parry = player.GetComponent<PlayerParry>();
        tapChallenge = challenge;
        arenaCentre = centre;
        home = transform.position;
        successfulChallenges = 0;
        ShowWarning(false);

        if (tapChallenge == null || !tapChallenge.IsReady || parry == null || !parry.isActiveAndEnabled)
        {
            Debug.LogError("Assign a working Boss Tap Challenge on the spawner and enable Player Parry.", this);
            return;
        }

        if ((shotChance > 0f && shotWindupSeconds <= 0f) ||
            (shotChance < 1f && (dashCounterSeconds <= 0f || dashStartWidth <= 0f || dashStartHeight <= 0f)))
        {
            Debug.LogError("Set positive windup and dash settings for the boss attacks you enabled.", this);
            return;
        }

        PrepareNextAttack();
    }

    private void Update()
    {
        if (player == null || !player.isActiveAndEnabled)
            return;

        switch (state)
        {
            case DuelState.Waiting:
                if (Time.time >= nextAttackAt)
                {
                    if (shotChance >= 1f || (shotChance > 0f && Random.value < shotChance))
                        StartShot();
                    else
                        StartDashAttack();
                }
                break;

            case DuelState.Dashing:
                if (MoveBoss(dashCounterSeconds))
                    FailRun();
                break;

            case DuelState.Clash:
                if (MoveBoss(clashSeconds) && player.HasReachedBossCentre)
                {
                    player.ShowBossCounterClash();
                    StartChallenge();
                }
                break;

            case DuelState.ParryFreeze:
                if (!parry.IsHitStopping)
                {
                    player.BeginBossIntro(player.transform.position, 0f);
                    StartChallenge();
                }
                break;
        }
    }

    private void PrepareNextAttack()
    {
        player.EndBossIntro();
        transform.position = home;
        nextAttackAt = Time.time + secondsBetweenAttacks;
        state = DuelState.Waiting;
    }

    private void StartDashAttack()
    {
        // Put the boss in one of five visible lanes. The player aims back towards
        // that starting position while the boss moves towards them.
        Vector2 lane = DashLanes[Random.Range(0, DashLanes.Length)];
        Vector3 offset = new Vector3(lane.x * dashStartWidth, lane.y * dashStartHeight, 0f);
        moveTarget = player.transform.position;
        moveStart = arenaCentre + offset;
        moveStart.z = home.z;
        expectedSwipe = moveStart - moveTarget;
        if (expectedSwipe.sqrMagnitude <= Mathf.Epsilon)
            expectedSwipe = offset;
        expectedSwipe.Normalize();

        transform.position = moveStart;
        moveStartedAt = Time.time;
        state = DuelState.Dashing;
        ShowWarning(true);
        player.BeginBossIntro(moveTarget, 0f);
        player.SetBossCounterSwipe(CheckCounter);
    }

    private void CheckCounter(Vector2 direction)
    {
        if (state != DuelState.Dashing)
            return;

        float angle = Vector2.Angle(direction, expectedSwipe);
        if (Time.time >= moveStartedAt + dashCounterSeconds || angle > counterAngleDegrees)
        {
            FailRun();
            return;
        }

        // A correct swipe makes both characters dash towards the same point.
        // The tapping challenge starts once they reach it.
        player.SetBossCounterSwipe(null);
        ShowWarning(false);
        moveStart = transform.position;
        moveTarget = Vector3.Lerp(moveStart, player.transform.position, 0.5f);
        moveStartedAt = Time.time;
        state = DuelState.Clash;
        player.BeginBossCounterDash(moveTarget, clashSeconds);
    }

    private bool MoveBoss(float seconds)
    {
        float progress = seconds > 0f ? Mathf.Clamp01((Time.time - moveStartedAt) / seconds) : 1f;
        transform.position = Vector3.Lerp(moveStart, moveTarget, progress);
        return progress >= 1f;
    }

    private void StartShot()
    {
        // For a shot, use the same warning and tap timing as the ranger.
        if (parry.TryScheduleAttack(shotWindupSeconds, ResolveShot, attackWarning))
            state = DuelState.Shot;
    }

    private void ResolveShot(bool parried)
    {
        if (parried)
            state = DuelState.ParryFreeze;
        else
            FailRun();
    }

    private void StartChallenge()
    {
        state = DuelState.Tapping;
        if (!tapChallenge.Begin(ResolveChallenge))
        {
            Debug.LogError("The boss tap challenge could not start. Check its Inspector fields.", this);
            PrepareNextAttack();
        }
    }

    private void ResolveChallenge(bool completed)
    {
        if (state != DuelState.Tapping)
            return;

        // Only a completed challenge takes a hit off the boss. A timeout gives no
        // damage and simply moves on to the next attack.
        if (completed)
        {
            successfulChallenges++;
            Debug.Log($"Boss hits: {successfulChallenges}/{HitsToDefeat}.", this);
            if (successfulChallenges >= HitsToDefeat)
            {
                // The final challenge defeats one enemy and awards one kill.
                player.AwardEnemyDefeat();
                Defeat();
                return;
            }
        }

        PrepareNextAttack();
    }

    private void FailRun()
    {
        state = DuelState.Ended;
        player.SetBossCounterSwipe(null);
        ShowWarning(false);
        player.RestartRun();
    }

    private void ShowWarning(bool visible)
    {
        if (attackWarning != null && attackWarning.activeSelf != visible)
            attackWarning.SetActive(visible);
    }

    private void OnDisable()
    {
        if (parry != null)
            parry.CancelAttack(ResolveShot);
        if (tapChallenge != null)
            tapChallenge.Cancel(ResolveChallenge);
        if (player != null && player.isActiveAndEnabled)
        {
            player.SetBossCounterSwipe(null);
            player.EndBossIntro();
        }
        ShowWarning(false);
    }

    // Keep the Day 20 test command available while wiring the prefab.
    [ContextMenu("Defeat Boss (Play Mode)")]
    public void Defeat()
    {
        if (!Application.isPlaying || IsDefeated)
            return;

        IsDefeated = true;
        state = DuelState.Ended;
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}

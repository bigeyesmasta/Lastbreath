using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class GoonSpawner : MonoBehaviour
{
    [SerializeField] private StandardGoon goonPrefab;
    [SerializeField] private PlayerDash player;

    [Header("Spawn points")]
    [SerializeField] private Transform leftSpawn;
    [SerializeField] private Transform rightSpawn;
    [SerializeField] private Transform topLeftSpawn;
    [SerializeField] private Transform topRightSpawn;
    [SerializeField] private bool startOnRight;

    [Header("Wave settings")]
    [SerializeField, Min(0f)] private float spawnInterval;
    [SerializeField] private Vector2 shortWaveSeconds;
    [SerializeField] private Vector2 prolongedWaveSeconds;
    [SerializeField, Min(0f)] private float breakSeconds;
    [SerializeField, Range(0f, 1f)] private float prolongedWaveChance;
    [SerializeField, Range(0f, 1f)] private float airFavouredWaveChance;
    [SerializeField, Range(0.5f, 1f)] private float favouredEnemyShare;
    [SerializeField, Range(0f, 1f)] private float overheadShare;

    [Header("Spawn balancing")]
    [SerializeField] private Transform leftThreshold;
    [SerializeField] private Transform rightThreshold;

    [Header("Ranger goons")]
    [SerializeField] private StandardGoon rangerPrefab;
    [SerializeField, Range(0f, 1f)] private float rangerChance;
    [SerializeField, Range(0, 3)] private int shortWaveRangerLimit;
    [SerializeField, Range(0, 6)] private int prolongedWaveRangerLimit;

    [Header("Boss waves")]
    [SerializeField] private ArenaBoss bossPrefab;
    [SerializeField] private Transform bossSpawn;
    [SerializeField] private Transform playerBossCentre;
    [SerializeField] private BossTapChallenge bossTapChallenge;
    [SerializeField, Min(0)] private int wavesBetweenBosses;
    [SerializeField, Min(0f)] private float moveToCentreSeconds;
    [SerializeField, Min(0f)] private float bossIntroSeconds;

    private enum WaveState { Spawning, Clearing, Break, BossCentering, BossCountdown, BossFight }

    private readonly List<StandardGoon> spawnedGoons = new List<StandardGoon>();
    private WaveState state;
    private float waveEndsAt;
    private float nextSpawnAt;
    private float breakEndsAt;
    private float airSpawnChance;
    private bool nextCentreSpawnOnRight;
    private int rangerLimit;
    private int rangersSpawned;
    private int clearedWaves;
    private float bossStartsAt;
    private ArenaBoss activeBoss;

    private void Start()
    {
        if (goonPrefab == null || player == null || leftSpawn == null
            || rightSpawn == null || topLeftSpawn == null || topRightSpawn == null
            || spawnInterval <= 0f
            || shortWaveSeconds.x <= 0f || shortWaveSeconds.y < shortWaveSeconds.x
            || prolongedWaveSeconds.x <= 0f || prolongedWaveSeconds.y < prolongedWaveSeconds.x)
        {
            Debug.LogError("Assign the goon, player and four spawn points, then set positive wave times and spawn interval.", this);
            enabled = false;
            return;
        }

        nextCentreSpawnOnRight = startOnRight;
        if (wavesBetweenBosses > 0 && !CanSpawnBoss())
            Debug.LogWarning("Assign the boss prefab, boss spawn and player centre to enable boss waves.", this);

        BeginWave();
    }

    private void OnDisable()
    {
        if (state == WaveState.BossCentering || state == WaveState.BossCountdown)
        {
            if (player != null)
                player.EndBossIntro();
            BeginBreak(Time.time);
        }
    }

    private void Update()
    {
        if (player == null || !player.isActiveAndEnabled)
            return;

        float now = Time.time;
        switch (state)
        {
            case WaveState.Spawning:
                if (now >= waveEndsAt)
                {
                    state = WaveState.Clearing;
                    CheckForClear(now);
                }
                else if (now >= nextSpawnAt)
                {
                    SpawnGoon();
                    nextSpawnAt = now + spawnInterval;
                }
                break;

            case WaveState.Clearing:
                CheckForClear(now);
                break;

            case WaveState.Break:
                if (now >= breakEndsAt)
                    BeginWave();
                break;

            case WaveState.BossCentering:
                if (player.HasReachedBossCentre)
                {
                    bossStartsAt = now + bossIntroSeconds;
                    state = WaveState.BossCountdown;
                }
                break;

            case WaveState.BossCountdown:
                if (now >= bossStartsAt)
                    SpawnBoss();
                break;

            case WaveState.BossFight:
                if (activeBoss == null || activeBoss.IsDefeated)
                    BeginBreak(now);
                break;
        }
    }

    private void BeginWave()
    {
        // Pick the wave length and air-to-ground mix separately.
        bool prolonged = Roll(prolongedWaveChance);
        Vector2 range = prolonged ? prolongedWaveSeconds : shortWaveSeconds;
        rangerLimit = prolonged ? Mathf.Clamp(prolongedWaveRangerLimit, 0, 6)
            : Mathf.Clamp(shortWaveRangerLimit, 0, 3);
        rangersSpawned = 0;

        float favouredShare = Mathf.Clamp(favouredEnemyShare, 0.5f, 1f);
        airSpawnChance = Roll(airFavouredWaveChance) ? favouredShare : 1f - favouredShare;
        state = WaveState.Spawning;
        nextSpawnAt = Time.time;
        waveEndsAt = nextSpawnAt + Random.Range(range.x, range.y);
    }

    private void CheckForClear(float now)
    {
        // Death pictures can still be visible after the last goon stops being dangerous.
        spawnedGoons.RemoveAll(goon => goon == null || goon.IsDefeated);
        if (spawnedGoons.Count > 0)
            return;

        // Count a wave only after all its live enemies are gone. When a boss is due,
        // move the player to the centre instead of starting another normal break.
        clearedWaves++;
        if (wavesBetweenBosses > 0 && clearedWaves >= wavesBetweenBosses && CanSpawnBoss())
        {
            state = WaveState.BossCentering;
            player.BeginBossIntro(playerBossCentre.position, moveToCentreSeconds);
            return;
        }

        BeginBreak(now);
    }

    private bool CanSpawnBoss()
    {
        return bossPrefab != null && bossSpawn != null && playerBossCentre != null;
    }

    private void SpawnBoss()
    {
        if (!CanSpawnBoss())
        {
            player.EndBossIntro();
            BeginBreak(Time.time);
            return;
        }

        // Only the normal spawning state can create goons. This state waits for the
        // boss to be defeated before bringing regular waves back.
        activeBoss = Instantiate(bossPrefab, bossSpawn.position, bossSpawn.rotation);
        clearedWaves = 0;
        state = WaveState.BossFight;
        player.EndBossIntro();
        activeBoss.BeginDuel(player, playerBossCentre.position, bossTapChallenge);
    }

    private void BeginBreak(float now)
    {
        state = WaveState.Break;
        breakEndsAt = now + breakSeconds;
    }

    private void SpawnGoon()
    {
        bool fromRight = ChooseSide();
        bool airSpawn = Roll(airSpawnChance);
        bool overhead = airSpawn && Roll(overheadShare);

        // A ranger can take a ground spawn slot. Once the wave reaches its cap,
        // the remaining ground slots use standard goons.
        bool ranger = !airSpawn && rangerPrefab != null && rangersSpawned < rangerLimit && Roll(rangerChance);
        Transform point = fromRight ? rightSpawn : leftSpawn;
        if (overhead)
            point = fromRight ? topRightSpawn : topLeftSpawn;

        StandardGoon goon = Instantiate(ranger ? rangerPrefab : goonPrefab, point.position, point.rotation);
        goon.SetTarget(player);
        if (airSpawn && !overhead)
            goon.QueueSpawnLeap();
        if (ranger)
            rangersSpawned++;

        spawnedGoons.Add(goon);
    }

    private bool ChooseSide()
    {
        float playerX = player.transform.position.x;
        if (leftThreshold != null && playerX <= leftThreshold.position.x)
            return true;
        if (rightThreshold != null && playerX >= rightThreshold.position.x)
            return false;

        // Alternate sides while the player is between the two edge markers.
        bool fromRight = nextCentreSpawnOnRight;
        nextCentreSpawnOnRight = !nextCentreSpawnOnRight;
        return fromRight;
    }

    private static bool Roll(float probability)
    {
        return probability >= 1f || (probability > 0f && Random.value < probability);
    }
}

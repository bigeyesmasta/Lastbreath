using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.SceneManagement;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public class PlayerDash : MonoBehaviour
{
    // Unity shows these fields in the Inspector because they use SerializeField.
    // This lets you adjust the game without editing the script.
    [Header("Swipe and dash")]
    [Tooltip("Minimum swipe length as a fraction of the screen height.")]
    [SerializeField, Min(0f)] private float minimumSwipeFraction;
    [SerializeField, Min(0f)] private float dashDistance;
    [SerializeField, Min(0f)] private float dashDuration;

    [Header("Miss recovery")]
    [Tooltip("Seconds before another dash is ready. Starts when a dash misses.")]
    [SerializeField, Min(0f)] private float missCooldown;
    [Tooltip("Seconds the player is staggered. Runs at the same time as cooldown.")]
    [SerializeField, Min(0f)] private float missStaggerDuration;

    [Header("Enemy hits and hover")]
    [SerializeField] private string enemyTag;
    [Tooltip("Select the floor's layer. Leave empty to disable hover.")]
    [SerializeField] private LayerMask groundLayers;
    [SerializeField, Min(0f)] private float airHoverDuration;

    [Header("Hit protection")]
    [Tooltip("Seconds of protection from enemy contact after a dash hits.")]
    [SerializeField, Min(0f)] private float dashHitProtectionSeconds;
    [Tooltip("Seconds of protection from enemy contact after a successful parry.")]
    [SerializeField, Min(0f)] private float parryHitProtectionSeconds;

    [Header("Player appearance")]
    [SerializeField] private SpriteRenderer visual;
    [SerializeField] private Sprite normalSprite;
    [SerializeField] private Sprite dashSprite;
    [SerializeField] private Sprite attackSprite;
    [SerializeField] private Sprite staggerSprite;
    [SerializeField, Min(0f)] private float attackPoseDuration;
    [SerializeField] private bool flipWhenFacingLeft;

    [Header("Sound effects")]
    [Tooltip("Uses the AudioSource on Player if left empty.")]
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioClip dashSfx;
    [SerializeField] private AudioClip attackSfx;
    [SerializeField] private AudioClip staggerSfx;
    [SerializeField] private AudioClip enemyHitSfx;

    [Header("Main menu")]
    [Tooltip("Name of the menu scene to open when the player dies.")]
    [SerializeField] private string mainMenuScene;

    // Rigidbody2D is the component Unity uses to move the player and apply gravity.
    // The other variables below remember the current input, dash, and timers.
    private Rigidbody2D body;
    private PlayerParry parry;
    private RunScore runScore;
    private float normalGravity;
    private Vector2 swipeStart;
    private float gestureStartedAt;
    private int? activeTouchId;
    private bool trackingMouse;
    private Vector2 queuedDirection;
    private Vector2 dashDirection;
    private bool isDashing;
    private bool dashBlocked;
    private float dashTimeRemaining;
    private float dashSpeed;
    private float hoverUntil;
    private float dashReadyAt;
    private float staggerUntil;
    private float poseUntil;
    private float contactProtectedUntil;
    private bool isBossIntro;
    private Vector3 bossIntroStart;
    private Vector3 bossIntroCentre;
    private float bossIntroStartedAt;
    private float bossIntroMoveSeconds;
    private Action<Vector2> bossCounterSwipe;

    public bool HasReachedBossCentre { get; private set; }

    private void Awake()
    {
        // Unity calls Awake when it loads this player. We find the components we need
        // and save the normal gravity so we can restore it when the player stops dashing.
        body = GetComponent<Rigidbody2D>();
        parry = GetComponent<PlayerParry>();
        runScore = GetComponent<RunScore>();
        normalGravity = body.gravityScale;
        if (sfxSource == null)
            sfxSource = GetComponent<AudioSource>();
        if (visual == null)
            visual = GetComponentInChildren<SpriteRenderer>();
        if (normalSprite == null && visual != null)
            normalSprite = visual.sprite;

        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        ShowSprite(normalSprite);
    }

    // Unity calls this when the component turns on. We enable the phone touch controls here.
    private void OnEnable()
    {
        EnhancedTouchSupport.Enable();
    }

    // Unity calls this when the component turns off, such as when the arena reloads.
    // We clear any unfinished swipe and restore the normal sprite and gravity if needed.
    private void OnDisable()
    {
        EnhancedTouchSupport.Disable();
        bossCounterSwipe = null;
        if (isBossIntro)
            EndBossIntro();

        activeTouchId = null;
        trackingMouse = false;
        queuedDirection = Vector2.zero;
        if (isDashing || hoverUntil > 0f)
        {
            body.linearVelocity = Vector2.zero;
            body.gravityScale = normalGravity;
        }

        isDashing = false;
        hoverUntil = 0f;
        dashReadyAt = 0f;
        staggerUntil = 0f;
        poseUntil = 0f;
        contactProtectedUntil = 0f;
        ShowSprite(normalSprite);
    }

    // Unity calls Update once per frame. We read the controls and switch back to the
    // normal sprite when the current pose's timer runs out.
    private void Update()
    {
        if (isBossIntro)
        {
            MoveToBossCentre();
            if (bossCounterSwipe != null)
                ReadSwipe();
            return;
        }

        ReadSwipe();

        if (poseUntil > 0f && Time.time >= poseUntil)
        {
            poseUntil = 0f;
            ShowSprite(normalSprite);
        }
    }

    private void ReadSwipe()
    {
        // Remember where and when one finger first touches the screen. When that finger
        // lifts, we use its ending position to tell a tap from a swipe.
        var touches = Touch.activeTouches;
        if (touches.Count > 0)
        {
            trackingMouse = false;
            foreach (Touch touch in touches)
            {
                if (!activeTouchId.HasValue && touch.phase == TouchPhase.Began)
                {
                    activeTouchId = touch.touchId;
                    swipeStart = touch.screenPosition;
                    gestureStartedAt = Time.unscaledTime;
                }

                if (touch.touchId != activeTouchId)
                    continue;

                if (touch.phase == TouchPhase.Ended)
                    FinishGesture(touch.screenPosition);
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                    activeTouchId = null;
            }
            return;
        }

        activeTouchId = null;
        // The left mouse button works like a finger in the Game view. Press to start
        // the gesture and release to finish it.
        Mouse mouse = Mouse.current;
        if (mouse == null)
            return;

        if (mouse.leftButton.wasPressedThisFrame)
        {
            trackingMouse = true;
            swipeStart = mouse.position.ReadValue();
            gestureStartedAt = Time.unscaledTime;
        }

        if (trackingMouse && mouse.leftButton.wasReleasedThisFrame)
        {
            FinishGesture(mouse.position.ReadValue());
            trackingMouse = false;
        }
    }

    // Compare the start and end positions. A short movement is a possible parry tap.
    // A longer movement gives us the direction for a dash on the next physics step.
    private void FinishGesture(Vector2 swipeEnd)
    {
        Vector2 swipe = swipeEnd - swipeStart;
        float minimumPixels = Screen.height * minimumSwipeFraction;
        bool isSwipe = swipe.sqrMagnitude > 0f && swipe.sqrMagnitude >= minimumPixels * minimumPixels;
        if (bossCounterSwipe != null)
        {
            if (isSwipe)
                bossCounterSwipe(swipe.normalized);
            return;
        }

        if (!isSwipe)
        {
            if (parry != null && parry.isActiveAndEnabled)
                parry.TryTap(Time.unscaledTime - gestureStartedAt);
            return;
        }

        if (isDashing || dashDistance <= 0f || dashDuration <= 0f)
            return;

        // A good parry can finish early when you swipe. A missed parry must finish first.
        if (parry != null && parry.isActiveAndEnabled && !parry.TryAllowDash())
            return;

        if (Time.time >= dashReadyAt)
            queuedDirection = swipe.normalized;
    }

    // A staggered player cannot parry yet. Otherwise, a parry attempt stops any
    // current dash or hover and gives gravity control again.
    public bool TryInterruptForParry()
    {
        if (!isActiveAndEnabled || isBossIntro || Time.time < staggerUntil)
            return false;

        queuedDirection = Vector2.zero;
        if (isDashing || hoverUntil > 0f)
        {
            isDashing = false;
            hoverUntil = 0f;
            body.linearVelocity = Vector2.zero;
            body.gravityScale = normalGravity;
        }
        return true;
    }

    // Show a parry picture for the requested time without changing player movement.
    public void ShowParryPose(Sprite sprite, float duration)
    {
        poseUntil = duration > 0f ? Time.time + duration : 0f;
        ShowSprite(poseUntil > 0f ? sprite : normalSprite);
    }

    public void ResolveParry(bool successful, float staggerDuration, float poseDuration,
        Sprite resultSprite, AudioClip successSfx)
    {
        if (!successful)
        {
            runScore?.BreakCombo();
            ApplyStagger(Time.time, staggerDuration);
            if (resultSprite != null)
                ShowParryPose(resultSprite, poseDuration > 0f ? poseDuration : staggerDuration);
            return;
        }

        // A successful parry clears the dash cooldown and plays the parry feedback.
        // The sprite's timer stops during the brief freeze, so you still see the pose.
        dashReadyAt = 0f;
        GrantContactProtection(parryHitProtectionSeconds);
        ShowParryPose(resultSprite, poseDuration);
        PlaySfx(successSfx);
    }

    private void GrantContactProtection(float seconds)
    {
        // Take whichever protection ends later. Repeated hits cannot add their times together.
        if (seconds > 0f)
            contactProtectedUntil = Mathf.Max(contactProtectedUntil, Time.time + seconds);
    }

    // Pause the player's controls and physics while the game moves them to the centre.
    // Clear the old dash and gesture so they cannot carry over into the duel.
    public void BeginBossIntro(Vector2 centre, float moveSeconds)
    {
        isBossIntro = true;
        HasReachedBossCentre = false;
        bossIntroStart = transform.position;
        bossIntroCentre = new Vector3(centre.x, centre.y, bossIntroStart.z);
        bossIntroStartedAt = Time.time;
        bossIntroMoveSeconds = moveSeconds;

        activeTouchId = null;
        trackingMouse = false;
        queuedDirection = Vector2.zero;
        isDashing = false;
        dashBlocked = false;
        hoverUntil = 0f;
        dashReadyAt = 0f;
        staggerUntil = 0f;
        poseUntil = 0f;
        contactProtectedUntil = 0f;
        body.linearVelocity = Vector2.zero;
        body.simulated = false;
        ShowSprite(normalSprite);
        MoveToBossCentre();
    }

    private void MoveToBossCentre()
    {
        if (HasReachedBossCentre)
            return;

        // Move a little closer each frame. The spawner waits for the player to arrive
        // before starting the two-second countdown.
        float progress = bossIntroMoveSeconds > 0f
            ? Mathf.Clamp01((Time.time - bossIntroStartedAt) / bossIntroMoveSeconds)
            : 1f;
        transform.position = Vector3.Lerp(bossIntroStart, bossIntroCentre, progress);
        HasReachedBossCentre = progress >= 1f;
    }

    public void EndBossIntro()
    {
        if (!isBossIntro)
            return;

        // Start physics again from the exact spot where the intro left the player.
        body.position = transform.position;
        body.gravityScale = normalGravity;
        body.simulated = true;
        isBossIntro = false;
        HasReachedBossCentre = false;
        activeTouchId = null;
        trackingMouse = false;
        ShowSprite(normalSprite);
    }

    // During the boss's dash, send swipes to its direction check. During a successful
    // counter, use the same guided movement as the intro to meet the boss at the clash point.
    public void SetBossCounterSwipe(Action<Vector2> counterSwipe)
    {
        bossCounterSwipe = counterSwipe;
        activeTouchId = null;
        trackingMouse = false;
    }

    public void BeginBossCounterDash(Vector2 clashPoint, float moveSeconds)
    {
        float horizontal = clashPoint.x - transform.position.x;
        BeginBossIntro(clashPoint, moveSeconds);
        if (visual != null && flipWhenFacingLeft && Mathf.Abs(horizontal) > 0.01f)
            visual.flipX = horizontal < 0f;
        ShowSprite(dashSprite);
        PlaySfx(dashSfx);
    }

    public void ShowBossCounterClash()
    {
        ShowSprite(attackSprite);
        PlaySfx(attackSfx);
    }

    // Unity calls FixedUpdate on a regular schedule for physics. This is where we
    // start a queued dash, move the player, and turn gravity back on after a hover.
    private void FixedUpdate()
    {
        // Keep a swipe made during the freeze. It starts on the first physics step after it ends.
        if (isBossIntro || (parry != null && parry.IsHitStopping))
            return;

        if (queuedDirection != Vector2.zero)
        {
            StartDash(queuedDirection);
            queuedDirection = Vector2.zero;
        }

        if (isDashing)
        {
            if (dashBlocked || dashTimeRemaining <= 0.00001f)
            {
                EndDash(false);
                return;
            }

            // The dash can end partway through a physics step. Reduce movement on
            // that last step so the player does not overshoot the chosen distance.
            float stepDuration = Mathf.Min(dashTimeRemaining, Time.fixedDeltaTime);
            body.linearVelocity = dashDirection * (dashSpeed * stepDuration / Time.fixedDeltaTime);
            dashTimeRemaining -= stepDuration;
        }
        else if (hoverUntil > 0f && Time.time >= hoverUntil)
        {
            hoverUntil = 0f;
            body.gravityScale = normalGravity;
        }
    }

    private void StartDash(Vector2 direction)
    {
        // Save the dash direction and work out its speed from distance and duration.
        // Turn off gravity so the player can move in a straight line, even in the air.
        isDashing = true;
        dashBlocked = false;
        dashDirection = direction;
        dashTimeRemaining = dashDuration;
        dashSpeed = dashDistance / dashDuration;
        hoverUntil = 0f;
        poseUntil = 0f;
        body.gravityScale = 0f;

        if (visual != null && flipWhenFacingLeft && Mathf.Abs(direction.x) > 0.01f)
            visual.flipX = direction.x < 0f;
        ShowSprite(dashSprite);
        PlaySfx(dashSfx);
    }

    // Unity calls these when contact begins or continues. Both use the same rules,
    // so a dash can also hit a goon the player is already touching.
    private void OnCollisionEnter2D(Collision2D collision)
    {
        HandleDashCollision(collision);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        HandleDashCollision(collision);
    }

    // A live goon touching the player ends the run if the player is vulnerable.
    // During a dash, the player defeats the goon instead.
    private void HandleDashCollision(Collision2D collision)
    {
        if (!isActiveAndEnabled)
            return;

        GameObject other = collision.gameObject;
        bool isGoon = other.TryGetComponent<StandardGoon>(out var goon);
        if (!other.activeSelf || (isGoon && goon.IsDefeated))
            return;

        if (!isDashing)
        {
            bool protectedDuringParry = parryHitProtectionSeconds > 0f
                && parry != null && parry.IsSuccessfulAttempt;
            if (isGoon && Time.time >= contactProtectedUntil && !protectedDuringParry)
                RestartRun();
            return;
        }

        if (isGoon || other.tag == enemyTag)
        {
            EndDash(true);
            if (isGoon)
            {
                goon.Defeat();
            }
            else
            {
                other.SetActive(false);
                Destroy(other);
            }
            AwardEnemyDefeat();
            return;
        }

        for (int i = 0; i < collision.contactCount; i++)
        {
            // Mark the dash as blocked and let the next physics step end it. This gives
            // a goon hit in the same step a chance to count first.
            if (Vector2.Dot(dashDirection, collision.GetContact(i).normal) < -0.05f)
            {
                dashBlocked = true;
                return;
            }
        }
    }

    // Ordinary enemies and the boss both feed into the same run score.
    public void AwardEnemyDefeat()
    {
        runScore?.AddKill();
    }

    public void RestartRun()
    {
        if (!isActiveAndEnabled)
            return;

        // Save the run before leaving the arena. The menu can then show where it ranked.
        RunHighScores.RecordRun(runScore != null ? runScore.Score : 0L);
        int sceneIndex = gameObject.scene.buildIndex;

        // Stop input and physics while the next scene loads. Without a menu in the build,
        // the arena can still restart on its own while you test it.
        enabled = false;
        body.simulated = false;
        if (!string.IsNullOrWhiteSpace(mainMenuScene))
        {
            if (Application.CanStreamedLevelBeLoaded(mainMenuScene))
            {
                SceneManager.LoadSceneAsync(mainMenuScene, LoadSceneMode.Single);
                return;
            }

            Debug.LogWarning("Add the scene named in Player Dash > Main Menu Scene to the active Build Profile's Scene List.", this);
        }

        if (sceneIndex < 0)
        {
            Debug.LogError("Add the Arena scene to the active Build Profile's Scene List so the run can restart.", this);
            return;
        }

        SceneManager.LoadSceneAsync(sceneIndex, LoadSceneMode.Single);
    }

    private void EndDash(bool hitEnemy)
    {
        isDashing = false;
        body.linearVelocity = Vector2.zero;
        float now = Time.time;

        if (!hitEnemy)
        {
            runScore?.BreakCombo();
            // A miss brings gravity back right away, even in the air. Cooldown and
            // stagger start together, so only the longer one decides when you can dash.
            hoverUntil = 0f;
            body.gravityScale = normalGravity;
            dashReadyAt = now + missCooldown;
            ApplyStagger(now, missStaggerDuration);
            return;
        }

        // A hit clears the cooldown so you can dash again during the attack pose.
        // If the player is in the air, they can briefly hover before falling.
        dashReadyAt = 0f;
        GrantContactProtection(dashHitProtectionSeconds);
        bool hover = airHoverDuration > 0f && groundLayers.value != 0
            && !body.IsTouchingLayers(groundLayers);
        hoverUntil = hover ? now + airHoverDuration : 0f;
        body.gravityScale = hover ? 0f : normalGravity;

        bool showAttack = attackPoseDuration > 0f;
        poseUntil = showAttack ? now + attackPoseDuration : 0f;
        ShowSprite(showAttack ? attackSprite : normalSprite);
        PlaySfx(attackSfx);
        PlaySfx(enemyHitSfx);
    }

    // Stagger is a short period when the player cannot dash or parry. During that time,
    // the script can show the stagger sprite and play its sound.
    private void ApplyStagger(float now, float duration)
    {
        staggerUntil = now + duration;
        dashReadyAt = Mathf.Max(dashReadyAt, staggerUntil);
        poseUntil = duration > 0f ? staggerUntil : 0f;
        ShowSprite(duration > 0f ? staggerSprite : normalSprite);
        if (duration > 0f)
            PlaySfx(staggerSfx);
    }

    private void PlaySfx(AudioClip clip)
    {
        // If a clip and an active Audio Source are assigned, play the sound once.
        // PlayOneShot allows the attack and impact sounds to play over each other.
        if (sfxSource != null && sfxSource.isActiveAndEnabled && clip != null)
            sfxSource.PlayOneShot(clip);
    }

    // Only change the picture shown by the Sprite Renderer. If the pose has no
    // assigned sprite, use the normal picture.
    private void ShowSprite(Sprite pose)
    {
        if (visual != null)
            visual.sprite = pose != null ? pose : normalSprite;
    }
}

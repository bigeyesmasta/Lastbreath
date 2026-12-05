using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public class StandardGoon : MonoBehaviour
{
    [SerializeField, Min(0f)] private float moveSpeed;
    [SerializeField] private PlayerDash player;

    [Header("Jumping")]
    [SerializeField] private LayerMask groundLayers;
    [SerializeField, Min(0f)] private float jumpSpeed;
    [SerializeField, Min(0f)] private float leapMoveSpeed;
    [SerializeField, Min(0f)] private float jumpHorizontalRange;
    [SerializeField, Min(0f)] private float minimumPlayerHeight;
    [SerializeField, Min(0f)] private float jumpCooldown;

    [Header("Death appearance")]
    [SerializeField] private SpriteRenderer visual;
    [SerializeField] private Sprite deathSprite;
    [SerializeField, Min(0f)] private float deathPoseDuration;

    public bool IsDefeated { get; private set; }
    public PlayerDash Target => player;

    private Rigidbody2D body;
    private Rigidbody2D playerBody;
    private bool movementPaused;
    private bool spawnLeapQueued;
    private bool isLeaping;
    private float nextJumpTime;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        if (visual == null)
            visual = GetComponentInChildren<SpriteRenderer>();
    }

    private void Start()
    {
        // The spawner assigns the player. A goon placed in the scene can find it too.
        if (playerBody == null)
            SetTarget(player != null ? player : FindFirstObjectByType<PlayerDash>());
    }

    public void SetTarget(PlayerDash target)
    {
        player = target;
        playerBody = target != null ? target.GetComponent<Rigidbody2D>() : null;
    }

    public void QueueSpawnLeap()
    {
        spawnLeapQueued = true;
    }

    // A ranger can stop running to charge. Gravity still pulls it down if it is in the air.
    public void SetMovementPaused(bool paused)
    {
        movementPaused = paused;
        if (paused)
            isLeaping = false;
    }

    private void FixedUpdate()
    {
        Vector2 velocity = body.linearVelocity;
        if (movementPaused || player == null || !player.isActiveAndEnabled || playerBody == null)
        {
            velocity.x = 0f;
            body.linearVelocity = velocity;
            return;
        }

        bool grounded = body.IsTouchingLayers(groundLayers);
        Vector2 offset = playerBody.position - body.position;

        if (isLeaping)
        {
            // Keep the original direction until landing so the leap follows an arc.
            if (!grounded || velocity.y > 0f)
                return;

            isLeaping = false;
        }

        bool playerInJumpRange = !playerBody.IsTouchingLayers(groundLayers)
            && offset.y >= minimumPlayerHeight
            && Mathf.Abs(offset.x) <= jumpHorizontalRange;

        if (grounded && jumpSpeed > 0f && Time.time >= nextJumpTime
            && (spawnLeapQueued || playerInJumpRange))
        {
            spawnLeapQueued = false;
            isLeaping = true;
            nextJumpTime = Time.time + jumpCooldown;
            float direction = offset.x == 0f ? 0f : Mathf.Sign(offset.x);
            body.linearVelocity = new Vector2(direction * leapMoveSpeed, jumpSpeed);
            return;
        }

        // Follow the player's horizontal position. Gravity handles vertical movement.
        velocity.x = Mathf.Clamp(offset.x / Time.fixedDeltaTime, -moveSpeed, moveSpeed);
        body.linearVelocity = velocity;
    }

    public void Defeat()
    {
        if (IsDefeated)
            return;

        // Stop movement and clear any ranger shot straight away. Keep the death picture visible.
        IsDefeated = true;
        if (TryGetComponent<RangerGoon>(out var ranger))
            ranger.enabled = false;

        body.simulated = false;
        enabled = false;

        if (visual != null && deathSprite != null && deathPoseDuration > 0f)
        {
            visual.sprite = deathSprite;
            Destroy(gameObject, deathPoseDuration);
            return;
        }

        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}

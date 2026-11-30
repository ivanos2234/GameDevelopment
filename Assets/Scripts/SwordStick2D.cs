using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The sword weapon: hangs on the same chain as the shuriken but does not spin. A fast enough hit with the blade
/// (tip or edges) sticks it into the enemy, deeper the faster it hit, but never past the handle. While it is stuck:
/// standing enemies can be dragged around, chasers try to flee (see <see cref="EnemyChase2D"/>), and turrets hold
/// fire (see <see cref="EnemyShooter2D"/>). After the minimum stuck time the sword cuts its way out in the direction
/// it is being pulled, dealing damage for the distance it cuts. Every value can be tuned in the Inspector.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public sealed class SwordStick2D : MonoBehaviour
{
    [Header("Colliders")]
    [SerializeField, Tooltip("The sharp part. Only hits with this collider can stick.")]
    private Collider2D bladeCollider;
    [SerializeField, Tooltip("Pommel and grip. It bounces off enemies and stops the blade from going deeper.")]
    private BoxCollider2D handleCollider;
    [SerializeField, Tooltip("Local point where the blade leaves the crossguard.")]
    private Vector2 bladeBase = new(0.27f, 0f);
    [SerializeField, Tooltip("Local point of the blade's tip.")]
    private Vector2 bladeTip = new(0.93f, 0f);
    [SerializeField, Range(2, 24), Tooltip("Points checked along the blade to tell whether it is still inside the enemy.")]
    private int bladeSamples = 10;
    [SerializeField, Tooltip("Local X of the crossguard. It counts as part of the handle: it never goes inside an enemy.")]
    private float guardX = 0.22f;
    [SerializeField, Min(0f), Tooltip("Half the crossguard's height (local units).")]
    private float guardHalfHeight = 0.13f;

    [Header("Sticking")]
    [SerializeField, Min(0f), Tooltip("Slowest blade hit (units/s at the contact point) that still sticks. Slower hits bounce off.")]
    private float minStickSpeed = 4f;
    [SerializeField, Min(0f), Tooltip("Hits this fast or faster go in to the max depth.")]
    private float fullDepthSpeed = 12f;
    [SerializeField, Min(0f), Tooltip("How deep (units) the slowest sticking hit goes in.")]
    private float minDepth = 0.12f;
    [SerializeField, Min(0f), Tooltip("How deep (units) the fastest hit goes in. The handle stops it earlier if it gets there first.")]
    private float maxDepth = 0.6f;
    [SerializeField, Min(0.005f), Tooltip("Step used when pushing the blade in (smaller = more exact stop at the handle).")]
    private float depthStep = 0.02f;
    [SerializeField, Min(0f), Tooltip("Seconds the blade takes to sink to its depth. The joint pulls it in, so the chain follows. 0 = in one physics step.")]
    private float sinkTime = 0.08f;
    [SerializeField, Tooltip("On kill-order levels, also stick into enemies whose turn it is not yet (no damage). Off = bounce off.")]
    private bool stickToLockedEnemies = false;
    [SerializeField, Min(0f), Tooltip("Seconds after ripping out before the sword can stick into the same enemy again.")]
    private float sameEnemyCooldown = 0.35f;

    [Header("Last chain hinge")]
    [SerializeField, Tooltip("Limit how far the sword can turn against the last chain link.")]
    private bool limitLastHinge = true;
    [SerializeField, Range(-180f, 0f)] private float hingeLowerAngle = -30f;
    [SerializeField, Range(0f, 180f)] private float hingeUpperAngle = 30f;

    [Header("Damage")]
    [SerializeField, Min(0f), Tooltip("Damage of a sticking hit at the minimum stick speed.")]
    private float impactDamage = 12f;
    [SerializeField, Min(0f), Tooltip("Extra impact damage per unit/s above the minimum stick speed.")]
    private float impactDamagePerSpeed = 3f;
    [SerializeField, Min(0f), Tooltip("Cap for one impact.")]
    private float maxImpactDamage = 60f;
    [SerializeField, Tooltip("Keep hurting the enemy while the sword is stuck in it.")]
    private bool damageWhileStuck = false;
    [SerializeField, Min(0f)] private float stuckDamagePerSecond = 8f;
    [SerializeField, Min(0.05f)] private float stuckDamageInterval = 0.25f;
    [SerializeField, Min(0f), Tooltip("Damage per unit the blade cuts through the enemy while ripping out.")]
    private float cutDamagePerUnit = 45f;
    [SerializeField, Min(0.02f), Tooltip("Cutting damage is added up and dealt this often.")]
    private float cutDamageInterval = 0.1f;

    [Header("Stuck timing")]
    [SerializeField, Min(0f), Tooltip("Seconds the sword stays stuck no matter how it is pulled.")]
    private float minStuckTime = 0.6f;
    [SerializeField, Min(0f), Tooltip("After this many seconds stuck the sword pops out by itself. 0 = never.")]
    private float maxStuckTime = 4f;

    [Header("Ripping out")]
    [SerializeField, Min(0f), Tooltip("Pull (newtons) the blade withstands without moving. Watch Current Pull in play mode to tune it.")]
    private float cutResistance = 8f;
    [SerializeField, Min(0f), Tooltip("Cutting speed (units/s) per newton of pull above the resistance.")]
    private float cutSpeedPerNewton = 0.15f;
    [SerializeField, Min(0f), Tooltip("Fastest the blade cuts through an enemy (units/s).")]
    private float maxCutSpeed = 5f;
    [SerializeField, Tooltip("When the handle would be pulled into the enemy, still slide the blade along its own length (out the way it went in).")]
    private bool slideAlongBladeWhenBlocked = true;

    [Header("Dragging standing enemies")]
    [SerializeField, Tooltip("Enemies without a Rigidbody2D get one while the sword is stuck in them, so they can be dragged.")]
    private bool dragStandingEnemies = true;
    [SerializeField, Min(0.01f)] private float dragMass = 1.5f;
    [SerializeField, Min(0f), Tooltip("Resistance while being dragged. Higher = heavier feel and stronger pull on the blade.")]
    private float dragLinearDamping = 3f;
    [SerializeField, Min(0f)] private float dragAngularDamping = 5f;
    [SerializeField, Tooltip("Keep dragged enemies upright.")]
    private bool dragFreezeRotation = true;
    [SerializeField, Min(0f), Tooltip("Seconds a dragged enemy keeps sliding after the sword rips out.")]
    private float slideTime = 0.5f;
    [SerializeField, Min(0f), Tooltip("Damping while it slides. Higher = stops sooner.")]
    private float slideDamping = 4f;
    [SerializeField, Min(0f), Tooltip("It stops sliding once slower than this.")]
    private float slideStopSpeed = 0.15f;

    [Header("Debug (read only)")]
    [SerializeField, Tooltip("Pull on the stuck blade right now (newtons). Compare with Cut Resistance.")]
    private float currentPull;
    [SerializeField, Tooltip("Speed of the last blade hit (units/s). Compare with Min Stick Speed.")]
    private float lastHitSpeed;

    private Rigidbody2D body;
    private Transform player;
    private Rigidbody2D playerBody;
    private Vector2 lastVelocity;
    private float lastAngularVelocity;
    private Vector2 lastCenterOfMass;

    private EnemyHealth2D stuckEnemy;
    private Rigidbody2D stuckBody;
    private DraggedEnemy2D draggedEnemy;
    private FixedJoint2D stickJoint;
    private bool pinnedToWorld;
    private readonly List<Collider2D> stuckColliders = new();
    private float stuckSince;
    private float nextStuckDamageAt;
    private float pendingCutDamage;
    private float nextCutDamageAt;
    private Vector2 sinkRemaining;
    private Vector2 sinkPerSecond;

    private EnemyHealth2D lastReleasedEnemy;
    private float lastReleasedAt = -10f;
    private readonly Vector2[] handleSamples = new Vector2[11];

    public bool IsStuck => stickJoint != null;
    public EnemyHealth2D StuckEnemy => stuckEnemy;
    public float StuckTime => IsStuck ? Time.time - stuckSince : 0f;
    public bool CanRipOut => IsStuck && StuckTime >= minStuckTime;

    /// <summary>(enemy, depth, hit speed)</summary>
    public event Action<EnemyHealth2D, float, float> Stuck;
    public event Action<EnemyHealth2D> Released;
    /// <summary>Every damage the sword deals: (enemy, damage, hit point).</summary>
    public event Action<EnemyHealth2D, float, Vector2> DamagedEnemy;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        GameObject found = GameObject.Find("Player");
        if (found != null)
        {
            player = found.transform;
            playerBody = found.GetComponent<Rigidbody2D>();
        }

        if (bladeCollider == null || handleCollider == null)
            Debug.LogWarning("Assign the blade and handle colliders on the sword.", this);

        HingeJoint2D hinge = GetComponent<HingeJoint2D>();
        if (hinge != null)
        {
            hinge.useLimits = limitLastHinge;
            hinge.limits = new JointAngleLimits2D { min = hingeLowerAngle, max = hingeUpperAngle };
            hinge.useMotor = false;
        }
        BuildHandleSamples();
    }

    private void OnEnable()
    {
        // The shuriken lets its body pass through enemies; the sword has to collide with them.
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        if (enemyLayer >= 0)
            Physics2D.IgnoreLayerCollision(gameObject.layer, enemyLayer, false);
        lastCenterOfMass = body.worldCenterOfMass;
    }

    private void OnDisable()
    {
        if (IsStuck)
            Release();
    }

    private void BuildHandleSamples()
    {
        int i = 0;
        if (handleCollider != null)
        {
            Vector2 c = handleCollider.offset;
            Vector2 h = handleCollider.size * 0.5f;
            handleSamples[i++] = c + new Vector2(-h.x, -h.y);
            handleSamples[i++] = c + new Vector2(-h.x, h.y);
            handleSamples[i++] = c + new Vector2(h.x, -h.y);
            handleSamples[i++] = c + new Vector2(h.x, h.y);
            handleSamples[i++] = c + new Vector2(0f, -h.y);
            handleSamples[i++] = c + new Vector2(0f, h.y);
            handleSamples[i++] = c + new Vector2(-h.x, 0f);
            handleSamples[i++] = c + new Vector2(h.x, 0f);
        }
        handleSamples[i++] = new Vector2(guardX, guardHalfHeight);
        handleSamples[i++] = new Vector2(guardX, -guardHalfHeight);
        handleSamples[i++] = new Vector2(guardX, 0f);
        for (; i < handleSamples.Length; i++)
            handleSamples[i] = new Vector2(guardX, 0f);
    }

    private void FixedUpdate()
    {
        if (!IsStuck)
        {
            lastVelocity = body.linearVelocity;
            lastAngularVelocity = body.angularVelocity;
            lastCenterOfMass = body.worldCenterOfMass;
            currentPull = 0f;
            return;
        }

        if (stuckEnemy == null || stuckEnemy.IsDead || (stuckBody == null && !pinnedToWorld))
        {
            Release();
            return;
        }

        float stuckFor = Time.time - stuckSince;
        currentPull = stickJoint.reactionForce.magnitude;

        if (damageWhileStuck && Time.time >= nextStuckDamageAt)
        {
            nextStuckDamageAt = Time.time + stuckDamageInterval;
            Deal(stuckDamagePerSecond * stuckDamageInterval, BladeMidpoint());
            if (!IsStuck) return;
        }

        if (maxStuckTime > 0f && stuckFor >= maxStuckTime)
        {
            Release();
            return;
        }

        // Still sinking in: move the held point a little deeper each step and let the joint pull the sword after it.
        if (sinkRemaining != Vector2.zero)
        {
            Vector2 step = sinkPerSecond * Time.fixedDeltaTime;
            if (step.sqrMagnitude >= sinkRemaining.sqrMagnitude)
                step = sinkRemaining;
            sinkRemaining -= step;
            if (sinkRemaining.sqrMagnitude < 1e-8f)
                sinkRemaining = Vector2.zero;
            SetHeldPoint(HeldPoint() + step);
            return;
        }

        if (stuckFor < minStuckTime)
            return;

        float cutSpeed = Mathf.Min(maxCutSpeed, Mathf.Max(0f, currentPull - cutResistance) * cutSpeedPerNewton);
        if (cutSpeed > 0f)
        {
            Vector2 direction = PullDirection();
            Vector2 delta = direction * (cutSpeed * Time.fixedDeltaTime);
            if (!TryCut(delta) && slideAlongBladeWhenBlocked)
            {
                Vector2 axis = transform.right;
                TryCut(axis * Vector2.Dot(delta, axis));
            }
        }

        if (pendingCutDamage > 0f && Time.time >= nextCutDamageAt)
        {
            nextCutDamageAt = Time.time + cutDamageInterval;
            float damage = pendingCutDamage;
            pendingCutDamage = 0f;
            Deal(damage, BladeMidpoint());
            if (!IsStuck) return;
        }

        if (!BladeInside(Vector2.zero))
            Release();
    }

    // The way the sword is being pulled: along the joint's force, signed so it points toward the player's side
    // (the chain can only pull, never push).
    private Vector2 PullDirection()
    {
        Vector2 force = stickJoint.reactionForce;
        Vector2 direction = force.sqrMagnitude > 0.0001f ? force.normalized : Vector2.zero;
        if (player != null)
        {
            Vector2 toPlayer = (Vector2)player.position - (Vector2)transform.position;
            if (direction == Vector2.zero)
                direction = toPlayer.normalized;
            else if (Vector2.Dot(direction, toPlayer) < 0f)
                direction = -direction;
        }
        return direction;
    }

    // Moves the blade through the enemy by delta (world), unless that would push the handle inside.
    private bool TryCut(Vector2 delta)
    {
        float distance = delta.magnitude;
        if (distance < 1e-5f || HandleInside(delta))
            return false;

        SetHeldPoint(HeldPoint() + delta);
        pendingCutDamage += distance * cutDamagePerUnit;
        return true;
    }

    // Where the joint holds the sword's anchor, in world space.
    private Vector2 HeldPoint()
    {
        return stuckBody != null ? (Vector2)stuckBody.transform.TransformPoint(stickJoint.connectedAnchor) : stickJoint.connectedAnchor;
    }

    private void SetHeldPoint(Vector2 world)
    {
        stickJoint.connectedAnchor = stuckBody != null ? (Vector2)stuckBody.transform.InverseTransformPoint(world) : world;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (IsStuck || collision.otherCollider != bladeCollider)
            return;

        EnemyHealth2D enemy = collision.collider.GetComponentInParent<EnemyHealth2D>();
        if (enemy == null || enemy.IsDead)
            return;
        if (enemy == lastReleasedEnemy && Time.time - lastReleasedAt < sameEnemyCooldown)
            return;

        ContactPoint2D contact = collision.GetContact(0);
        Vector2 point = contact.point;
        Rigidbody2D enemyBody = collision.collider.attachedRigidbody;

        // Speed of the blade at the contact point just before the hit, relative to the enemy.
        Vector2 offset = point - lastCenterOfMass;
        Vector2 pointVelocity = lastVelocity + new Vector2(-offset.y, offset.x) * (lastAngularVelocity * Mathf.Deg2Rad);
        if (enemyBody != null)
            pointVelocity -= enemyBody.GetPointVelocity(point);
        float speed = Mathf.Max(pointVelocity.magnitude, collision.relativeVelocity.magnitude);
        lastHitSpeed = speed;
        if (speed < minStickSpeed)
            return;

        if (enemy.DamageLocked && !stickToLockedEnemies)
        {
            enemy.ShowBlockedHit(point);
            return;
        }

        // Push in along the hit direction; fall back to straight at the enemy's middle for glancing hits.
        Vector2 toCenter = (Vector2)collision.collider.bounds.center - point;
        toCenter = toCenter.sqrMagnitude > 0.0001f ? toCenter.normalized : -contact.normal;
        Vector2 direction = pointVelocity.sqrMagnitude > 0.0001f ? pointVelocity.normalized : toCenter;
        if (Vector2.Dot(direction, toCenter) < 0.2f)
            direction = toCenter;

        float t = fullDepthSpeed > minStickSpeed ? Mathf.InverseLerp(minStickSpeed, fullDepthSpeed, speed) : 1f;
        float targetDepth = Mathf.Lerp(minDepth, maxDepth, t);

        CollectEnemyColliders(enemy, collision.collider);
        float depth = 0f;
        while (depth + depthStep <= targetDepth && !HandleInside(direction * (depth + depthStep)))
            depth += depthStep;

        // The hit itself.
        float damage = Mathf.Min(maxImpactDamage, impactDamage + Mathf.Max(0f, speed - minStickSpeed) * impactDamagePerSpeed);
        Deal(damage, point, enemy);
        if (enemy == null || enemy.IsDead)
        {
            stuckColliders.Clear();
            return;
        }

        StickInto(enemy, enemyBody, direction * depth);
        Stuck?.Invoke(enemy, depth, speed);
    }

    private void CollectEnemyColliders(EnemyHealth2D enemy, Collider2D hit)
    {
        stuckColliders.Clear();
        stuckColliders.Add(hit);
        foreach (Collider2D c in enemy.GetComponentsInChildren<Collider2D>())
            if (c != hit && !c.isTrigger)
                stuckColliders.Add(c);
    }

    private void StickInto(EnemyHealth2D enemy, Rigidbody2D enemyBody, Vector2 push)
    {
        stuckEnemy = enemy;
        draggedEnemy = null;

        if (enemyBody == null && dragStandingEnemies)
        {
            enemyBody = DraggedEnemy2D.Begin(enemy.gameObject, dragMass, dragLinearDamping, dragAngularDamping, dragFreezeRotation);
            draggedEnemy = enemy.GetComponent<DraggedEnemy2D>();
        }
        else if (enemyBody != null)
        {
            DraggedEnemy2D sliding = enemyBody.GetComponent<DraggedEnemy2D>();
            if (sliding != null)
            {
                // Hit again while it was still sliding from the last drag.
                enemyBody = DraggedEnemy2D.Begin(sliding.gameObject, dragMass, dragLinearDamping, dragAngularDamping, dragFreezeRotation);
                draggedEnemy = sliding;
            }
        }
        stuckBody = enemyBody;
        pinnedToWorld = enemyBody == null;

        foreach (Collider2D c in stuckColliders)
        {
            if (c == null) continue;
            if (bladeCollider != null) Physics2D.IgnoreCollision(bladeCollider, c, true);
            if (handleCollider != null) Physics2D.IgnoreCollision(handleCollider, c, true);
        }

        // The sword is not teleported (that tears it away from the chain): the joint starts where the sword is
        // and its held point is moved deeper over the sink time, so the sword and chain are pulled in together.
        Vector2 position = body.position;
        body.linearVelocity = stuckBody != null ? stuckBody.GetPointVelocity(position) : Vector2.zero;
        body.angularVelocity = 0f;

        stickJoint = gameObject.AddComponent<FixedJoint2D>();
        stickJoint.enableCollision = false;
        stickJoint.autoConfigureConnectedAnchor = false;
        stickJoint.anchor = Vector2.zero;
        stickJoint.dampingRatio = 1f;
        stickJoint.frequency = 0f;
        if (stuckBody != null)
        {
            stickJoint.connectedBody = stuckBody;
            stickJoint.connectedAnchor = stuckBody.transform.InverseTransformPoint(position);
        }
        else
        {
            // Nothing to attach to (dragging is off): pin the sword in place.
            stickJoint.connectedAnchor = position;
        }

        if (sinkTime > 0f)
        {
            sinkRemaining = push;
            sinkPerSecond = push / sinkTime;
        }
        else
        {
            sinkRemaining = Vector2.zero;
            SetHeldPoint(position + push);
        }

        stuckSince = Time.time;
        nextStuckDamageAt = Time.time + stuckDamageInterval;
        nextCutDamageAt = Time.time + cutDamageInterval;
        pendingCutDamage = 0f;
        enemy.SetImpaled(true);
        enemy.Died += OnStuckEnemyDied;
    }

    private void OnStuckEnemyDied(EnemyHealth2D enemy)
    {
        if (enemy == stuckEnemy)
            Release();
    }

    /// <summary>Frees the sword (ripped out, popped out after the max time, or the enemy died).</summary>
    public void Release()
    {
        if (stickJoint != null)
            Destroy(stickJoint);
        stickJoint = null;
        currentPull = 0f;
        sinkRemaining = Vector2.zero;

        if (stuckEnemy != null)
        {
            if (pendingCutDamage > 0f && !stuckEnemy.IsDead)
            {
                EnemyHealth2D enemy = stuckEnemy;
                stuckEnemy = null; // a killing blow below must not re-enter Release with this enemy
                Deal(pendingCutDamage, BladeMidpoint(), enemy);
                stuckEnemy = enemy;
            }
            stuckEnemy.Died -= OnStuckEnemyDied;
            stuckEnemy.SetImpaled(false);
        }
        pendingCutDamage = 0f;

        if (draggedEnemy != null)
            draggedEnemy.EndDrag(slideTime, slideDamping, slideStopSpeed);

        Released?.Invoke(stuckEnemy);
        lastReleasedEnemy = stuckEnemy;
        lastReleasedAt = Time.time;
        stuckEnemy = null;
        stuckBody = null;
        pinnedToWorld = false;
        draggedEnemy = null;

        if (isActiveAndEnabled)
            StartCoroutine(RestoreCollisions(new List<Collider2D>(stuckColliders)));
        else
            SetIgnore(stuckColliders, false);
        stuckColliders.Clear();
    }

    // Collide with the enemy again once the blade is fully out of it.
    private IEnumerator RestoreCollisions(List<Collider2D> colliders)
    {
        var wait = new WaitForFixedUpdate();
        float until = Time.time + 2f;
        while (Time.time < until && StillOverlapping(colliders))
            yield return wait;
        if (!IsStuck || !ReferenceEqualsAny(colliders, stuckColliders))
            SetIgnore(colliders, false);
    }

    private static bool ReferenceEqualsAny(List<Collider2D> a, List<Collider2D> b)
    {
        foreach (Collider2D c in a)
            if (c != null && b.Contains(c))
                return true;
        return false;
    }

    private bool StillOverlapping(List<Collider2D> colliders)
    {
        foreach (Collider2D c in colliders)
        {
            if (c == null) continue;
            if (bladeCollider != null && bladeCollider.Distance(c).isOverlapped) return true;
            if (handleCollider != null && handleCollider.Distance(c).isOverlapped) return true;
        }
        return false;
    }

    private void SetIgnore(List<Collider2D> colliders, bool ignore)
    {
        foreach (Collider2D c in colliders)
        {
            if (c == null) continue;
            if (bladeCollider != null) Physics2D.IgnoreCollision(bladeCollider, c, ignore);
            if (handleCollider != null) Physics2D.IgnoreCollision(handleCollider, c, ignore);
        }
    }

    private void Deal(float damage, Vector2 point, EnemyHealth2D enemy = null)
    {
       enemy ??= stuckEnemy;
         if (enemy == null || damage <= 0f || enemy.IsDead)
            return;
        if (enemy.DamageLocked)
        {
            enemy.ShowBlockedHit(point);
            return;
        }
        DamagedEnemy?.Invoke(enemy, Mathf.Min(damage, enemy.CurrentHealth), point);
        enemy.TakeDamage(damage, point);
    }

    private bool HandleInside(Vector2 offset)
    {
        foreach (Vector2 local in handleSamples)
            if (InsideEnemy((Vector2)transform.TransformPoint(local) + offset))
                return true;
        return false;
    }

    private bool BladeInside(Vector2 offset)
    {
        int n = Mathf.Max(2, bladeSamples);
        for (int i = 0; i < n; i++)
        {
            Vector2 local = Vector2.Lerp(bladeBase, bladeTip, i / (float)(n - 1));
            if (InsideEnemy((Vector2)transform.TransformPoint(local) + offset))
                return true;
        }
        return false;
    }

    private bool InsideEnemy(Vector2 point)
    {
        foreach (Collider2D c in stuckColliders)
            if (c != null && c.OverlapPoint(point))
                return true;
        return false;
    }

    private Vector2 BladeMidpoint() => transform.TransformPoint((bladeBase + bladeTip) * 0.5f);

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawLine(transform.TransformPoint(bladeBase), transform.TransformPoint(bladeTip));
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(transform.TransformPoint(new Vector2(guardX, -guardHalfHeight)),
            transform.TransformPoint(new Vector2(guardX, guardHalfHeight)));
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum SawRecallTrigger
{
    /// <summary>The recall runs while the key is held (up to the max duration).</summary>
    Hold,
    /// <summary>One press starts a recall that runs for the set duration.</summary>
    Press,
}

/// <summary>
/// Recall ability: kills the saw's momentum on the spot, then pulls it toward the player while the saw glows red.
/// Put it on the Saw next to <see cref="SawImpactDamage2D"/>. Every value can be tuned in the Inspector.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public sealed class SawRecall2D : MonoBehaviour
{
    [Header("Input")]
    [SerializeField, Tooltip("Keyboard key that triggers the recall.")]
    private Key recallKey = Key.Space;
    [SerializeField, Tooltip("Also trigger the recall with the right mouse button.")]
    private bool useRightMouseButton = false;
    [SerializeField, Tooltip("Hold: active while the key is held. Press: one press runs it for the duration.")]
    private SawRecallTrigger trigger = SawRecallTrigger.Hold;

    [Header("Timing")]
    [SerializeField, Min(0f), Tooltip("Press mode: how long one recall lasts. Hold mode: the longest it can be held. 0 = no limit in Hold mode.")]
    private float duration = 1.2f;
    [SerializeField, Min(0f), Tooltip("Seconds after a recall ends before it can be used again.")]
    private float cooldown = 2f;
    [SerializeField, Tooltip("End the recall as soon as the saw reaches the stop distance.")]
    private bool endOnArrival = false;

    [Header("Stop")]
    [SerializeField, Tooltip("Zero the saw's velocity the moment the recall starts.")]
    private bool stopMomentumOnStart = true;
    [SerializeField, Tooltip("Also zero the chain links' velocity at the start, so the chain does not whip the saw on.")]
    private bool stopChainOnStart = true;
    [SerializeField, Range(0f, 1f), Tooltip("Chain link velocity kept each physics step while the recall runs (1 = untouched, 0 = frozen).")]
    private float chainVelocityRetention = 0.85f;

    [Header("Pull")]
    [SerializeField, Min(0f), Tooltip("How fast the saw speeds up toward the player (units/s²). Higher = snappier pull.")]
    private float pullStrength = 40f;
    [SerializeField, Min(0f), Tooltip("Top speed of the pull (units/s), on top of the player's own movement.")]
    private float maxPullSpeed = 12f;
    [SerializeField, Min(0f), Tooltip("Within this distance of the player the pull eases off to avoid overshooting.")]
    private float slowDownRadius = 1.5f;
    [SerializeField, Min(0f), Tooltip("Distance from the player at which the saw counts as arrived and stops.")]
    private float stopDistance = 0.6f;

    [Header("Saw while recalling")]
    [SerializeField, Tooltip("Keep the saw spinning during the recall. Off = the spin is stopped too.")]
    private bool keepSpinning = false;
    [SerializeField, Tooltip("Let the saw keep dealing damage while it is being pulled.")]
    private bool dealDamageWhileRecalling = false;

    [Header("Look")]
    [SerializeField, Tooltip("Tint of the blade while the recall is active.")]
    private Color recallTint = new(1f, 0.35f, 0.3f, 1f);
    [SerializeField, Range(0f, 1f), Tooltip("How strongly the tint replaces the blade's normal color.")]
    private float tintStrength = 0.75f;
    [SerializeField, Min(0f), Tooltip("Seconds to fade the tint in and out. 0 = instant.")]
    private float tintFadeTime = 0.12f;
    [SerializeField, Tooltip("Sprites to tint. Empty = every sprite on the saw and its children.")]
    private SpriteRenderer[] tintedSprites;

    [Header("References (found automatically when empty)")]
    [SerializeField, Tooltip("What the saw is pulled toward. Defaults to the object named Player.")]
    private Transform player;
    [SerializeField, Tooltip("Parent of the chain links. Defaults to the saw's parent (the rig); the saw and player are skipped.")]
    private Transform chainRoot;

    private Rigidbody2D sawBody;
    private Rigidbody2D playerBody;
    private SawImpactDamage2D sawDamage;
    private readonly List<Rigidbody2D> chainBodies = new();
    private Color[] baseColors;
    private float tintAmount;
    private float activeSince;
    private float readyAt;

    public bool IsActive { get; private set; }
    public bool IsReady => !IsActive && Time.time >= readyAt;
    public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);
    /// <summary>0 right after a recall ends, 1 when it is ready again (handy for a HUD meter).</summary>
    public float CooldownProgress => cooldown <= 0f ? 1f : 1f - CooldownRemaining / cooldown;

    public event Action Started;
    public event Action Ended;

    private void Awake()
    {
        sawBody = GetComponent<Rigidbody2D>();
        sawDamage = GetComponent<SawImpactDamage2D>();

        if (player == null)
        {
            GameObject found = GameObject.Find("Player");
            if (found != null) player = found.transform;
        }
        if (player != null)
            playerBody = player.GetComponent<Rigidbody2D>();

        if (chainRoot == null)
            chainRoot = transform.parent;
        if (chainRoot != null)
            foreach (Rigidbody2D body in chainRoot.GetComponentsInChildren<Rigidbody2D>())
                if (body != sawBody && body != playerBody)
                    chainBodies.Add(body);

        if (tintedSprites == null || tintedSprites.Length == 0)
            tintedSprites = GetComponentsInChildren<SpriteRenderer>();
        baseColors = new Color[tintedSprites.Length];
        for (int i = 0; i < tintedSprites.Length; i++)
            baseColors[i] = tintedSprites[i] != null ? tintedSprites[i].color : Color.white;
    }

    private void OnDisable()
    {
        if (IsActive)
            EndRecall();
        tintAmount = 0f;
        ApplyTint();
    }

    private void Update()
    {
        HandleInput();
        UpdateTint();
    }

    private void HandleInput()
    {
        if (Time.timeScale <= 0f || player == null)
            return;

        bool pressed = false, held = false;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && recallKey != Key.None)
        {
            pressed |= keyboard[recallKey].wasPressedThisFrame;
            held |= keyboard[recallKey].isPressed;
        }
        Mouse mouse = Mouse.current;
        if (useRightMouseButton && mouse != null)
        {
            pressed |= mouse.rightButton.wasPressedThisFrame;
            held |= mouse.rightButton.isPressed;
        }

        if (!IsActive)
        {
            if (pressed && IsReady)
                StartRecall();
            return;
        }

        bool timeUp = duration > 0f && Time.time - activeSince >= duration;
        if (trigger == SawRecallTrigger.Hold ? (!held || timeUp) : timeUp)
            EndRecall();
    }

    private void FixedUpdate()
    {
        if (!IsActive || player == null)
            return;

        Vector2 target = playerBody != null ? playerBody.worldCenterOfMass : (Vector2)player.position;
        Vector2 targetVelocity = playerBody != null ? playerBody.linearVelocity : Vector2.zero;
        Vector2 toPlayer = target - sawBody.worldCenterOfMass;
        float distance = toPlayer.magnitude;

        Vector2 desired;
        if (distance <= stopDistance)
        {
            // Arrived: ride along with the player.
            desired = targetVelocity;
            if (endOnArrival)
            {
                sawBody.linearVelocity = desired;
                EndRecall();
                return;
            }
        }
        else
        {
            float ease = slowDownRadius > stopDistance
                ? Mathf.Clamp01((distance - stopDistance) / (slowDownRadius - stopDistance))
                : 1f;
            desired = targetVelocity + toPlayer / distance * (maxPullSpeed * ease);
        }

        sawBody.linearVelocity = Vector2.MoveTowards(sawBody.linearVelocity, desired, pullStrength * Time.fixedDeltaTime);
        if (!keepSpinning)
            sawBody.angularVelocity = 0f;

        if (chainVelocityRetention < 1f)
            foreach (Rigidbody2D link in chainBodies)
                if (link != null)
                    link.linearVelocity = targetVelocity + (link.linearVelocity - targetVelocity) * chainVelocityRetention;
    }

    private void StartRecall()
    {
        IsActive = true;
        activeSince = Time.time;

        if (stopMomentumOnStart)
        {
            sawBody.linearVelocity = Vector2.zero;
            if (!keepSpinning)
                sawBody.angularVelocity = 0f;
        }
        if (stopChainOnStart)
            foreach (Rigidbody2D link in chainBodies)
                if (link != null)
                {
                    link.linearVelocity = Vector2.zero;
                    link.angularVelocity = 0f;
                }

        if (sawDamage != null)
        {
            sawDamage.SpinSuppressed = !keepSpinning;
            sawDamage.DamageSuppressed = !dealDamageWhileRecalling;
        }
        Started?.Invoke();
    }

    private void EndRecall()
    {
        IsActive = false;
        readyAt = Time.time + cooldown;
        if (sawDamage != null)
        {
            sawDamage.SpinSuppressed = false;
            sawDamage.DamageSuppressed = false;
        }
        Ended?.Invoke();
    }

    private void UpdateTint()
    {
        float target = IsActive ? 1f : 0f;
        float before = tintAmount;
        tintAmount = tintFadeTime > 0f
            ? Mathf.MoveTowards(tintAmount, target, Time.unscaledDeltaTime / tintFadeTime)
            : target;
        if (!Mathf.Approximately(before, tintAmount))
            ApplyTint();
    }

    private void ApplyTint()
    {
        if (tintedSprites == null || baseColors == null)
            return;

        for (int i = 0; i < tintedSprites.Length; i++)
        {
            if (tintedSprites[i] == null)
                continue;
            Color tinted = Color.Lerp(baseColors[i], recallTint, tintStrength);
            tinted.a = baseColors[i].a;
            tintedSprites[i].color = Color.Lerp(baseColors[i], tinted, tintAmount);
        }
    }
}

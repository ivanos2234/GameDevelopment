using UnityEngine;

/// <summary>
/// Added at runtime by <see cref="SwordStick2D"/> to an enemy that normally stands still: gives it a dynamic
/// Rigidbody2D so the sword can drag it around, lets it slide a little after the sword rips out, then makes it
/// stand still again where it ended up.
/// </summary>
[DisallowMultipleComponent]
public sealed class DraggedEnemy2D : MonoBehaviour
{
    private Rigidbody2D body;
    private bool addedBody;
    private RigidbodyType2D originalType;
    private float originalLinearDamping;
    private float originalAngularDamping;
    private bool originalFreezeRotation;
    private bool dragging;
    private float settleAt;
    private float settleSpeed;

    public Rigidbody2D Body => body;

    /// <summary>Makes <paramref name="enemy"/> draggable (or keeps it so when it is still sliding) and returns its body.</summary>
    public static Rigidbody2D Begin(GameObject enemy, float mass, float linearDamping, float angularDamping, bool freezeRotation)
    {
        DraggedEnemy2D dragged = enemy.GetComponent<DraggedEnemy2D>();
        if (dragged == null)
            dragged = enemy.AddComponent<DraggedEnemy2D>();
        dragged.StartDrag(mass, linearDamping, angularDamping, freezeRotation);
        return dragged.body;
    }

    private void StartDrag(float mass, float linearDamping, float angularDamping, bool freezeRotation)
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
            if (body == null)
            {
                body = gameObject.AddComponent<Rigidbody2D>();
                addedBody = true;
            }
            else
            {
                originalType = body.bodyType;
                originalLinearDamping = body.linearDamping;
                originalAngularDamping = body.angularDamping;
                originalFreezeRotation = body.freezeRotation;
            }
        }

        body.bodyType = RigidbodyType2D.Dynamic;
        body.gravityScale = 0f;
        body.mass = Mathf.Max(0.01f, mass);
        body.linearDamping = linearDamping;
        body.angularDamping = angularDamping;
        body.freezeRotation = freezeRotation;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        dragging = true;

        // It no longer blocks paths while it moves.
        NavGrid2D.MarkDirty();
    }

    /// <summary>The sword came out: slide for up to <paramref name="slideTime"/> seconds with the given damping, then stand still.</summary>
    public void EndDrag(float slideTime, float slideDamping, float stopSpeed)
    {
        if (body == null)
        {
            Destroy(this);
            return;
        }

        dragging = false;
        body.linearDamping = slideDamping;
        settleAt = Time.time + slideTime;
        settleSpeed = stopSpeed;
    }

    private void FixedUpdate()
    {
        if (dragging || body == null)
            return;

        if (Time.time >= settleAt || body.linearVelocity.magnitude <= settleSpeed)
            Settle();
    }

    private void Settle()
    {
        if (body != null)
        {
            if (addedBody)
            {
                Destroy(body);
            }
            else
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
                body.bodyType = originalType;
                body.linearDamping = originalLinearDamping;
                body.angularDamping = originalAngularDamping;
                body.freezeRotation = originalFreezeRotation;
            }
        }

        // Standing still again: paths go around it at its new spot.
        NavGrid2D.MarkDirty();
        Destroy(this);
    }
}

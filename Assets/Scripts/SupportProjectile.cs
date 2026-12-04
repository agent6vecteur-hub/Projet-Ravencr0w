using System;
using UnityEngine;

/// <summary>
/// Glowing energy pulse projectile fired by SupportCombat (both player-controlled and AI-controlled).
/// Sweeps with a SphereCast each frame so fast shots never tunnel through enemies.
/// </summary>
public sealed class SupportProjectile : MonoBehaviour
{
    private Vector3 _velocity;
    private float _damage;
    private float _knockbackForce;
    private float _lifetime;
    private Transform _ownerRoot;
    private LayerMask _enemyMask;
    private LayerMask _worldMask;
    private Color _color;
    private Material _material;
    private Action<float> _onEnemyHit;
    private readonly Collider[] _overlapBuffer = new Collider[8];

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    public static void Spawn(
        Vector3 origin,
        Vector3 direction,
        float speed,
        float damage,
        float knockbackForce,
        float maxRange,
        Transform ownerRoot,
        LayerMask enemyMask,
        Color color,
        Action<float> onEnemyHit = null)
    {
        var root = new GameObject("SupportPulseBolt");
        Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
        root.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(dir));

        var proj = root.AddComponent<SupportProjectile>();
        proj.Init(dir * speed, damage, knockbackForce, maxRange / Mathf.Max(1f, speed), ownerRoot, enemyMask, color, onEnemyHit);
    }

    private void Init(
        Vector3 velocity,
        float damage,
        float knockbackForce,
        float lifetime,
        Transform ownerRoot,
        LayerMask enemyMask,
        Color color,
        Action<float> onEnemyHit)
    {
        _velocity = velocity;
        _damage = damage;
        _knockbackForce = knockbackForce;
        _lifetime = Mathf.Clamp(lifetime, 0.25f, 3.0f);
        _ownerRoot = ownerRoot;
        _enemyMask = enemyMask.value != 0 ? enemyMask : ~0;
        _worldMask = LayerMask.GetMask("Default");
        _color = color;
        _onEnemyHit = onEnemyHit;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        _material = new Material(shader);
        if (_material.HasProperty(BaseColorId)) _material.SetColor(BaseColorId, color);
        if (_material.HasProperty(ColorId)) _material.SetColor(ColorId, color);

        var bolt = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bolt.name = "BoltCore";
        bolt.transform.SetParent(transform, false);
        bolt.transform.localScale = new Vector3(0.11f, 0.11f, 0.80f);
        if (bolt.TryGetComponent<Collider>(out var col)) Destroy(col);

        var rend = bolt.GetComponent<Renderer>();
        rend.sharedMaterial = _material;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        _lifetime -= dt;
        if (_lifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        // Check immediate overlap first in case an enemy is right at the muzzle
        if (TryHitOverlappingEnemy())
            return;

        Vector3 step = _velocity * dt;
        float stepDist = step.magnitude;
        if (stepDist > 0.0001f)
        {
            Vector3 dir = step / stepDist;

            // 1. Check enemies first with generous 0.35m radius so shots connect reliably
            if (Physics.SphereCast(transform.position, 0.35f, dir, out RaycastHit enemyHit, stepDist, _enemyMask, QueryTriggerInteraction.Ignore))
            {
                if (TryDamageCollider(enemyHit.collider, enemyHit.point))
                    return;
            }

            // 2. Check solid world geometry (walls/floor) with tight 0.10m radius
            if (Physics.SphereCast(transform.position, 0.10f, dir, out RaycastHit worldHit, stepDist, _worldMask, QueryTriggerInteraction.Ignore))
            {
                if (_ownerRoot == null || worldHit.transform.root != _ownerRoot)
                {
                    if (worldHit.collider.GetComponentInParent<PlayerHealth>() == null)
                    {
                        CombatSlashVfx.SpawnHitBurst(worldHit.point, _color, 0.45f, 0.12f);
                        Destroy(gameObject);
                        return;
                    }
                }
            }
        }

        transform.position += step;
    }

    private bool TryHitOverlappingEnemy()
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, 0.30f, _overlapBuffer, _enemyMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider col = _overlapBuffer[i];
            if (TryDamageCollider(col, transform.position))
                return true;
        }
        return false;
    }

    private bool TryDamageCollider(Collider col, Vector3 hitPoint)
    {
        if (col == null) return false;
        if (_ownerRoot != null && col.transform.root == _ownerRoot) return false;
        if (col.GetComponentInParent<PlayerHealth>() != null) return false;

        IDamageable target = col.GetComponentInParent<IDamageable>();
        if (target == null) return false;

        Vector3 kb = _velocity.normalized * _knockbackForce;
        target.TakeDamage(_damage, kb);
        _onEnemyHit?.Invoke(_damage);
        CombatSlashVfx.SpawnHitBurst(hitPoint, _color, 0.68f, 0.18f);
        Destroy(gameObject);
        return true;
    }

    private void OnDestroy()
    {
        if (_material != null)
            Destroy(_material);
    }
}


using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Dual-range Support fighter combat controller:
/// - Mid / Long Range (> closeFistRange): Fires glowing emerald Pulse Blaster shots.
/// - Close Range (<= closeFistRange): Automatically switches to snappy 3-hit Fist combos.
/// Supports both direct player control and autonomous CompanionAI execution.
/// </summary>
[RequireComponent(typeof(PlayerInput))]
public class SupportCombat : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private Transform fistPoint;
    [SerializeField] private LayerMask enemyLayer;

    [Header("Ranged Gun (Mid / Long Range)")]
    [SerializeField] private float rangedDamage = 16f;
    [SerializeField] private float rangedFireCooldown = 0.38f;
    [SerializeField] private float projectileSpeed = 28f;
    [SerializeField] private float maxRange = 24f;
    [SerializeField] private float rangedKnockback = 3.2f;

    [Header("Close-Quarters Fists")]
    [SerializeField] private float closeFistRange = 2.4f;
    [SerializeField] private float fistHitRadius = 1.65f;
    [SerializeField] private float[] fistComboDamages = { 14f, 18f, 28f };
    [SerializeField] private float fistCooldown = 0.30f;
    [SerializeField] private float comboResetTime = 1.0f;
    [SerializeField] private float fistKnockback = 5.5f;

    [Header("Visuals")]
    [SerializeField] private Color pulseColor = new Color(0.18f, 0.96f, 0.64f, 1f);

    public event Action<int, float, int> OnAttackHit;
    public event Action OnRangedShotExecuted;
    public event Action<int> OnFistAttackExecuted;

    private PlayerInput _playerInput;
    private InputAction _attackAction;
    private PlayerMovement _movement;
    private PlayerPlaceholderRig _rig;
    private TargetLockOn _lockOn;

    private float _lastShotTime = -10f;
    private float _lastFistTime = -10f;
    private int _fistComboIndex;
    private readonly Collider[] _hitBuffer = new Collider[12];

    private void Awake()
    {
        _playerInput = GetComponent<PlayerInput>();
        _movement = GetComponent<PlayerMovement>();
        _rig = GetComponent<PlayerPlaceholderRig>();
        _lockOn = GetComponent<TargetLockOn>();
        BindInputActions();
    }

    private void OnEnable()
    {
        BindInputActions();
    }

    private void BindInputActions()
    {
        if (_playerInput == null) _playerInput = GetComponent<PlayerInput>();
        if (_playerInput != null && _playerInput.actions != null)
        {
            _attackAction = _playerInput.actions.FindAction("Attack");
            _attackAction?.Enable();
        }
    }

    private void Update()
    {
        if (_attackAction != null && _attackAction.WasPressedThisFrame())
        {
            TryPlayerAttack();
        }
    }

    private void TryPlayerAttack()
    {
        // Check if an enemy is right in melee range -> use Fists; otherwise fire Pulse Gun!
        Transform closeEnemy = FindCloseEnemy();
        if (closeEnemy != null)
        {
            ExecuteFistAttack(closeEnemy, isPlayerControlled: true);
        }
        else
        {
            Vector3 aimPoint = ResolvePlayerAimPoint();
            ExecuteRangedShot(aimPoint, isPlayerControlled: true);
        }
    }

    public bool ExecuteAIRangedShot(Transform target)
    {
        if (target == null) return false;
        Vector3 aimPoint = GetAimPoint(target);
        return ExecuteRangedShot(aimPoint, isPlayerControlled: false);
    }

    public bool ExecuteAIFistAttack(Transform target)
    {
        return ExecuteFistAttack(target, isPlayerControlled: false);
    }

    private bool ExecuteRangedShot(Vector3 targetPoint, bool isPlayerControlled)
    {
        if (Time.time < _lastShotTime + rangedFireCooldown) return false;
        _lastShotTime = Time.time;

        // Rotate toward the aim point first so muzzle origin is always aligned cleanly at shoulder height
        Vector3 toTargetFromBody = targetPoint - (transform.position + Vector3.up * 1.25f);
        Vector3 flatDir = new Vector3(toTargetFromBody.x, 0f, toTargetFromBody.z);
        if (flatDir.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(flatDir.normalized);

        // Use consistent shoulder-height muzzle origin so first shots never fire downward from resting arm pose
        Vector3 muzzlePos = transform.position + transform.rotation * new Vector3(0.30f, 1.30f, 0.85f);
        Vector3 fireDelta = targetPoint - muzzlePos;
        Vector3 fireDir = fireDelta.sqrMagnitude > 0.04f ? fireDelta.normalized : transform.forward;
        int enemyMask = enemyLayer.value != 0 ? enemyLayer.value : ~0;

        _rig?.TriggerRangedShotPose();
        OnRangedShotExecuted?.Invoke();
        CombatSlashVfx.SpawnHitBurst(muzzlePos, pulseColor, 0.36f, 0.10f);

        Action<float> onHit = isPlayerControlled
            ? (Action<float>)(dmg =>
            {
                OnAttackHit?.Invoke(1, dmg, 1);
                var hitCam = FindAnyObjectByType<ThirdPersonCamera>();
                hitCam?.AddShake(0.09f);
            })
            : null;

        SupportProjectile.Spawn(
            muzzlePos,
            fireDir,
            projectileSpeed,
            rangedDamage,
            rangedKnockback,
            maxRange,
            transform.root,
            enemyMask,
            pulseColor,
            onHit);

        if (isPlayerControlled)
        {
            PlayerHabitTracker.Instance?.RegisterAttack(0);
            var cam = FindAnyObjectByType<ThirdPersonCamera>();
            cam?.AddShake(0.05f);
        }

        return true;
    }

    private bool ExecuteFistAttack(Transform target, bool isPlayerControlled)
    {
        if (Time.time < _lastFistTime + fistCooldown) return false;
        if (Time.time - _lastFistTime > comboResetTime) _fistComboIndex = 0;

        int executedIndex = _fistComboIndex;
        float damage = fistComboDamages[executedIndex];
        bool isFinisher = executedIndex >= fistComboDamages.Length - 1;

        if (target != null)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(toTarget.normalized);
        }

        if (isPlayerControlled)
            _movement?.ApplyAttackLunge(transform.forward, isFinisher ? 4.5f : 3.2f);

        _rig?.TriggerAttackPose(executedIndex);
        OnFistAttackExecuted?.Invoke(executedIndex);

        Vector3 origin = fistPoint != null
            ? fistPoint.position
            : transform.position + transform.forward * 1.0f + Vector3.up * 1.05f;

        CombatSlashVfx.SpawnSlash(
            origin,
            transform.rotation * Quaternion.Euler(0f, executedIndex == 1 ? 22f : -22f, executedIndex == 1 ? -16f : 16f),
            pulseColor,
            isFinisher ? 1.15f : 0.85f,
            0.16f,
            executedIndex == 1 ? -460f : 460f);
        if (isFinisher)
            CombatSlashVfx.SpawnFinisherShockwave(transform.position + transform.forward * 1.0f, pulseColor, 2.2f, 0.26f);

        int mask = enemyLayer.value != 0 ? enemyLayer.value : ~0;
        int count = Physics.OverlapSphereNonAlloc(origin, fistHitRadius, _hitBuffer, mask);
        int hits = 0;
        for (int i = 0; i < count; i++)
        {
            Collider col = _hitBuffer[i];
            if (col == null || col.transform.root == transform.root) continue;
            if (col.GetComponentInParent<PlayerHealth>() != null) continue;

            IDamageable dmg = col.GetComponentInParent<IDamageable>();
            if (dmg != null)
            {
                Vector3 kb = (col.transform.position - transform.position).normalized *
                             (isFinisher ? fistKnockback * 1.35f : fistKnockback);
                dmg.TakeDamage(damage, kb);
                CombatSlashVfx.SpawnHitBurst(col.ClosestPoint(origin), pulseColor, isFinisher ? 0.85f : 0.55f);
                hits++;
            }
        }

        if (isPlayerControlled)
        {
            PlayerHabitTracker.Instance?.RegisterAttack(executedIndex);
            if (hits > 0)
            {
                OnAttackHit?.Invoke(executedIndex + 1, damage, hits);
                var cam = FindAnyObjectByType<ThirdPersonCamera>();
                cam?.AddShake(isFinisher ? 0.2f : 0.1f);
            }
        }

        _fistComboIndex = (_fistComboIndex + 1) % fistComboDamages.Length;
        _lastFistTime = Time.time;
        return true;
    }

    private Transform FindCloseEnemy()
    {
        if (_lockOn != null && _lockOn.IsLockedOn)
        {
            float lockedDist = Vector3.Distance(transform.position, _lockOn.CurrentTarget.position);
            if (lockedDist <= closeFistRange)
                return _lockOn.CurrentTarget;
        }

        int mask = enemyLayer.value != 0 ? enemyLayer.value : ~0;
        int count = Physics.OverlapSphereNonAlloc(transform.position, closeFistRange, _hitBuffer, mask);
        Transform closest = null;
        float bestSqr = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider col = _hitBuffer[i];
            if (col == null || col.transform.root == transform.root) continue;
            if (col.GetComponentInParent<PlayerHealth>() != null) continue;
            if (col.GetComponentInParent<IDamageable>() is not Component comp) continue;

            float sqr = (comp.transform.position - transform.position).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                closest = comp.transform;
            }
        }

        return closest;
    }

    private Vector3 ResolvePlayerAimPoint()
    {
        // 1. Locked-on enemy always gets exact center-mass aim
        if (_lockOn != null && _lockOn.IsLockedOn)
            return _lockOn.GetTargetAimPoint();

        Camera cam = Camera.main;
        int enemyMask = enemyLayer.value != 0 ? enemyLayer.value : ~0;

        // 2. Soft free-aim assist: find the enemy closest to the center of the camera view
        if (cam != null)
        {
            AdaptiveEnemyAI[] enemies = FindObjectsByType<AdaptiveEnemyAI>();
            Transform bestEnemy = null;
            float bestAngle = 22f; // generous 22-degree forward aim cone

            for (int i = 0; i < enemies.Length; i++)
            {
                AdaptiveEnemyAI enemy = enemies[i];
                if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;

                Vector3 aimPos = GetAimPoint(enemy.transform);
                float dist = Vector3.Distance(transform.position, aimPos);
                if (dist > maxRange || dist < 0.5f) continue;

                Vector3 camToEnemy = (aimPos - cam.transform.position).normalized;
                float angle = Vector3.Angle(cam.transform.forward, camToEnemy);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    bestEnemy = enemy.transform;
                }
            }

            if (bestEnemy != null)
                return GetAimPoint(bestEnemy);

            // 3. Direct camera ray on Enemy layer only
            if (Physics.SphereCast(cam.transform.position, 0.6f, cam.transform.forward, out RaycastHit enemyHit, maxRange, enemyMask, QueryTriggerInteraction.Ignore))
            {
                if (enemyHit.transform.root != transform.root && enemyHit.collider.GetComponentInParent<PlayerHealth>() == null)
                    return enemyHit.point;
            }

            // 4. Fallback: shoot cleanly along camera horizontal direction at chest height (never into the floor at your feet!)
            Vector3 flatCamForward = cam.transform.forward;
            flatCamForward.y = Mathf.Clamp(flatCamForward.y, -0.05f, 0.35f);
            if (flatCamForward.sqrMagnitude < 0.01f) flatCamForward = transform.forward;
            return transform.position + Vector3.up * 1.25f + flatCamForward.normalized * maxRange;
        }

        return transform.position + Vector3.up * 1.25f + transform.forward * maxRange;
    }

    private static Vector3 GetAimPoint(Transform target)
    {
        if (target.TryGetComponent<Collider>(out var col))
            return col.bounds.center;
        return target.position + Vector3.up * 1.1f;
    }
}

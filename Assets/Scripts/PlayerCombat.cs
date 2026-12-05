using System;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInput))]
public class PlayerCombat : MonoBehaviour
{
    [Header("Zone de frappe")]
    [SerializeField] private Transform attackPoint;
    [SerializeField] private float attackRange = 1.9f;
    [SerializeField] private LayerMask enemyLayer;

    [Header("Combo (3 coups)")]
    [SerializeField] private float[] comboDamages = { 15f, 20f, 35f };
    [SerializeField] private float attackCooldown = 0.32f;
    [SerializeField] private float comboResetTime = 1.1f;
    [SerializeField] private float knockbackForce = 6f;
    [SerializeField] private float attackLungeForce = 4.5f;

    [Header("Feedback visuel")]
    [SerializeField] private Color slashColor = new Color(0.13f, 0.88f, 1f, 1f);
    [SerializeField] private Color finisherSlashColor = new Color(0.55f, 0.95f, 1f, 1f);

    public int CurrentComboStep => _comboIndex;
    public event Action<int, float> OnAttackExecuted;
    public event Action<int, float, int> OnAttackHit;

    private PlayerInput _playerInput;
    private InputAction _attackAction;
    private PlayerMovement _movement;
    private PlayerPlaceholderRig _rig;
    private TargetLockOn _lockOn;

    private int _comboIndex;
    private float _lastAttackTime = -10f;

    // Buffer pré-alloué = zéro lag / zéro GC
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
            TryAttack();
        }
    }

    /// <summary>
    /// Allows CompanionAI to execute the Striker's 3-hit melee combo autonomously when not player-controlled.
    /// </summary>
    public bool ExecuteAIAttack(Transform target)
    {
        if (Time.time < _lastAttackTime + attackCooldown) return false;
        if (Time.time - _lastAttackTime > comboResetTime) _comboIndex = 0;

        int executedIndex = _comboIndex;
        float damage = comboDamages[executedIndex];
        bool isFinisher = executedIndex >= comboDamages.Length - 1;

        if (target != null)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(toTarget.normalized);
        }

        _rig?.TriggerAttackPose(executedIndex);
        SpawnComboSlashVfx(executedIndex, isFinisher);
        PerformHitCheck(damage, isFinisher);
        OnAttackExecuted?.Invoke(executedIndex + 1, damage);

        _comboIndex = (_comboIndex + 1) % comboDamages.Length;
        _lastAttackTime = Time.time;
        return true;
    }

    private void TryAttack()
    {
        if (Time.time < _lastAttackTime + attackCooldown) return;

        // Reset le combo si on attend trop longtemps
        if (Time.time - _lastAttackTime > comboResetTime)
            _comboIndex = 0;

        int executedIndex = _comboIndex;
        float damage = comboDamages[executedIndex];
        bool isFinisher = executedIndex >= comboDamages.Length - 1;

        // Oriente légèrement vers la cible verrouillée et ajoute un micro-lunge vers l'avant
        Vector3 attackDir = transform.forward;
        if (_lockOn != null && _lockOn.IsLockedOn)
        {
            Vector3 toTarget = _lockOn.CurrentTarget.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.01f)
            {
                attackDir = toTarget.normalized;
                transform.rotation = Quaternion.LookRotation(attackDir);
            }
        }

        _movement?.ApplyAttackLunge(attackDir, isFinisher ? attackLungeForce * 1.4f : attackLungeForce);
        _rig?.TriggerAttackPose(executedIndex);
        SpawnComboSlashVfx(executedIndex, isFinisher);

        int hits = PerformHitCheck(damage, isFinisher);
        PlayerHabitTracker.Instance?.RegisterAttack(executedIndex);

        OnAttackExecuted?.Invoke(executedIndex + 1, damage);
        if (hits > 0)
        {
            OnAttackHit?.Invoke(executedIndex + 1, damage, hits);
            var cam = FindAnyObjectByType<ThirdPersonCamera>();
            cam?.AddShake(isFinisher ? 0.24f : 0.11f);
        }

        Debug.Log($"Combo coup #{executedIndex + 1} ! Dégâts : {damage} (Touches : {hits})");

        _comboIndex = (_comboIndex + 1) % comboDamages.Length;
        _lastAttackTime = Time.time;
    }

    private void SpawnComboSlashVfx(int executedIndex, bool isFinisher)
    {
        Vector3 origin = attackPoint != null
            ? attackPoint.position
            : transform.position + transform.forward * 1.1f + Vector3.up * 1f;

        Quaternion tilt;
        float sweep;
        if (executedIndex == 0)
        {
            tilt = Quaternion.Euler(0f, -25f, 14f);
            sweep = 480f;
        }
        else if (executedIndex == 1)
        {
            tilt = Quaternion.Euler(0f, 25f, -14f);
            sweep = -480f;
        }
        else
        {
            tilt = Quaternion.Euler(12f, 0f, 90f);
            sweep = 260f;
        }

        CombatSlashVfx.SpawnSlash(
            origin,
            transform.rotation * tilt,
            isFinisher ? finisherSlashColor : slashColor,
            isFinisher ? 1.38f : 1.05f,
            isFinisher ? 0.24f : 0.18f,
            sweep);

        if (isFinisher)
        {
            CombatSlashVfx.SpawnSlash(
                origin + Vector3.up * 0.08f,
                transform.rotation * Quaternion.Euler(0f, 0f, 16f),
                finisherSlashColor,
                1.28f,
                0.24f,
                -360f);
            CombatSlashVfx.SpawnFinisherShockwave(
                transform.position + transform.forward * 1.15f,
                finisherSlashColor,
                2.7f,
                0.30f);
        }
    }

    private int PerformHitCheck(float damage, bool isFinisher)
    {
        Vector3 origin = attackPoint != null
            ? attackPoint.position
            : transform.position + transform.forward * 1.1f + Vector3.up * 1f;

        int mask = enemyLayer.value != 0 ? enemyLayer.value : ~0;
        int hitCount = Physics.OverlapSphereNonAlloc(origin, attackRange, _hitBuffer, mask);
        int landedHits = 0;

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = _hitBuffer[i];
            if (col == null || col.transform.root == transform.root) continue; // Ne pas se taper soi-même

            IDamageable target = col.GetComponentInParent<IDamageable>();
            if (target != null)
            {
                Vector3 knockback = (col.transform.position - transform.position).normalized *
                                    (isFinisher ? knockbackForce * 1.45f : knockbackForce);
                target.TakeDamage(damage, knockback);
                CombatSlashVfx.SpawnHitBurst(col.ClosestPoint(origin), isFinisher ? finisherSlashColor : slashColor, isFinisher ? 0.85f : 0.55f);
                landedHits++;
            }
        }

        return landedHits;
    }

    // Affiche ta hitbox en rouge dans la scène Unity pour la régler facilement
    private void OnDrawGizmosSelected()
    {
        Vector3 origin = attackPoint != null
            ? attackPoint.position
            : transform.position + transform.forward * 1.1f + Vector3.up * 1f;

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(origin, attackRange);
    }
}



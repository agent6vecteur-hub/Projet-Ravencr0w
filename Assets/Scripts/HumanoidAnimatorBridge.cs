using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Bridges Glitchborn gameplay controllers (PlayerMovement, PlayerCombat, SupportCombat,
/// PlayerHealth, NavMeshAgent, AdaptiveEnemyAI) to a Mixamo Humanoid AnimatorController.
/// Compatible with GlitchbornHumanoid.controller and any drop-in Mixamo Humanoid clips.
/// </summary>
public class HumanoidAnimatorBridge : MonoBehaviour
{
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int IsDashingHash = Animator.StringToHash("IsDashing");
    private static readonly int IsWindupHash = Animator.StringToHash("IsWindup");
    private static readonly int IsGuardingHash = Animator.StringToHash("IsGuarding");
    private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
    private static readonly int AttackIndexHash = Animator.StringToHash("AttackIndex");
    private static readonly int AttackTriggerHash = Animator.StringToHash("AttackTrigger");
    private static readonly int RangedShotTriggerHash = Animator.StringToHash("RangedShotTrigger");

    [Header("Animator Target")]
    [SerializeField] private Animator targetAnimator;
    [SerializeField] private float speedDampTime = 0.08f;
    [SerializeField] private float airborneDelay = 0.16f;

    private CharacterController _characterController;
    private NavMeshAgent _navAgent;
    private PlayerMovement _playerMovement;
    private PlayerCombat _playerCombat;
    private SupportCombat _supportCombat;
    private PlayerHealth _playerHealth;
    private AdaptiveEnemyAI _enemyAi;

    private Vector3 _lastPosition;
    private float _smoothedSpeed;
    private float _airborneTimer;
    private bool _wasEnemyTelegraphing;
    private int _enemyStrikeToggle;

    private void Awake()
    {
        if (targetAnimator == null)
            targetAnimator = GetComponentInChildren<Animator>(true);

        _characterController = GetComponent<CharacterController>();
        _navAgent = GetComponent<NavMeshAgent>();
        _playerMovement = GetComponent<PlayerMovement>();
        _playerCombat = GetComponent<PlayerCombat>();
        _supportCombat = GetComponent<SupportCombat>();
        _playerHealth = GetComponent<PlayerHealth>();
        _enemyAi = GetComponent<AdaptiveEnemyAI>();

        _lastPosition = transform.position;
    }

    private void OnEnable()
    {
        _lastPosition = transform.position;
        if (_playerCombat != null)
            _playerCombat.OnAttackExecuted += HandlePlayerMeleeAttack;
        if (_supportCombat != null)
        {
            _supportCombat.OnRangedShotExecuted += HandleSupportRangedShot;
            _supportCombat.OnFistAttackExecuted += HandleSupportFistAttack;
        }
    }

    private void OnDisable()
    {
        if (_playerCombat != null)
            _playerCombat.OnAttackExecuted -= HandlePlayerMeleeAttack;
        if (_supportCombat != null)
        {
            _supportCombat.OnRangedShotExecuted -= HandleSupportRangedShot;
            _supportCombat.OnFistAttackExecuted -= HandleSupportFistAttack;
        }
    }

    private void Update()
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        float dt = Time.deltaTime;
        float horizontalSpeed = ComputeHorizontalSpeed(dt);
        _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, horizontalSpeed, dt > 0f ? Mathf.Clamp01(dt * 14f) : 1f);
        if (_smoothedSpeed < 0.04f) _smoothedSpeed = 0f;

        bool isDead = (_playerHealth != null && _playerHealth.IsDead)
                      || (_enemyAi != null && _enemyAi.CurrentHealth <= 0f);
        bool rawGrounded = _characterController == null || !_characterController.enabled || _characterController.isGrounded;
        if (rawGrounded)
            _airborneTimer = 0f;
        else
            _airborneTimer += dt;
        bool isGrounded = _airborneTimer < airborneDelay;
        bool isDashing = _playerMovement != null && _playerMovement.enabled && _playerMovement.IsDashing;

        bool isWindup = _enemyAi != null && _enemyAi.IsTelegraphing;
        bool isGuarding = _enemyAi != null && _enemyAi.IsGuarding;

        // Fire enemy melee strike animation when telegraph transitions directly into strike
        if (_wasEnemyTelegraphing && !isWindup && !isDead)
        {
            TriggerMeleeAttack(_enemyStrikeToggle);
            _enemyStrikeToggle = (_enemyStrikeToggle + 1) % 2;
        }
        _wasEnemyTelegraphing = isWindup;

        targetAnimator.SetFloat(SpeedHash, _smoothedSpeed, speedDampTime, dt);
        targetAnimator.SetBool(IsGroundedHash, isGrounded);
        targetAnimator.SetBool(IsDashingHash, isDashing);
        targetAnimator.SetBool(IsWindupHash, isWindup);
        targetAnimator.SetBool(IsGuardingHash, isGuarding);
        targetAnimator.SetBool(IsDeadHash, isDead);

        _lastPosition = transform.position;
    }

    public void TriggerMeleeAttack(int zeroBasedIndex)
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        int clamped = Mathf.Clamp(zeroBasedIndex, 0, 2);
        targetAnimator.SetInteger(AttackIndexHash, clamped);
        targetAnimator.ResetTrigger(RangedShotTriggerHash);
        targetAnimator.SetTrigger(AttackTriggerHash);
    }

    public void TriggerRangedShot()
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        targetAnimator.ResetTrigger(AttackTriggerHash);
        targetAnimator.SetTrigger(RangedShotTriggerHash);
    }

    private float ComputeHorizontalSpeed(float dt)
    {
        if (_characterController != null && _characterController.enabled)
        {
            Vector3 v = _characterController.velocity;
            v.y = 0f;
            if (v.sqrMagnitude > 0.0001f)
                return v.magnitude;
        }

        if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
        {
            Vector3 v = _navAgent.velocity;
            v.y = 0f;
            if (v.sqrMagnitude > 0.0001f)
                return v.magnitude;
        }

        if (dt > 0.0001f)
        {
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            return delta.magnitude / dt;
        }

        return 0f;
    }

    private void HandlePlayerMeleeAttack(int oneBasedComboStep, float damage)
    {
        TriggerMeleeAttack(oneBasedComboStep - 1);
    }

    private void HandleSupportRangedShot()
    {
        TriggerRangedShot();
    }

    private void HandleSupportFistAttack(int zeroBasedComboIndex)
    {
        TriggerMeleeAttack(zeroBasedComboIndex);
    }
}

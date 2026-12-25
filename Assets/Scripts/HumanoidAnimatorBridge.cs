using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Bridges Glitchborn gameplay controllers (PlayerMovement, PlayerCombat, SupportCombat,
/// PlayerHealth, NavMeshAgent, AdaptiveEnemyAI) to a Mixamo Humanoid AnimatorController.
/// Compatible with GlitchbornHumanoid.controller and any drop-in Mixamo Humanoid clips.
/// </summary>
[DefaultExecutionOrder(-10)]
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
    private static readonly int IdleVariantIndexHash = Animator.StringToHash("IdleVariantIndex");
    private static readonly int IdleVariantTriggerHash = Animator.StringToHash("IdleVariantTrigger");
    private static readonly int HasRifleHash = Animator.StringToHash("HasRifle");
    private static readonly int DrawRifleTriggerHash = Animator.StringToHash("DrawRifle");
    private static readonly int RifleRunStopTriggerHash = Animator.StringToHash("RifleRunStop");

    [Header("Animator Target")]
    [SerializeField] private Animator targetAnimator;
    [SerializeField] private float speedDampTime = 0.12f;
    [SerializeField] private float airborneDelay = 0.16f;
    [Tooltip("Post-animation downward pitch correction (degrees) for models whose Neck/Head bind pose tilts upward (e.g. AvatarSample_B).")]
    [SerializeField] private float headPitchCorrectionDegrees = 0f;

    [Header("Randomized Idle Breaks (30s+)")]
    [SerializeField] private float idleVariantDelay = 30f;
    [SerializeField] private int idleVariantCount = 2;

    [Header("Cami Rifle Locomotion")]
    [SerializeField] private float rifleRunThreshold = 4.5f;
    [SerializeField] private float rifleStopThreshold = 0.35f;

    [Header("Ground Foot Contact")]
    [SerializeField] private bool enableGroundFootSnap = true;
    [SerializeField] private float footSoleClearance = 0.045f;
    [SerializeField] private float groundSnapSpeed = 18f;

    private CharacterController _characterController;
    private NavMeshAgent _navAgent;
    private PlayerMovement _playerMovement;
    private PlayerCombat _playerCombat;
    private SupportCombat _supportCombat;
    private PlayerHealth _playerHealth;
    private AdaptiveEnemyAI _enemyAi;
    private PlayerInventory _inventory;

    private Vector3 _lastPosition;
    private float _smoothedSpeed;
    private float _airborneTimer;
    private float _idleElapsed;
    private int _lastIdleVariant = -1;
    private bool _wasEnemyTelegraphing;
    private int _enemyStrikeToggle;
    private Transform _neckBone;
    private Transform _headBone;
    private Transform _leftFootBone;
    private Transform _rightFootBone;
    private Transform _leftToesBone;
    private Transform _rightToesBone;
    private float _currentVisualYOffset;
    private bool _isCami;
    private bool _hasRifleEquipped;
    private bool _pendingDrawRifle;
    private bool _wasRunningWithRifle;

    private void Awake()
    {
        if (targetAnimator == null)
            targetAnimator = GetComponentInChildren<Animator>(true);

        if (targetAnimator != null && targetAnimator.isHuman)
        {
            _neckBone = targetAnimator.GetBoneTransform(HumanBodyBones.Neck);
            _headBone = targetAnimator.GetBoneTransform(HumanBodyBones.Head);
            _leftFootBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rightFootBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightFoot);
            _leftToesBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftToes);
            _rightToesBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightToes);
        }

        _characterController = GetComponent<CharacterController>();
        _navAgent = GetComponent<NavMeshAgent>();
        _playerMovement = GetComponent<PlayerMovement>();
        _playerCombat = GetComponent<PlayerCombat>();
        _supportCombat = GetComponent<SupportCombat>();
        _playerHealth = GetComponent<PlayerHealth>();
        _enemyAi = GetComponent<AdaptiveEnemyAI>();
        _inventory = GetComponent<PlayerInventory>();
        _isCami = _supportCombat != null || gameObject.name.Contains("Support");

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
        if (_inventory != null)
            _inventory.OnInventoryChanged += HandleInventoryChanged;

        SyncRifleState(triggerDrawOnEquip: false);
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
        if (_inventory != null)
            _inventory.OnInventoryChanged -= HandleInventoryChanged;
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

        UpdateCamiRifleAnimations(isGrounded, isDashing, isDead);
        UpdateIdleVariantTimer(dt, isGrounded, isDashing, isDead, isWindup, isGuarding);

        _lastPosition = transform.position;
    }

    private void HandleInventoryChanged()
    {
        SyncRifleState(triggerDrawOnEquip: true);
    }

    private void SyncRifleState(bool triggerDrawOnEquip)
    {
        bool nowHasRifle = _isCami && HasEquippedRifle();
        bool newlyEquipped = !_hasRifleEquipped && nowHasRifle;
        _hasRifleEquipped = nowHasRifle;

        if (!nowHasRifle)
        {
            _wasRunningWithRifle = false;
            _pendingDrawRifle = false;
        }
        else if (newlyEquipped && triggerDrawOnEquip)
        {
            _pendingDrawRifle = true;
        }

        if (targetAnimator != null && targetAnimator.runtimeAnimatorController != null)
            targetAnimator.SetBool(HasRifleHash, _hasRifleEquipped);
    }

    private bool HasEquippedRifle()
    {
        if (_inventory == null) return false;
        for (int i = 0; i < PlayerInventory.WeaponSlotCount; i++)
        {
            ItemData wep = _inventory.GetSlot(InventorySlotGroup.Weapon, i);
            if (wep != null && wep.category == ItemCategory.Weapon && ItemData.IsRifleClass(wep.weaponClass))
                return true;
        }
        return false;
    }

    private void UpdateCamiRifleAnimations(bool isGrounded, bool isDashing, bool isDead)
    {
        if (!_isCami)
        {
            targetAnimator.SetBool(HasRifleHash, false);
            return;
        }

        SyncRifleState(triggerDrawOnEquip: true);
        targetAnimator.SetBool(HasRifleHash, _hasRifleEquipped);

        if (!_hasRifleEquipped || isDead)
        {
            _wasRunningWithRifle = false;
            _pendingDrawRifle = false;
            return;
        }

        if (_pendingDrawRifle && Time.timeScale > 0.001f && isGrounded && !isDashing)
        {
            _pendingDrawRifle = false;
            _idleElapsed = 0f;
            targetAnimator.ResetTrigger(RifleRunStopTriggerHash);
            targetAnimator.ResetTrigger(IdleVariantTriggerHash);
            targetAnimator.SetTrigger(DrawRifleTriggerHash);
            return;
        }

        if (isGrounded && !isDashing)
        {
            if (_smoothedSpeed >= rifleRunThreshold)
            {
                _wasRunningWithRifle = true;
            }
            else if (_wasRunningWithRifle && _smoothedSpeed <= rifleStopThreshold)
            {
                _wasRunningWithRifle = false;
                _idleElapsed = 0f;
                targetAnimator.ResetTrigger(IdleVariantTriggerHash);
                targetAnimator.SetTrigger(RifleRunStopTriggerHash);
            }
        }
        else
        {
            _wasRunningWithRifle = false;
        }
    }

    private void LateUpdate()
    {
        if (targetAnimator == null)
            return;

        if (Mathf.Abs(headPitchCorrectionDegrees) >= 0.01f)
        {
            if (_headBone == null && targetAnimator.isHuman)
            {
                _neckBone = targetAnimator.GetBoneTransform(HumanBodyBones.Neck);
                _headBone = targetAnimator.GetBoneTransform(HumanBodyBones.Head);
            }

            if (_neckBone != null)
                _neckBone.localRotation *= Quaternion.Euler(headPitchCorrectionDegrees * 0.4f, 0f, 0f);
            if (_headBone != null)
                _headBone.localRotation *= Quaternion.Euler(headPitchCorrectionDegrees * 0.6f, 0f, 0f);
        }

        UpdateGroundFootSnap();
    }

    private void UpdateGroundFootSnap()
    {
        if (!enableGroundFootSnap || !targetAnimator.isHuman)
            return;

        if (_leftFootBone == null)
        {
            _leftFootBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rightFootBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightFoot);
            _leftToesBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftToes);
            _rightToesBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightToes);
        }

        if (_leftFootBone == null || _rightFootBone == null)
            return;

        Transform visTransform = targetAnimator.transform;
        bool isGrounded = _airborneTimer < airborneDelay;
        bool isDashing = _playerMovement != null && _playerMovement.enabled && _playerMovement.IsDashing;

        float desiredYOffset = 0f;
        if (isGrounded && !isDashing)
        {
            // Find ground surface directly under the character
            float groundY = transform.position.y;
            Vector3 rayOrigin = transform.position + Vector3.up * 0.65f;
            RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 1.4f, ~0, QueryTriggerInteraction.Ignore);
            float bestGroundY = float.NegativeInfinity;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                if (hits[i].collider.transform.IsChildOf(transform) || hits[i].collider.transform == transform)
                    continue;
                if (hits[i].point.y > bestGroundY)
                    bestGroundY = hits[i].point.y;
            }
            if (bestGroundY > float.NegativeInfinity)
                groundY = bestGroundY;

            // Lowest point among feet/toes minus sole thickness (remove current offset to compute true target)
            float lowestBoneY = Mathf.Min(_leftFootBone.position.y, _rightFootBone.position.y);
            if (_leftToesBone != null) lowestBoneY = Mathf.Min(lowestBoneY, _leftToesBone.position.y);
            if (_rightToesBone != null) lowestBoneY = Mathf.Min(lowestBoneY, _rightToesBone.position.y);

            float unshiftedSoleY = (lowestBoneY - _currentVisualYOffset) - footSoleClearance;
            desiredYOffset = Mathf.Clamp(groundY - unshiftedSoleY, -0.18f, 0.06f);
        }

        float t = Time.deltaTime > 0f ? 1f - Mathf.Exp(-groundSnapSpeed * Time.deltaTime) : 1f;
        _currentVisualYOffset = Mathf.Lerp(_currentVisualYOffset, desiredYOffset, t);

        Vector3 lp = visTransform.localPosition;
        lp.y = _currentVisualYOffset;
        visTransform.localPosition = lp;
    }

    public void TriggerRandomIdleVariant(int forcedIndex = -1)
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null || idleVariantCount <= 0)
            return;

        int chosen;
        if (forcedIndex >= 0 && forcedIndex < idleVariantCount)
        {
            chosen = forcedIndex;
        }
        else if (idleVariantCount == 1)
        {
            chosen = 0;
        }
        else
        {
            chosen = Random.Range(0, idleVariantCount);
            if (chosen == _lastIdleVariant && Random.value < 0.7f)
                chosen = (chosen + 1) % idleVariantCount;
        }

        _lastIdleVariant = chosen;
        _idleElapsed = 0f;
        targetAnimator.SetInteger(IdleVariantIndexHash, chosen);
        targetAnimator.SetTrigger(IdleVariantTriggerHash);
    }

    private void UpdateIdleVariantTimer(float dt, bool isGrounded, bool isDashing, bool isDead, bool isWindup, bool isGuarding)
    {
        if (idleVariantCount <= 0 || idleVariantDelay <= 0f || _enemyAi != null || _hasRifleEquipped)
            return;

        bool isStandingIdle = _smoothedSpeed < 0.08f && isGrounded && !isDashing && !isDead && !isWindup && !isGuarding;
        if (!isStandingIdle)
        {
            _idleElapsed = 0f;
            return;
        }

        // Only accumulate while in base Idle / Locomotion state (not while an idle variant or attack is already playing)
        AnimatorStateInfo stateInfo = targetAnimator.GetCurrentAnimatorStateInfo(0);
        if ((!stateInfo.IsName("Idle") && !stateInfo.IsName("Locomotion") && !stateInfo.IsName("Rifle_Locomotion"))
            || targetAnimator.IsInTransition(0))
        {
            _idleElapsed = 0f;
            return;
        }

        _idleElapsed += dt;
        if (_idleElapsed >= idleVariantDelay)
        {
            TriggerRandomIdleVariant();
        }
    }

    public void TriggerMeleeAttack(int zeroBasedIndex)
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        int clamped = Mathf.Clamp(zeroBasedIndex, 0, 2);
        _idleElapsed = 0f;
        targetAnimator.SetInteger(AttackIndexHash, clamped);
        targetAnimator.ResetTrigger(RangedShotTriggerHash);
        targetAnimator.ResetTrigger(IdleVariantTriggerHash);
        targetAnimator.SetTrigger(AttackTriggerHash);
    }

    public void TriggerRangedShot()
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        _idleElapsed = 0f;
        targetAnimator.ResetTrigger(AttackTriggerHash);
        targetAnimator.ResetTrigger(IdleVariantTriggerHash);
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

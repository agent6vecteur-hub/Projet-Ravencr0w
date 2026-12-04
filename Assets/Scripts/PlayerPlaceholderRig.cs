using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// 19-joint biomechanical procedural humanoid animation rig for Glitchborn.
/// Drives Hips, Spine, Chest, Neck, Head, 2-bone arms + wrists, and 2-bone legs + ankles
/// with asymmetric human gait (heel-strike shock absorption, toe-off plantarflexion,
/// pelvic drop & counter-rotation, spine/chest phase lag), weight-shifting idle breathing,
/// acceleration inertia, kinetic-chain martial arts combos, dash lunge, and multi-stage death collapse.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInput))]
public class PlayerPlaceholderRig : MonoBehaviour
{
    [Header("Core Pivots")]
    [SerializeField] private Transform hipsPivot;
    [SerializeField] private Transform torsoPivot;
    [SerializeField] private Transform headPivot;

    [Header("Arm Pivots (2-Bone)")]
    [SerializeField] private Transform leftShoulderPivot;
    [SerializeField] private Transform leftElbowPivot;
    [SerializeField] private Transform rightShoulderPivot;
    [SerializeField] private Transform rightElbowPivot;
    [SerializeField] private Transform energyBladePivot;

    [Header("Leg Pivots (2-Bone)")]
    [SerializeField] private Transform leftHipPivot;
    [SerializeField] private Transform leftKneePivot;
    [SerializeField] private Transform rightHipPivot;
    [SerializeField] private Transform rightKneePivot;

    [Header("Locomotion Tuning")]
    [SerializeField] private float walkCycleFrequency = 7.4f;
    [SerializeField] private float sprintCycleFrequency = 11.8f;
    [SerializeField] private float maxThighSwingAngle = 42f;
    [SerializeField] private float maxKneeBendAngle = 74f;
    [SerializeField] private float maxArmSwingAngle = 36f;
    [SerializeField] private float walkLeanAngle = 6f;
    [SerializeField] private float sprintLeanAngle = 17f;
    [SerializeField] private float dashLeanAngle = 36f;
    [SerializeField] private float maxTurnBankAngle = 13f;
    [SerializeField] private float idleBobAmplitude = 0.018f;
    [SerializeField] private float strideBobAmplitude = 0.058f;
    [SerializeField] private float strideHipSway = 0.032f;
    [SerializeField] private float blendSpeed = 14f;

    // Deeper articulated joints auto-discovered from hierarchy
    private Transform _chestPivot;
    private Transform _neckPivot;
    private Transform _leftHandPivot;
    private Transform _rightHandPivot;
    private Transform _leftFootPivot;
    private Transform _rightFootPivot;

    private CharacterController _controller;
    private NavMeshAgent _navAgent;
    private PlayerInput _playerInput;
    private PlayerMovement _movement;
    private PlayerHealth _health;
    private TargetLockOn _lockOn;

    private InputAction _moveAction;
    private InputAction _sprintAction;

    private Vector3 _hipsBaseLocalPos;
    private float _stridePhase;
    private float _smoothedSpeed;
    private Vector2 _smoothedLocalVel;
    private Vector2 _prevLocalVel;
    private Vector2 _smoothedAccel;
    private float _smoothedBank;
    private float _prevYaw;
    private float _idleNoiseSeed;

    // Jump & Landing spring
    private bool _wasGrounded = true;
    private float _landingCompress;
    private float _landingCompressVel;
    private float _airbornePeakFallSpeed;

    // Dash recovery inertia
    private bool _wasDashing;
    private float _dashRecoverTimer;

    // Combat attack state
    private float _attackTimer;
    private float _attackDuration = 0.30f;
    private int _activeAttackCombo;
    private bool _isAttacking;
    private bool _isRangedShot;
    private float _rangedAimEndTime = -10f;

    // Hit-stagger flinch
    private float _hitFlinch;

    // Death collapse progress
    private float _deathTimer;

    // Energy blade smooth scale + live ribbon trail
    private float _bladeLength = 0.2f;
    private TrailRenderer _bladeTrail;
    private Material _bladeTrailMat;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        _navAgent = GetComponent<NavMeshAgent>();
        _playerInput = GetComponent<PlayerInput>();
        _movement = GetComponent<PlayerMovement>();
        _health = GetComponent<PlayerHealth>();
        _lockOn = GetComponent<TargetLockOn>();

        if (_playerInput != null && _playerInput.actions != null)
        {
            _moveAction = _playerInput.actions.FindAction("Move");
            _sprintAction = _playerInput.actions.FindAction("Sprint");
        }

        if (hipsPivot != null)
            _hipsBaseLocalPos = hipsPivot.localPosition;

        DiscoverExtendedJoints();
        SetupBladeTrail();

        _prevYaw = transform.eulerAngles.y;
        _idleNoiseSeed = Random.Range(0f, 100f);
    }

    private void OnDestroy()
    {
        if (_bladeTrailMat != null)
            Destroy(_bladeTrailMat);
    }

    private void DiscoverExtendedJoints()
    {
        if (torsoPivot != null)
            _chestPivot = torsoPivot.Find("Chest");

        if (_chestPivot != null)
            _neckPivot = _chestPivot.Find("Neck");
        else if (headPivot != null && headPivot.parent != torsoPivot)
            _neckPivot = headPivot.parent;

        if (leftElbowPivot != null)
            _leftHandPivot = leftElbowPivot.Find("LeftHand");
        if (rightElbowPivot != null)
            _rightHandPivot = rightElbowPivot.Find("RightHand");

        if (leftKneePivot != null)
            _leftFootPivot = leftKneePivot.Find("LeftFoot");
        if (rightKneePivot != null)
            _rightFootPivot = rightKneePivot.Find("RightFoot");
    }

    private void SetupBladeTrail()
    {
        if (energyBladePivot == null) return;

        Transform tip = energyBladePivot.Find("BladeTrailTip");
        if (tip == null)
        {
            var tipGo = new GameObject("BladeTrailTip");
            tipGo.transform.SetParent(energyBladePivot, false);
            tipGo.transform.localPosition = new Vector3(0f, 0f, 0.45f);
            tip = tipGo.transform;
        }

        _bladeTrail = tip.GetComponent<TrailRenderer>();
        if (_bladeTrail == null)
            _bladeTrail = tip.gameObject.AddComponent<TrailRenderer>();

        _bladeTrail.time = 0.14f;
        _bladeTrail.minVertexDistance = 0.04f;
        _bladeTrail.startWidth = 0.28f;
        _bladeTrail.endWidth = 0.01f;
        _bladeTrail.numCornerVertices = 4;
        _bladeTrail.numCapVertices = 2;
        _bladeTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _bladeTrail.receiveShadows = false;
        _bladeTrail.emitting = false;

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        _bladeTrailMat = new Material(sh);
        Color c = new Color(0.18f, 0.92f, 1.0f, 0.72f);
        if (_bladeTrailMat.HasProperty("_BaseColor")) _bladeTrailMat.SetColor("_BaseColor", c);
        if (_bladeTrailMat.HasProperty("_Color")) _bladeTrailMat.SetColor("_Color", c);
        if (_bladeTrailMat.HasProperty("_Surface")) _bladeTrailMat.SetFloat("_Surface", 1f);
        if (_bladeTrailMat.HasProperty("_SrcBlend")) _bladeTrailMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (_bladeTrailMat.HasProperty("_DstBlend")) _bladeTrailMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (_bladeTrailMat.HasProperty("_Cull")) _bladeTrailMat.SetFloat("_Cull", 0f);
        if (_bladeTrailMat.HasProperty("_ZWrite")) _bladeTrailMat.SetFloat("_ZWrite", 0f);
        _bladeTrailMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        _bladeTrailMat.SetOverrideTag("RenderType", "Transparent");
        _bladeTrailMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        _bladeTrail.sharedMaterial = _bladeTrailMat;

        var grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.85f, 0.98f, 1f), 0f),
                new GradientColorKey(new Color(0.14f, 0.86f, 1f), 0.35f),
                new GradientColorKey(new Color(0.06f, 0.35f, 0.95f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.55f, 0.45f),
                new GradientAlphaKey(0f, 1f)
            });
        _bladeTrail.colorGradient = grad;
    }

    private void RefreshInputBindings()
    {
        if (_playerInput != null && _playerInput.actions != null)
        {
            _moveAction = _playerInput.actions.FindAction("Move");
            _sprintAction = _playerInput.actions.FindAction("Sprint");
        }
    }

    private void OnEnable()
    {
        if (_health != null)
            _health.OnDamaged += HandleDamaged;
    }

    private void OnDisable()
    {
        if (_health != null)
            _health.OnDamaged -= HandleDamaged;
    }

    public void TriggerAttackPose(int comboIndex)
    {
        _isRangedShot = false;
        _activeAttackCombo = comboIndex;
        _attackDuration = comboIndex >= 2 ? 0.40f : 0.30f;
        _attackTimer = 0f;
        _isAttacking = true;
    }

    public void TriggerRangedShotPose()
    {
        _isRangedShot = true;
        _attackDuration = 0.24f;
        _attackTimer = 0f;
        _isAttacking = true;
        _rangedAimEndTime = Time.time + 0.75f;
    }

    private void HandleDamaged(float amount)
    {
        _hitFlinch = Mathf.Clamp01(_hitFlinch + 0.9f);
    }

    private void LateUpdate()
    {
        if (hipsPivot == null) return;

        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        // 1. Death collapse pose
        if (_health != null && _health.IsDead)
        {
            ApplyDeathPose(dt);
            UpdateEnergyBlade(0.04f, false, dt);
            return;
        }
        _deathTimer = 0f;

        // 2. Sample locomotion, acceleration, and turn telemetry
        bool isPlayerControlled = _controller != null && _controller.enabled;
        if (isPlayerControlled && (_moveAction == null || !_moveAction.enabled))
            RefreshInputBindings();

        Vector2 moveInput = (isPlayerControlled && _moveAction != null) ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
        bool isSprinting = isPlayerControlled && _sprintAction != null && _sprintAction.IsPressed() && moveInput.sqrMagnitude > 0.01f;
        bool isDashing = isPlayerControlled && _movement != null && _movement.IsDashing;
        bool isGrounded = isPlayerControlled ? _controller.isGrounded : true;
        bool isLockedOn = (isPlayerControlled && _lockOn != null && _lockOn.IsLockedOn) || Time.time < _rangedAimEndTime;

        if (_wasDashing && !isDashing)
            _dashRecoverTimer = 0.16f;
        _wasDashing = isDashing;
        if (_dashRecoverTimer > 0f)
            _dashRecoverTimer = Mathf.Max(0f, _dashRecoverTimer - dt);

        Vector3 worldVel = isPlayerControlled
            ? _controller.velocity
            : (_navAgent != null && _navAgent.enabled ? _navAgent.velocity : Vector3.zero);
        if (!isPlayerControlled && worldVel.magnitude > 6.5f)
            isSprinting = true;

        Vector3 localVel = transform.InverseTransformDirection(worldVel);
        Vector2 horizLocal = new Vector2(localVel.x, localVel.z);
        float horizSpeed = horizLocal.magnitude;

        Vector2 rawAccel = (horizLocal - _prevLocalVel) / dt;
        _prevLocalVel = horizLocal;
        _smoothedAccel = Vector2.Lerp(_smoothedAccel, Vector2.ClampMagnitude(rawAccel, 18f), 7f * dt);

        _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, Mathf.Clamp01(horizSpeed / 10f), blendSpeed * dt);
        _smoothedLocalVel = Vector2.Lerp(_smoothedLocalVel, horizLocal / 6f, blendSpeed * dt);

        // Turn banking from yaw angular velocity
        float currentYaw = transform.eulerAngles.y;
        float yawRate = Mathf.DeltaAngle(_prevYaw, currentYaw) / dt;
        _prevYaw = currentYaw;
        float targetBank = Mathf.Clamp(-yawRate * 0.055f * _smoothedSpeed, -maxTurnBankAngle, maxTurnBankAngle);
        _smoothedBank = Mathf.Lerp(_smoothedBank, targetBank, 9f * dt);

        // Landing shock absorption spring
        if (!isGrounded)
        {
            _airbornePeakFallSpeed = Mathf.Max(_airbornePeakFallSpeed, -worldVel.y);
        }
        else if (!_wasGrounded)
        {
            float impact = Mathf.Clamp01(_airbornePeakFallSpeed / 14f);
            _landingCompress = Mathf.Max(_landingCompress, 0.14f + impact * 0.25f);
            _airbornePeakFallSpeed = 0f;
        }
        _wasGrounded = isGrounded;

        float springForce = -_landingCompress * 90f - _landingCompressVel * 13f;
        _landingCompressVel += springForce * dt;
        _landingCompress = Mathf.Max(0f, _landingCompress + _landingCompressVel * dt);

        _hitFlinch = Mathf.Max(0f, _hitFlinch - dt * 4.0f);

        if (_isAttacking)
        {
            _attackTimer += dt;
            if (_attackTimer >= _attackDuration)
                _isAttacking = false;
        }

        // 3. Base human pose registers (19 joints)
        Vector3 hipsOffset = Vector3.zero;
        Vector3 hipsEuler = Vector3.zero;
        Vector3 spineEuler = Vector3.zero;
        Vector3 chestEuler = Vector3.zero;
        Vector3 leftHipEuler = Vector3.zero;
        Vector3 leftKneeEuler = new Vector3(7f, 0f, 0f);
        Vector3 leftFootEuler = Vector3.zero;
        Vector3 rightHipEuler = Vector3.zero;
        Vector3 rightKneeEuler = new Vector3(7f, 0f, 0f);
        Vector3 rightFootEuler = Vector3.zero;
        Vector3 leftShoulderEuler = new Vector3(0f, 0f, -6f);
        Vector3 leftElbowEuler = new Vector3(-18f, 0f, 0f);
        Vector3 leftHandEuler = new Vector3(-6f, 0f, 8f);
        Vector3 rightShoulderEuler = new Vector3(0f, 0f, 6f);
        Vector3 rightElbowEuler = new Vector3(-18f, 0f, 0f);
        Vector3 rightHandEuler = new Vector3(-6f, 0f, -8f);

        if (isDashing)
        {
            // Explosive low phantom sprint-lunge with trailing pointed toe
            hipsOffset = new Vector3(0f, -0.22f, 0.08f);
            hipsEuler = new Vector3(12f, -10f, _smoothedBank * 0.4f);
            spineEuler = new Vector3(dashLeanAngle * 0.55f, 8f, _smoothedBank * 0.3f);
            chestEuler = new Vector3(dashLeanAngle * 0.45f, 10f, 0f);

            leftHipEuler = new Vector3(-56f, 0f, -5f);
            leftKneeEuler = new Vector3(78f, 0f, 0f);
            leftFootEuler = new Vector3(18f, 0f, 0f);

            rightHipEuler = new Vector3(46f, 0f, 4f);
            rightKneeEuler = new Vector3(26f, 0f, 0f);
            rightFootEuler = new Vector3(38f, 0f, 0f);

            leftShoulderEuler = new Vector3(54f, -12f, -18f);
            leftElbowEuler = new Vector3(-38f, 0f, 0f);
            leftHandEuler = new Vector3(16f, 0f, 10f);

            rightShoulderEuler = new Vector3(64f, 10f, 20f);
            rightElbowEuler = new Vector3(-28f, 0f, 0f);
            rightHandEuler = new Vector3(22f, 0f, -10f);
        }
        else if (!isGrounded)
        {
            float airFactor = Mathf.Clamp(worldVel.y / 9f, -1f, 1f);
            float rise01 = (airFactor + 1f) * 0.5f;
            hipsOffset = new Vector3(0f, 0.04f * airFactor, 0f);
            hipsEuler = new Vector3(Mathf.Lerp(6f, -8f, rise01), 0f, 0f);
            spineEuler = new Vector3(Mathf.Lerp(10f, 2f, rise01), 0f, _smoothedBank * 0.25f);
            chestEuler = new Vector3(Mathf.Lerp(8f, -4f, rise01), 0f, _smoothedBank * 0.25f);

            // Lead knee tucks on ascent; feet point downward on apex, prepare to absorb on fall
            leftHipEuler = new Vector3(Mathf.Lerp(-16f, -56f, rise01), 0f, -5f);
            leftKneeEuler = new Vector3(Mathf.Lerp(28f, 92f, rise01), 0f, 0f);
            leftFootEuler = new Vector3(Mathf.Lerp(-10f, 28f, rise01), 0f, 0f);

            rightHipEuler = new Vector3(Mathf.Lerp(14f, -16f, rise01), 0f, 5f);
            rightKneeEuler = new Vector3(Mathf.Lerp(20f, 48f, rise01), 0f, 0f);
            rightFootEuler = new Vector3(Mathf.Lerp(-8f, 34f, rise01), 0f, 0f);

            leftShoulderEuler = new Vector3(-32f - airFactor * 34f, 8f, -26f);
            leftElbowEuler = new Vector3(-52f, 0f, 0f);
            leftHandEuler = new Vector3(8f, 0f, 12f);

            rightShoulderEuler = new Vector3(-24f - airFactor * 28f, -8f, 26f);
            rightElbowEuler = new Vector3(-44f, 0f, 0f);
            rightHandEuler = new Vector3(8f, 0f, -12f);
        }
        else if (_smoothedSpeed > 0.035f)
        {
            float forwardAmt = Mathf.Clamp(_smoothedLocalVel.y, -1.5f, 1.5f);
            float strafeAmt = Mathf.Clamp(_smoothedLocalVel.x, -1.5f, 1.5f);
            float directionSign = forwardAmt < -0.15f ? -1f : 1f;

            float sprintBlend = isSprinting ? 1f : Mathf.InverseLerp(0.55f, 0.95f, _smoothedSpeed);
            float freq = Mathf.Lerp(walkCycleFrequency, sprintCycleFrequency, sprintBlend);
            _stridePhase += dt * freq * Mathf.Lerp(0.62f, 1.12f, _smoothedSpeed) * directionSign;

            float amp = Mathf.Clamp01(_smoothedSpeed * 1.25f);
            float forwardWeight = Mathf.Clamp01(Mathf.Abs(forwardAmt) + 0.32f);
            float strafeWeight = Mathf.Clamp(strafeAmt, -1f, 1f);

            // Evaluate realistic asymmetric human leg cycles (180 degrees out of phase)
            EvaluateHumanLeg(_stridePhase, amp * forwardWeight, sprintBlend, out float lThigh, out float lKnee, out float lAnkle);
            EvaluateHumanLeg(_stridePhase + Mathf.PI, amp * forwardWeight, sprintBlend, out float rThigh, out float rKnee, out float rAnkle);

            float sinL = Mathf.Sin(_stridePhase);
            float sinLag = Mathf.Sin(_stridePhase - 0.28f); // upper chest lags slightly behind pelvis

            // Lateral abduction & toe-out for natural combat strafing
            float strafeStepL = sinL * 16f * Mathf.Abs(strafeWeight);
            float strafeStepR = -sinL * 16f * Mathf.Abs(strafeWeight);

            leftHipEuler = new Vector3(lThigh, -3f, -2.5f - strafeStepL);
            leftKneeEuler = new Vector3(lKnee, 0f, 0f);
            leftFootEuler = new Vector3(lAnkle, 0f, strafeStepL * 0.35f);

            rightHipEuler = new Vector3(rThigh, 3f, 2.5f + strafeStepR);
            rightKneeEuler = new Vector3(rKnee, 0f, 0f);
            rightFootEuler = new Vector3(rAnkle, 0f, -strafeStepR * 0.35f);

            // Double-frequency vertical gait bounce (lowest at heel-strike impact, highest at mid-stance)
            float doubleBounce = -Mathf.Cos(_stridePhase * 2f) * 0.5f + 0.5f;
            float bob = doubleBounce * Mathf.Lerp(strideBobAmplitude * 0.65f, strideBobAmplitude * 1.25f, sprintBlend) * amp;
            float sway = sinL * strideHipSway * amp;
            float crouchDrop = Mathf.Lerp(0.025f, 0.085f, sprintBlend) * amp;

            hipsOffset = new Vector3(sway, bob - crouchDrop, 0f);
            // Pelvis twists with forward leg & drops slightly on swinging leg (Trendelenburg)
            hipsEuler = new Vector3(
                Mathf.Lerp(2f, 6f, sprintBlend) * amp,
                -sinL * Mathf.Lerp(7f, 11f, sprintBlend) * amp,
                sinL * Mathf.Lerp(4.2f, 6.2f, sprintBlend) * amp);

            // Segmented Spine + Chest counter-rotation with acceleration pitch inertia
            float accelPitch = Mathf.Clamp(_smoothedAccel.y * 0.65f, -7f, 9f);
            float baseLean = isSprinting
                ? sprintLeanAngle
                : (forwardAmt < -0.2f ? -5f * amp : walkLeanAngle * amp);
            float totalPitch = baseLean + accelPitch;
            float totalBank = _smoothedBank - strafeWeight * 7f - Mathf.Clamp(_smoothedAccel.x * 0.45f, -6f, 6f);

            spineEuler = new Vector3(
                totalPitch * 0.48f,
                sinL * Mathf.Lerp(5.5f, 8.5f, sprintBlend) * amp,
                totalBank * 0.45f - hipsEuler.z * 0.5f);
            chestEuler = new Vector3(
                totalPitch * 0.52f + Mathf.Sin(_stridePhase * 2f) * 1.8f * amp,
                sinLag * Mathf.Lerp(7.5f, 12.5f, sprintBlend) * amp,
                totalBank * 0.55f - hipsEuler.z * 0.35f);

            // Natural human arm swing with cross-body arc & wrist follow-through
            if (isLockedOn)
            {
                leftShoulderEuler = new Vector3(-36f + sinL * 12f * amp, 18f, -14f);
                leftElbowEuler = new Vector3(-72f + sinL * 8f * amp, 0f, 0f);
                leftHandEuler = new Vector3(-8f, 6f, 12f);

                rightShoulderEuler = new Vector3(-24f - sinL * 12f * amp, -12f, 16f);
                rightElbowEuler = new Vector3(-58f - sinL * 8f * amp, 0f, 0f);
                rightHandEuler = new Vector3(-6f, -6f, -10f);
            }
            else
            {
                float armAmp = Mathf.Lerp(maxArmSwingAngle * 0.72f, maxArmSwingAngle * 1.32f, sprintBlend) * amp;
                float lArmSwing = sinLag * armAmp;
                float rArmSwing = -sinLag * armAmp;

                float baseElbow = Mathf.Lerp(24f, 86f, sprintBlend);
                float lElbow = -(baseElbow + Mathf.Max(0f, -sinLag) * Mathf.Lerp(18f, 26f, sprintBlend) * amp);
                float rElbow = -(baseElbow + Mathf.Max(0f, sinLag) * Mathf.Lerp(18f, 26f, sprintBlend) * amp);

                // Subtle inward cross-body rotation as arm swings forward
                float lCrossY = Mathf.Max(0f, -sinLag) * 14f * amp;
                float rCrossY = -Mathf.Max(0f, sinLag) * 14f * amp;

                leftShoulderEuler = new Vector3(lArmSwing, lCrossY, -7f - sprintBlend * 5f);
                leftElbowEuler = new Vector3(lElbow, 0f, 0f);
                leftHandEuler = new Vector3(-8f - sinL * 10f * amp, 0f, 10f);

                rightShoulderEuler = new Vector3(rArmSwing, rCrossY, 7f + sprintBlend * 5f);
                rightElbowEuler = new Vector3(rElbow, 0f, 0f);
                rightHandEuler = new Vector3(-8f + sinL * 10f * amp, 0f, -10f);
            }
        }
        else
        {
            // Alive human idle: dual-harmonic breathing + slow asymmetric hip weight-shift
            float t = Time.time;
            float breath = Mathf.Sin(t * 1.85f);
            float microBreath = Mathf.Sin(t * 3.7f + 0.6f) * 0.25f;
            float weightShift = Mathf.Sin(t * 0.55f + _idleNoiseSeed) * 0.65f + Mathf.Sin(t * 0.23f) * 0.35f;

            if (isLockedOn)
            {
                // Ready martial arts stance: knees bent, hips turned 3/4, balanced weight on balls of feet
                hipsOffset = new Vector3(weightShift * 0.014f, -0.075f + breath * idleBobAmplitude * 0.8f, 0f);
                hipsEuler = new Vector3(4f, -18f, weightShift * 1.8f);
                spineEuler = new Vector3(5f + breath * 1.2f, 8f, -weightShift * 1.0f);
                chestEuler = new Vector3(4f - breath * 1.6f, 12f, -weightShift * 0.8f);

                leftHipEuler = new Vector3(-20f, -6f, -6f);
                leftKneeEuler = new Vector3(32f, 0f, 0f);
                leftFootEuler = new Vector3(-12f, 4f, 0f);

                rightHipEuler = new Vector3(14f, 8f, 6f);
                rightKneeEuler = new Vector3(24f, 0f, 0f);
                rightFootEuler = new Vector3(10f, -4f, 0f);

                leftShoulderEuler = new Vector3(-44f + breath * 2.5f, 24f, -16f - breath * 1.2f);
                leftElbowEuler = new Vector3(-78f + microBreath * 4f, 0f, 0f);
                leftHandEuler = new Vector3(-10f, 12f, 14f);

                rightShoulderEuler = new Vector3(-28f - breath * 2.2f, -16f, 18f + breath * 1.2f);
                rightElbowEuler = new Vector3(-62f - microBreath * 4f, 0f, 0f);
                rightHandEuler = new Vector3(-12f, -10f, -12f);
            }
            else
            {
                // Relaxed natural standing contrapposto (weight softly shifting left/right, never ramrod stiff)
                float leftUnload = Mathf.Clamp01(weightShift);
                float rightUnload = Mathf.Clamp01(-weightShift);

                hipsOffset = new Vector3(weightShift * 0.032f, -0.015f + breath * idleBobAmplitude, 0f);
                hipsEuler = new Vector3(0f, -4f + weightShift * 4.5f, -weightShift * 3.5f);
                spineEuler = new Vector3(1.5f + breath * 1.0f, 2f - weightShift * 2.5f, weightShift * 2.2f);
                chestEuler = new Vector3(-1.5f - breath * 2.2f, 2f - weightShift * 2.0f, weightShift * 1.6f);

                // Unloaded leg softens slightly at hip/knee/ankle
                leftHipEuler = new Vector3(-3f - leftUnload * 8f, -5f, -2.5f - leftUnload * 2f);
                leftKneeEuler = new Vector3(6f + leftUnload * 14f, 0f, 0f);
                leftFootEuler = new Vector3(-3f - leftUnload * 6f, 3f, 0f);

                rightHipEuler = new Vector3(-3f - rightUnload * 8f, 5f, 2.5f + rightUnload * 2f);
                rightKneeEuler = new Vector3(6f + rightUnload * 14f, 0f, 0f);
                rightFootEuler = new Vector3(-3f - rightUnload * 6f, -3f, 0f);

                // Relaxed arms with subtle breathing rise and soft elbow/wrist drape
                leftShoulderEuler = new Vector3(3f + breath * 2.2f, 4f, -7.5f - breath * 1.8f);
                leftElbowEuler = new Vector3(-19f - microBreath * 3f, 0f, 0f);
                leftHandEuler = new Vector3(-8f, 6f, 10f);

                rightShoulderEuler = new Vector3(2f - breath * 1.8f, -4f, 7.5f + breath * 1.8f);
                rightElbowEuler = new Vector3(-21f + microBreath * 3f, 0f, 0f);
                rightHandEuler = new Vector3(-8f, -6f, -10f);
            }
        }

        // Post-dash forward recovery lean
        if (_dashRecoverTimer > 0f && !isDashing)
        {
            float rec = _dashRecoverTimer / 0.16f;
            spineEuler.x += rec * 12f;
            chestEuler.x += rec * 8f;
            hipsOffset.y -= rec * 0.05f;
        }

        // 4. Layer landing squash-and-stretch compression
        if (_landingCompress > 0.005f)
        {
            hipsOffset.y -= _landingCompress * 0.52f;
            spineEuler.x += _landingCompress * 18f;
            chestEuler.x += _landingCompress * 14f;
            leftHipEuler.x -= _landingCompress * 46f;
            leftKneeEuler.x += _landingCompress * 88f;
            leftFootEuler.x -= _landingCompress * 34f;
            rightHipEuler.x -= _landingCompress * 46f;
            rightKneeEuler.x += _landingCompress * 88f;
            rightFootEuler.x -= _landingCompress * 34f;
        }

        // 5. Layer kinetic-chain melee combo or ranged gun recoil
        float targetBladeLength = isLockedOn ? 0.95f : 0.20f;
        bool emitBladeTrail = false;

        if (_isAttacking)
        {
            if (_isRangedShot)
            {
                float t = Mathf.Clamp01(_attackTimer / Mathf.Max(0.01f, _attackDuration));
                float recoil = Mathf.Sin(t * Mathf.PI);
                spineEuler = new Vector3(-3f * recoil, -10f, 0f);
                chestEuler = new Vector3(-5f * recoil, -14f, 0f);
                rightShoulderEuler = new Vector3(-86f - recoil * 16f, -12f, 8f);
                rightElbowEuler = new Vector3(-16f - recoil * 24f, 0f, 0f);
                rightHandEuler = new Vector3(-18f * recoil, 0f, 0f);
                leftShoulderEuler = new Vector3(-56f, 34f, -12f);
                leftElbowEuler = new Vector3(-64f, 0f, 0f);
            }
            else
            {
                targetBladeLength = _activeAttackCombo >= 2 ? 1.60f : 1.30f;
                float tNorm = Mathf.Clamp01(_attackTimer / Mathf.Max(0.01f, _attackDuration));
                emitBladeTrail = tNorm >= 0.16f && tNorm <= 0.72f;

                ApplyMeleeComboOverlay(
                    ref hipsOffset,
                    ref hipsEuler,
                    ref spineEuler,
                    ref chestEuler,
                    ref leftShoulderEuler,
                    ref leftElbowEuler,
                    ref leftHandEuler,
                    ref rightShoulderEuler,
                    ref rightElbowEuler,
                    ref rightHandEuler,
                    ref leftHipEuler,
                    ref leftKneeEuler,
                    ref leftFootEuler,
                    ref rightHipEuler,
                    ref rightKneeEuler,
                    ref rightFootEuler);
            }
        }
        else if (Time.time < _rangedAimEndTime)
        {
            spineEuler.y = Mathf.Lerp(spineEuler.y, -8f, 0.65f);
            chestEuler.y = Mathf.Lerp(chestEuler.y, -12f, 0.65f);
            rightShoulderEuler = new Vector3(-84f, -10f, 6f);
            rightElbowEuler = new Vector3(-14f, 0f, 0f);
            rightHandEuler = new Vector3(-4f, 0f, 0f);
            leftShoulderEuler = new Vector3(-52f, 30f, -14f);
            leftElbowEuler = new Vector3(-62f, 0f, 0f);
        }

        // 6. Layer hit-stagger whip across spine, chest & arms
        if (_hitFlinch > 0.01f)
        {
            spineEuler.x -= _hitFlinch * 14f;
            chestEuler.x -= _hitFlinch * 18f;
            chestEuler.y += _hitFlinch * 16f;
            leftShoulderEuler.x -= _hitFlinch * 22f;
            leftShoulderEuler.z -= _hitFlinch * 14f;
            rightShoulderEuler.x -= _hitFlinch * 22f;
            rightShoulderEuler.z += _hitFlinch * 14f;
        }

        // 7. Apply transforms cleanly across all 19 joints
        float rotSpeed = _isAttacking ? blendSpeed * 1.9f : blendSpeed;
        hipsPivot.localPosition = Vector3.Lerp(hipsPivot.localPosition, _hipsBaseLocalPos + hipsOffset, rotSpeed * dt);
        BlendLocalEuler(hipsPivot, hipsEuler, rotSpeed, dt);
        BlendLocalEuler(torsoPivot, spineEuler, rotSpeed, dt);
        BlendLocalEuler(_chestPivot, chestEuler, rotSpeed * 0.92f, dt);

        BlendLocalEuler(leftShoulderPivot, leftShoulderEuler, rotSpeed, dt);
        BlendLocalEuler(leftElbowPivot, leftElbowEuler, rotSpeed, dt);
        BlendLocalEuler(_leftHandPivot, leftHandEuler, rotSpeed * 1.15f, dt);

        BlendLocalEuler(rightShoulderPivot, rightShoulderEuler, rotSpeed, dt);
        BlendLocalEuler(rightElbowPivot, rightElbowEuler, rotSpeed, dt);
        BlendLocalEuler(_rightHandPivot, rightHandEuler, rotSpeed * 1.25f, dt);

        BlendLocalEuler(leftHipPivot, leftHipEuler, rotSpeed, dt);
        BlendLocalEuler(leftKneePivot, leftKneeEuler, rotSpeed, dt);
        BlendLocalEuler(_leftFootPivot, leftFootEuler, rotSpeed * 1.2f, dt);

        BlendLocalEuler(rightHipPivot, rightHipEuler, rotSpeed, dt);
        BlendLocalEuler(rightKneePivot, rightKneeEuler, rotSpeed, dt);
        BlendLocalEuler(_rightFootPivot, rightFootEuler, rotSpeed * 1.2f, dt);

        UpdateNeckAndHeadLookAt(hipsEuler + spineEuler + chestEuler, dt);
        UpdateEnergyBlade(targetBladeLength, emitBladeTrail, dt);
    }

    /// <summary>
    /// Computes realistic human thigh, double-peak knee, and heel-strike/toe-off ankle angles
    /// for a given normalized gait phase.
    /// </summary>
    private void EvaluateHumanLeg(float phase, float amp, float sprintBlend, out float thighX, out float kneeX, out float ankleX)
    {
        float p = Mathf.Repeat(phase, Mathf.PI * 2f) / (Mathf.PI * 2f); // 0..1 cycle
        float maxSwing = Mathf.Lerp(maxThighSwingAngle * 0.72f, maxThighSwingAngle * 1.28f, sprintBlend);
        float maxSwingKnee = Mathf.Lerp(maxKneeBendAngle * 0.72f, maxKneeBendAngle * 1.22f, sprintBlend);

        // Thigh: forward swing reaches peak around p=0.05, drives backward through stance to p=0.55
        float sinVal = Mathf.Sin(phase);
        float cosVal = Mathf.Cos(phase);
        thighX = (-sinVal * maxSwing + 4f * sprintBlend) * amp;

        // Knee: double-peak human curve!
        // Peak 1 (stance shock absorption around p=0.10): subtle ~16 deg cushion
        // Peak 2 (swing clearance fold around p=0.68): deep ~55..90 deg athletic tuck
        float stanceCushion = Mathf.Exp(-Mathf.Pow((p - 0.12f) / 0.11f, 2f)) * Mathf.Lerp(14f, 24f, sprintBlend);
        float swingFold = Mathf.Exp(-Mathf.Pow((p - 0.68f) / 0.17f, 2f)) * maxSwingKnee;
        kneeX = 8f + (stanceCushion + swingFold) * amp;

        // Ankle: dorsiflex (toes up, negative X) preparing for heel strike near p=0.92..0.08,
        // plantarflex (push-off, positive X) strongly near toe-off p=0.48..0.60
        float toeOff = Mathf.Exp(-Mathf.Pow((p - 0.54f) / 0.13f, 2f)) * Mathf.Lerp(24f, 38f, sprintBlend);
        float heelPrep = Mathf.Exp(-Mathf.Pow((Mathf.Repeat(p + 0.06f, 1f) - 0.06f) / 0.12f, 2f)) * Mathf.Lerp(14f, 20f, sprintBlend);
        ankleX = (toeOff - heelPrep) * amp + cosVal * 3f * amp;
    }

    private void ApplyMeleeComboOverlay(
        ref Vector3 hipsOffset,
        ref Vector3 hipsEuler,
        ref Vector3 spineEuler,
        ref Vector3 chestEuler,
        ref Vector3 leftShoulder,
        ref Vector3 leftElbow,
        ref Vector3 leftHand,
        ref Vector3 rightShoulder,
        ref Vector3 rightElbow,
        ref Vector3 rightHand,
        ref Vector3 leftHip,
        ref Vector3 leftKnee,
        ref Vector3 leftFoot,
        ref Vector3 rightHip,
        ref Vector3 rightKnee,
        ref Vector3 rightFoot)
    {
        float t = Mathf.Clamp01(_attackTimer / Mathf.Max(0.01f, _attackDuration));

        // Kinetic chain staggered progress: hips lead -> chest -> arm/wrist whip
        float hipNorm = EvalStrikeCurve(Mathf.Clamp01(t * 1.15f));
        float chestNorm = EvalStrikeCurve(t);
        float wristNorm = EvalStrikeCurve(Mathf.Clamp01((t - 0.05f) / 0.95f));
        float weight = Mathf.Sin(t * Mathf.PI);

        if (_activeAttackCombo == 0)
        {
            // Combo 1: Athletic right diagonal forehand slash
            hipsOffset.y -= 0.09f * weight;
            hipsEuler.y = Mathf.Lerp(22f, -26f, hipNorm);
            spineEuler = new Vector3(10f * weight, Mathf.Lerp(16f, -22f, chestNorm), -4f * weight);
            chestEuler = new Vector3(8f * weight, Mathf.Lerp(24f, -32f, chestNorm), -5f * weight);

            rightShoulder = new Vector3(
                Mathf.Lerp(-118f, -14f, chestNorm),
                Mathf.Lerp(58f, -74f, chestNorm),
                Mathf.Lerp(46f, -18f, chestNorm));
            rightElbow = new Vector3(Mathf.Lerp(-78f, -14f, wristNorm), 0f, 0f);
            rightHand = new Vector3(Mathf.Lerp(-26f, 34f, wristNorm), 0f, Mathf.Lerp(12f, -18f, wristNorm));

            leftShoulder = new Vector3(24f * weight, -12f * weight, -30f * weight);
            leftElbow = new Vector3(-62f, 0f, 0f);
            leftHand = new Vector3(-10f, 0f, 14f);

            // Planted left front lunge + trailing right heel lift
            leftHip = new Vector3(-30f * weight, -8f, -6f);
            leftKnee = new Vector3(44f * weight, 0f, 0f);
            leftFoot = new Vector3(-14f * weight, 0f, 0f);
            rightHip = new Vector3(22f * weight, 6f, 5f);
            rightKnee = new Vector3(22f * weight, 0f, 0f);
            rightFoot = new Vector3(32f * weight, 0f, 0f);
        }
        else if (_activeAttackCombo == 1)
        {
            // Combo 2: Sweeping reverse backhand cross-slash
            hipsOffset.y -= 0.10f * weight;
            hipsEuler.y = Mathf.Lerp(-26f, 28f, hipNorm);
            spineEuler = new Vector3(11f * weight, Mathf.Lerp(-20f, 24f, chestNorm), 5f * weight);
            chestEuler = new Vector3(9f * weight, Mathf.Lerp(-30f, 36f, chestNorm), 6f * weight);

            rightShoulder = new Vector3(
                Mathf.Lerp(-38f, -96f, chestNorm),
                Mathf.Lerp(-76f, 70f, chestNorm),
                Mathf.Lerp(-12f, 58f, chestNorm));
            rightElbow = new Vector3(Mathf.Lerp(-86f, -12f, wristNorm), 0f, 0f);
            rightHand = new Vector3(Mathf.Lerp(28f, -32f, wristNorm), 0f, Mathf.Lerp(-16f, 20f, wristNorm));

            leftShoulder = new Vector3(-52f * weight, 26f * weight, -22f);
            leftElbow = new Vector3(-72f, 0f, 0f);

            rightHip = new Vector3(-32f * weight, 8f, 6f);
            rightKnee = new Vector3(46f * weight, 0f, 0f);
            rightFoot = new Vector3(-14f * weight, 0f, 0f);
            leftHip = new Vector3(20f * weight, -6f, -5f);
            leftKnee = new Vector3(20f * weight, 0f, 0f);
            leftFoot = new Vector3(30f * weight, 0f, 0f);
        }
        else
        {
            // Combo 3 Finisher: Coiled overhead surge -> explosive two-hand downward cleave
            hipsOffset.y += Mathf.Lerp(0.15f, -0.24f, chestNorm);
            hipsEuler = new Vector3(Mathf.Lerp(-10f, 18f, hipNorm), Mathf.Lerp(14f, -18f, hipNorm), 0f);
            spineEuler = new Vector3(Mathf.Lerp(-14f, 22f, chestNorm), Mathf.Lerp(8f, -10f, chestNorm), 0f);
            chestEuler = new Vector3(Mathf.Lerp(-16f, 24f, chestNorm), Mathf.Lerp(10f, -14f, chestNorm), 0f);

            float armX = Mathf.Lerp(-168f, 26f, chestNorm);
            rightShoulder = new Vector3(armX, -10f, 12f);
            rightElbow = new Vector3(Mathf.Lerp(-58f, -10f, wristNorm), 0f, 0f);
            rightHand = new Vector3(Mathf.Lerp(-36f, 44f, wristNorm), 0f, 0f);

            leftShoulder = new Vector3(armX * 0.92f, 18f, -12f);
            leftElbow = new Vector3(Mathf.Lerp(-66f, -20f, wristNorm), 0f, 0f);

            leftHip = new Vector3(Mathf.Lerp(-18f, -48f, chestNorm), -6f, -5f);
            leftKnee = new Vector3(Mathf.Lerp(24f, 72f, chestNorm), 0f, 0f);
            leftFoot = new Vector3(Mathf.Lerp(16f, -20f, chestNorm), 0f, 0f);
            rightHip = new Vector3(Mathf.Lerp(12f, 38f, chestNorm), 6f, 5f);
            rightKnee = new Vector3(Mathf.Lerp(18f, 34f, chestNorm), 0f, 0f);
            rightFoot = new Vector3(Mathf.Lerp(12f, 38f, chestNorm), 0f, 0f);
        }
    }

    private static float EvalStrikeCurve(float t)
    {
        float raw;
        if (t < 0.22f)
            raw = -Mathf.Sin((t / 0.22f) * Mathf.PI * 0.5f) * 0.42f;
        else if (t < 0.58f)
            raw = Mathf.SmoothStep(-0.42f, 1.0f, (t - 0.22f) / 0.36f);
        else
            raw = Mathf.Lerp(1.0f, 0.22f, (t - 0.58f) / 0.42f);
        return Mathf.Clamp01((raw + 0.42f) / 1.42f);
    }

    private void UpdateNeckAndHeadLookAt(Vector3 accumulatedTorsoEuler, float dt)
    {
        if (headPivot == null) return;

        // Subtle organic ambient head glance when idle and not locked on
        float glanceYaw = (Mathf.PerlinNoise(Time.time * 0.22f, _idleNoiseSeed) - 0.5f) * 16f * (1f - _smoothedSpeed);
        float glancePitch = (Mathf.PerlinNoise(_idleNoiseSeed, Time.time * 0.18f) - 0.5f) * 7f * (1f - _smoothedSpeed);

        Vector3 targetTotalEuler = new Vector3(
            -accumulatedTorsoEuler.x * 0.55f + glancePitch,
            -accumulatedTorsoEuler.y * 0.62f + glanceYaw,
            -accumulatedTorsoEuler.z * 0.55f);

        if (_lockOn != null && _lockOn.IsLockedOn)
        {
            Vector3 toTarget = _lockOn.GetTargetAimPoint() - headPivot.position;
            Transform refParent = _neckPivot != null ? _neckPivot.parent : headPivot.parent;
            if (toTarget.sqrMagnitude > 0.05f && refParent != null)
            {
                Vector3 localDir = refParent.InverseTransformDirection(toTarget.normalized);
                float yaw = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;
                float pitch = -Mathf.Asin(Mathf.Clamp(localDir.y, -1f, 1f)) * Mathf.Rad2Deg;
                targetTotalEuler = new Vector3(Mathf.Clamp(pitch, -26f, 26f), Mathf.Clamp(yaw, -56f, 56f), 0f);
            }
        }

        if (_hitFlinch > 0.01f)
            targetTotalEuler.x -= _hitFlinch * 22f;

        if (_neckPivot != null)
        {
            BlendLocalEuler(_neckPivot, targetTotalEuler * 0.42f, 11f, dt);
            BlendLocalEuler(headPivot, targetTotalEuler * 0.58f, 13f, dt);
        }
        else
        {
            BlendLocalEuler(headPivot, targetTotalEuler, 12f, dt);
        }
    }

    private void UpdateEnergyBlade(float targetLength, bool emitTrail, float dt)
    {
        if (energyBladePivot == null) return;
        _bladeLength = Mathf.Lerp(_bladeLength, targetLength, 18f * dt);
        energyBladePivot.localScale = new Vector3(0.055f, 0.055f, _bladeLength);
        energyBladePivot.localPosition = new Vector3(0f, -0.02f, _bladeLength * 0.5f + 0.08f);

        if (_bladeTrail != null)
        {
            _bladeTrail.emitting = emitTrail;
            _bladeTrail.startWidth = _activeAttackCombo >= 2 ? 0.42f : 0.26f;
        }
    }

    private void ApplyDeathPose(float dt)
    {
        _deathTimer += dt;
        float fallT = Mathf.Clamp01(_deathTimer / 0.58f);
        float easedFall = fallT * fallT * (3f - 2f * fallT);
        float speed = Mathf.Lerp(6.5f, 12f, easedFall);

        Vector3 lyingHipsPos = new Vector3(0f, 0.16f, -0.35f);
        hipsPivot.localPosition = Vector3.Lerp(hipsPivot.localPosition, lyingHipsPos, speed * dt);

        BlendLocalEuler(hipsPivot, new Vector3(-88f, 6f, 4f), speed, dt);
        BlendLocalEuler(torsoPivot, new Vector3(5f, -4f, -3f), speed, dt);
        BlendLocalEuler(_chestPivot, new Vector3(4f, -3f, -2f), speed, dt);
        BlendLocalEuler(_neckPivot, new Vector3(6f, 10f, -6f), speed, dt);
        BlendLocalEuler(headPivot, new Vector3(8f, 16f, -10f), speed, dt);

        BlendLocalEuler(leftHipPivot, new Vector3(-6f, 0f, -14f), speed, dt);
        BlendLocalEuler(leftKneePivot, new Vector3(18f, 0f, 0f), speed, dt);
        BlendLocalEuler(_leftFootPivot, new Vector3(24f, 0f, -8f), speed, dt);

        BlendLocalEuler(rightHipPivot, new Vector3(-14f, 0f, 10f), speed, dt);
        BlendLocalEuler(rightKneePivot, new Vector3(26f, 0f, 0f), speed, dt);
        BlendLocalEuler(_rightFootPivot, new Vector3(20f, 0f, 10f), speed, dt);

        BlendLocalEuler(leftShoulderPivot, new Vector3(12f, -15f, -52f), speed, dt);
        BlendLocalEuler(leftElbowPivot, new Vector3(-26f, 0f, 0f), speed, dt);
        BlendLocalEuler(_leftHandPivot, new Vector3(-12f, 0f, 16f), speed, dt);

        BlendLocalEuler(rightShoulderPivot, new Vector3(8f, 12f, 44f), speed, dt);
        BlendLocalEuler(rightElbowPivot, new Vector3(-34f, 0f, 0f), speed, dt);
        BlendLocalEuler(_rightHandPivot, new Vector3(-14f, 0f, -16f), speed, dt);
    }

    private static void BlendLocalEuler(Transform pivot, Vector3 targetEuler, float speed, float dt)
    {
        if (pivot == null) return;
        pivot.localRotation = Quaternion.Slerp(pivot.localRotation, Quaternion.Euler(targetEuler), speed * dt);
    }
}

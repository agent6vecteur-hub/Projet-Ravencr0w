using UnityEngine;
using UnityEngine.AI;

public enum EnemyAnimState
{
    Idle,
    Chase,
    Flank,
    Evade,
    AttackReady,
    Windup,
    Guard,
    Dead
}

/// <summary>
/// 19-joint articulated cyber-humanoid procedural animation rig for AdaptiveEnemyAI.
/// Drives biomechanical locomotion (double-peak knees, heel-strike/toe-off ankles, pelvic drop,
/// spine-chest phase lag), predatory idle breathing, agile strafing, coiled sword windup telegraphs,
/// alternating full-body melee slashes with live blade trail, forearm shield guard, hit flinch, and death collapse.
/// </summary>
public class EnemyHumanoidRig : MonoBehaviour
{
    [Header("Core Pivots")]
    [SerializeField] private Transform hipsPivot;
    [SerializeField] private Transform spinePivot;
    [SerializeField] private Transform chestPivot;
    [SerializeField] private Transform neckPivot;
    [SerializeField] private Transform headPivot;

    [Header("Arm Pivots")]
    [SerializeField] private Transform leftShoulderPivot;
    [SerializeField] private Transform leftElbowPivot;
    [SerializeField] private Transform leftHandPivot;
    [SerializeField] private Transform rightShoulderPivot;
    [SerializeField] private Transform rightElbowPivot;
    [SerializeField] private Transform rightHandPivot;
    [SerializeField] private Transform energyBladePivot;
    [SerializeField] private Transform shieldAnchor;

    [Header("Leg Pivots")]
    [SerializeField] private Transform leftHipPivot;
    [SerializeField] private Transform leftKneePivot;
    [SerializeField] private Transform leftFootPivot;
    [SerializeField] private Transform rightHipPivot;
    [SerializeField] private Transform rightKneePivot;
    [SerializeField] private Transform rightFootPivot;

    [Header("Style & Tuning")]
    [SerializeField] private Color bladeTrailColor = new Color(1f, 0.16f, 0.42f, 0.9f);
    [SerializeField] private float blendSpeed = 14f;

    public Transform ShieldAnchor => shieldAnchor != null ? shieldAnchor : leftElbowPivot;
    public Transform WeaponTip => _bladeTip != null ? _bladeTip : energyBladePivot;

    private NavMeshAgent _agent;
    private Vector3 _hipsBaseLocalPos;
    private EnemyAnimState _animState = EnemyAnimState.Idle;
    private Transform _lookTarget;
    private int _flankSign = 1;

    private float _stridePhase;
    private float _smoothedSpeed;
    private Vector2 _smoothedLocalVel;
    private float _smoothedBank;
    private float _prevYaw;
    private float _idleSeed;

    private float _windupElapsed;
    private float _windupDuration = 0.45f;
    private int _strikeVariant;
    private bool _isStriking;
    private float _strikeElapsed;
    private const float StrikeDuration = 0.30f;

    private float _hitFlinch;
    private bool _isDead;
    private float _deathTimer;

    private float _bladeLength = 0.35f;
    private Transform _bladeTip;
    private TrailRenderer _bladeTrail;
    private Material _bladeTrailMat;

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        if (hipsPivot != null)
            _hipsBaseLocalPos = hipsPivot.localPosition;

        _prevYaw = transform.eulerAngles.y;
        _idleSeed = Random.Range(0f, 100f);
        SetupBladeTrail();
    }

    private void OnDestroy()
    {
        if (_bladeTrailMat != null)
            Destroy(_bladeTrailMat);
    }

    private void SetupBladeTrail()
    {
        if (energyBladePivot == null) return;

        _bladeTip = energyBladePivot.Find("BladeTrailTip");
        if (_bladeTip == null)
        {
            var tipGo = new GameObject("BladeTrailTip");
            tipGo.transform.SetParent(energyBladePivot, false);
            tipGo.transform.localPosition = new Vector3(0f, 0f, 0.48f);
            _bladeTip = tipGo.transform;
        }

        _bladeTrail = _bladeTip.GetComponent<TrailRenderer>();
        if (_bladeTrail == null)
            _bladeTrail = _bladeTip.gameObject.AddComponent<TrailRenderer>();

        _bladeTrail.time = 0.16f;
        _bladeTrail.minVertexDistance = 0.04f;
        _bladeTrail.startWidth = 0.30f;
        _bladeTrail.endWidth = 0.01f;
        _bladeTrail.numCornerVertices = 4;
        _bladeTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _bladeTrail.receiveShadows = false;
        _bladeTrail.emitting = false;

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        _bladeTrailMat = new Material(sh);
        Color c = new Color(bladeTrailColor.r, bladeTrailColor.g, bladeTrailColor.b, 0.72f);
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
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(bladeTrailColor, 0.35f),
                new GradientColorKey(new Color(0.55f, 0.05f, 0.18f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.6f, 0.45f),
                new GradientAlphaKey(0f, 1f)
            });
        _bladeTrail.colorGradient = grad;
    }

    public void SetCombatState(EnemyAnimState state, int flankSign, Transform lookTarget)
    {
        if (_isDead) return;
        _animState = state;
        _flankSign = flankSign != 0 ? flankSign : 1;
        _lookTarget = lookTarget;
    }

    public void TriggerWindup(float duration, int strikeVariant)
    {
        if (_isDead) return;
        _animState = EnemyAnimState.Windup;
        _windupDuration = Mathf.Max(0.15f, duration);
        _windupElapsed = 0f;
        _strikeVariant = strikeVariant;
        _isStriking = false;
    }

    public void TriggerStrike(int strikeVariant)
    {
        if (_isDead) return;
        _strikeVariant = strikeVariant;
        _isStriking = true;
        _strikeElapsed = 0f;
    }

    public void TriggerHitFlinch()
    {
        if (_isDead) return;
        _hitFlinch = Mathf.Clamp01(_hitFlinch + 0.95f);
    }

    public void TriggerDeath()
    {
        _isDead = true;
        _animState = EnemyAnimState.Dead;
        _deathTimer = 0f;
        if (_bladeTrail != null) _bladeTrail.emitting = false;
    }

    private void LateUpdate()
    {
        if (hipsPivot == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        if (_isDead)
        {
            ApplyDeathCollapse(dt);
            UpdateBlade(0.05f, false, dt);
            return;
        }

        _hitFlinch = Mathf.Max(0f, _hitFlinch - dt * 4.2f);
        if (_animState == EnemyAnimState.Windup)
            _windupElapsed += dt;

        if (_isStriking)
        {
            _strikeElapsed += dt;
            if (_strikeElapsed >= StrikeDuration)
                _isStriking = false;
        }

        // Sample NavMeshAgent velocity
        Vector3 worldVel = (_agent != null && _agent.enabled) ? _agent.velocity : Vector3.zero;
        Vector3 localVel = transform.InverseTransformDirection(worldVel);
        Vector2 horizLocal = new Vector2(localVel.x, localVel.z);
        float speed = horizLocal.magnitude;

        _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, Mathf.Clamp01(speed / 6.2f), blendSpeed * dt);
        _smoothedLocalVel = Vector2.Lerp(_smoothedLocalVel, horizLocal / 4.5f, blendSpeed * dt);

        float currentYaw = transform.eulerAngles.y;
        float yawRate = Mathf.DeltaAngle(_prevYaw, currentYaw) / dt;
        _prevYaw = currentYaw;
        _smoothedBank = Mathf.Lerp(_smoothedBank, Mathf.Clamp(-yawRate * 0.05f * _smoothedSpeed, -14f, 14f), 9f * dt);

        // Pose registers
        Vector3 hipsOffset = Vector3.zero;
        Vector3 hipsEuler = Vector3.zero;
        Vector3 spineEuler = Vector3.zero;
        Vector3 chestEuler = Vector3.zero;
        Vector3 leftHipEuler = Vector3.zero;
        Vector3 leftKneeEuler = new Vector3(10f, 0f, 0f);
        Vector3 leftFootEuler = Vector3.zero;
        Vector3 rightHipEuler = Vector3.zero;
        Vector3 rightKneeEuler = new Vector3(10f, 0f, 0f);
        Vector3 rightFootEuler = Vector3.zero;
        Vector3 leftShoulderEuler = new Vector3(-28f, 18f, -14f);
        Vector3 leftElbowEuler = new Vector3(-68f, 0f, 0f);
        Vector3 leftHandEuler = new Vector3(-8f, 8f, 10f);
        Vector3 rightShoulderEuler = new Vector3(-16f, -12f, 18f);
        Vector3 rightElbowEuler = new Vector3(-52f, 0f, 0f);
        Vector3 rightHandEuler = new Vector3(-10f, -6f, -10f);

        float targetBladeLen = _animState == EnemyAnimState.Idle ? 0.32f : 1.05f;
        bool emitTrail = false;

        if (_animState == EnemyAnimState.Evade)
        {
            // Explosive athletic sidestep dash
            float side = _flankSign;
            hipsOffset = new Vector3(0f, -0.18f, -0.05f);
            hipsEuler = new Vector3(8f, -side * 16f, -side * 16f);
            spineEuler = new Vector3(12f, side * 12f, -side * 8f);
            chestEuler = new Vector3(10f, side * 14f, -side * 6f);

            leftHipEuler = new Vector3(-34f, 0f, -18f);
            leftKneeEuler = new Vector3(64f, 0f, 0f);
            leftFootEuler = new Vector3(16f, 0f, 0f);
            rightHipEuler = new Vector3(26f, 0f, 18f);
            rightKneeEuler = new Vector3(36f, 0f, 0f);
            rightFootEuler = new Vector3(28f, 0f, 0f);

            leftShoulderEuler = new Vector3(-42f, 24f, -26f);
            leftElbowEuler = new Vector3(-84f, 0f, 0f);
            rightShoulderEuler = new Vector3(32f, -20f, 28f);
            rightElbowEuler = new Vector3(-46f, 0f, 0f);
        }
        else if (_smoothedSpeed > 0.05f && _animState != EnemyAnimState.Guard && _animState != EnemyAnimState.Windup && !_isStriking)
        {
            // Full biomechanical predatory human run / combat strafe
            float sprintBlend = Mathf.InverseLerp(0.45f, 0.92f, _smoothedSpeed);
            float freq = Mathf.Lerp(7.2f, 11.4f, sprintBlend);
            float dirSign = _smoothedLocalVel.y < -0.2f ? -1f : 1f;
            _stridePhase += dt * freq * Mathf.Lerp(0.65f, 1.12f, _smoothedSpeed) * dirSign;

            float amp = Mathf.Clamp01(_smoothedSpeed * 1.25f);
            float strafeAmt = Mathf.Clamp(_smoothedLocalVel.x, -1.2f, 1.2f);

            EvaluateHumanLeg(_stridePhase, amp, sprintBlend, out float lThigh, out float lKnee, out float lAnkle);
            EvaluateHumanLeg(_stridePhase + Mathf.PI, amp, sprintBlend, out float rThigh, out float rKnee, out float rAnkle);

            float sinL = Mathf.Sin(_stridePhase);
            float sinLag = Mathf.Sin(_stridePhase - 0.28f);
            float strafeStep = sinL * 15f * Mathf.Abs(strafeAmt);

            leftHipEuler = new Vector3(lThigh, -3f, -3f - strafeStep);
            leftKneeEuler = new Vector3(lKnee, 0f, 0f);
            leftFootEuler = new Vector3(lAnkle, 0f, strafeStep * 0.3f);

            rightHipEuler = new Vector3(rThigh, 3f, 3f + strafeStep);
            rightKneeEuler = new Vector3(rKnee, 0f, 0f);
            rightFootEuler = new Vector3(rAnkle, 0f, -strafeStep * 0.3f);

            float doubleBounce = -Mathf.Cos(_stridePhase * 2f) * 0.5f + 0.5f;
            hipsOffset = new Vector3(sinL * 0.030f * amp, doubleBounce * 0.056f * amp - 0.065f * amp, 0f);
            hipsEuler = new Vector3(4f * amp, -sinL * 9f * amp, sinL * 4.8f * amp);

            float fwdLean = Mathf.Lerp(9f, 20f, sprintBlend) * amp;
            float bank = _smoothedBank - strafeAmt * 8f;
            spineEuler = new Vector3(fwdLean * 0.5f, sinL * 7f * amp, bank * 0.45f - hipsEuler.z * 0.4f);
            chestEuler = new Vector3(fwdLean * 0.5f, sinLag * 10f * amp, bank * 0.55f - hipsEuler.z * 0.3f);

            // Predatory weapon-ready run: left arm pumps/guards forward, right blade arm trails low & menacing
            leftShoulderEuler = new Vector3(-28f + sinLag * 26f * amp, 18f, -12f);
            leftElbowEuler = new Vector3(-68f - Mathf.Max(0f, -sinLag) * 18f * amp, 0f, 0f);
            rightShoulderEuler = new Vector3(14f - sinLag * 20f * amp, -16f, 22f);
            rightElbowEuler = new Vector3(-42f - Mathf.Max(0f, sinLag) * 14f * amp, 0f, 0f);
            rightHandEuler = new Vector3(18f, 0f, -10f);
        }
        else
        {
            // Combat ready / predatory idle with weight shift & breathing
            float t = Time.time;
            float breath = Mathf.Sin(t * 2.1f + _idleSeed);
            float shift = Mathf.Sin(t * 0.65f + _idleSeed) * 0.6f;

            bool engaged = _animState != EnemyAnimState.Idle;
            hipsOffset = new Vector3(shift * 0.022f, (engaged ? -0.09f : -0.02f) + breath * 0.018f, 0f);
            hipsEuler = new Vector3(engaged ? 5f : 0f, engaged ? -20f : -6f + shift * 5f, -shift * 2.8f);
            spineEuler = new Vector3((engaged ? 7f : 2f) + breath * 1.2f, engaged ? 10f : 3f, shift * 1.8f);
            chestEuler = new Vector3((engaged ? 6f : -1f) - breath * 2.0f, engaged ? 14f : 3f, shift * 1.2f);

            leftHipEuler = new Vector3(engaged ? -22f : -6f, -6f, -6f);
            leftKneeEuler = new Vector3(engaged ? 36f : 12f, 0f, 0f);
            leftFootEuler = new Vector3(engaged ? -14f : -6f, 4f, 0f);

            rightHipEuler = new Vector3(engaged ? 16f : -2f, 8f, 6f);
            rightKneeEuler = new Vector3(engaged ? 28f : 10f, 0f, 0f);
            rightFootEuler = new Vector3(engaged ? 12f : -4f, -4f, 0f);

            leftShoulderEuler = new Vector3((engaged ? -46f : -12f) + breath * 2.5f, engaged ? 26f : 8f, -15f);
            leftElbowEuler = new Vector3(engaged ? -82f : -28f, 0f, 0f);
            rightShoulderEuler = new Vector3((engaged ? -14f : 4f) - breath * 2.0f, engaged ? -18f : -6f, engaged ? 24f : 10f);
            rightElbowEuler = new Vector3(engaged ? -56f : -24f, 0f, 0f);
            rightHandEuler = new Vector3(engaged ? 12f : -6f, -8f, -10f);
        }

        // Overlay: Guard stance (braced knees + left forearm shield held squarely across torso)
        if (_animState == EnemyAnimState.Guard && !_isStriking)
        {
            hipsOffset = new Vector3(0f, -0.16f, -0.06f);
            hipsEuler = new Vector3(8f, 22f, 0f);
            spineEuler = new Vector3(6f, -10f, 0f);
            chestEuler = new Vector3(4f, -16f, 0f);

            leftHipEuler = new Vector3(-32f, -8f, -8f);
            leftKneeEuler = new Vector3(54f, 0f, 0f);
            leftFootEuler = new Vector3(-18f, 0f, 0f);
            rightHipEuler = new Vector3(22f, 10f, 8f);
            rightKneeEuler = new Vector3(36f, 0f, 0f);
            rightFootEuler = new Vector3(18f, 0f, 0f);

            // Left shield arm raised across chest defensively
            leftShoulderEuler = new Vector3(-68f, 54f, -18f);
            leftElbowEuler = new Vector3(-92f, 0f, 0f);
            leftHandEuler = new Vector3(0f, 20f, 24f);

            // Right sword arm cocked back for counter
            rightShoulderEuler = new Vector3(28f, -24f, 28f);
            rightElbowEuler = new Vector3(-76f, 0f, 0f);
        }
        // Overlay: Coiled telegraph windup
        else if (_animState == EnemyAnimState.Windup)
        {
            float wt = Mathf.Clamp01(_windupElapsed / _windupDuration);
            float coil = 1f - (1f - wt) * (1f - wt);
            targetBladeLen = Mathf.Lerp(1.05f, 1.55f, coil);

            hipsOffset = new Vector3(0f, -0.14f * coil, -0.10f * coil);
            if (_strikeVariant == 0)
            {
                // High right-shoulder pullback coil
                hipsEuler = new Vector3(6f, 34f * coil, 0f);
                spineEuler = new Vector3(-6f * coil, 20f * coil, -5f * coil);
                chestEuler = new Vector3(-8f * coil, 28f * coil, -6f * coil);
                rightShoulderEuler = new Vector3(-126f * coil, 62f * coil, 54f * coil);
                rightElbowEuler = new Vector3(-82f * coil, 0f, 0f);
                rightHandEuler = new Vector3(-28f * coil, 0f, 14f);
                leftShoulderEuler = new Vector3(-52f * coil, 36f * coil, -24f);
                leftElbowEuler = new Vector3(-86f, 0f, 0f);
            }
            else
            {
                // Low reverse backhand coil
                hipsEuler = new Vector3(8f, -38f * coil, 0f);
                spineEuler = new Vector3(8f * coil, -22f * coil, 6f * coil);
                chestEuler = new Vector3(8f * coil, -30f * coil, 8f * coil);
                rightShoulderEuler = new Vector3(-42f * coil, -78f * coil, -14f);
                rightElbowEuler = new Vector3(-90f * coil, 0f, 0f);
                rightHandEuler = new Vector3(24f * coil, 0f, -14f);
                leftShoulderEuler = new Vector3(26f * coil, -16f, -32f);
                leftElbowEuler = new Vector3(-64f, 0f, 0f);
            }

            leftHipEuler = new Vector3(-28f * coil, -8f, -7f);
            leftKneeEuler = new Vector3(46f * coil, 0f, 0f);
            leftFootEuler = new Vector3(-16f * coil, 0f, 0f);
            rightHipEuler = new Vector3(22f * coil, 8f, 7f);
            rightKneeEuler = new Vector3(32f * coil, 0f, 0f);
            rightFootEuler = new Vector3(26f * coil, 0f, 0f);
        }
        // Overlay: Explosive strike follow-through
        else if (_isStriking)
        {
            float st = Mathf.Clamp01(_strikeElapsed / StrikeDuration);
            float swing = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(st / 0.55f));
            float recover = st > 0.55f ? (st - 0.55f) / 0.45f : 0f;
            float w = 1f - recover * 0.65f;

            targetBladeLen = 1.55f;
            emitTrail = st <= 0.65f;

            hipsOffset = new Vector3(0f, -0.12f * w, 0.16f * w);
            if (_strikeVariant == 0)
            {
                hipsEuler = new Vector3(12f * w, Mathf.Lerp(32f, -38f, swing) * w, 0f);
                spineEuler = new Vector3(12f * w, Mathf.Lerp(18f, -26f, swing) * w, -6f * w);
                chestEuler = new Vector3(12f * w, Mathf.Lerp(26f, -36f, swing) * w, -6f * w);
                rightShoulderEuler = new Vector3(
                    Mathf.Lerp(-124f, -10f, swing),
                    Mathf.Lerp(60f, -78f, swing),
                    Mathf.Lerp(50f, -20f, swing));
                rightElbowEuler = new Vector3(Mathf.Lerp(-80f, -12f, swing), 0f, 0f);
                rightHandEuler = new Vector3(Mathf.Lerp(-24f, 38f, swing), 0f, -16f);
                leftShoulderEuler = new Vector3(32f * w, -18f, -32f);
                leftElbowEuler = new Vector3(-68f, 0f, 0f);
            }
            else
            {
                hipsEuler = new Vector3(12f * w, Mathf.Lerp(-36f, 40f, swing) * w, 0f);
                spineEuler = new Vector3(12f * w, Mathf.Lerp(-20f, 28f, swing) * w, 6f * w);
                chestEuler = new Vector3(12f * w, Mathf.Lerp(-28f, 38f, swing) * w, 6f * w);
                rightShoulderEuler = new Vector3(
                    Mathf.Lerp(-40f, -102f, swing),
                    Mathf.Lerp(-76f, 74f, swing),
                    Mathf.Lerp(-14f, 62f, swing));
                rightElbowEuler = new Vector3(Mathf.Lerp(-86f, -12f, swing), 0f, 0f);
                rightHandEuler = new Vector3(Mathf.Lerp(24f, -34f, swing), 0f, 18f);
                leftShoulderEuler = new Vector3(-50f * w, 28f, -22f);
                leftElbowEuler = new Vector3(-72f, 0f, 0f);
            }

            leftHipEuler = new Vector3(-38f * w, -6f, -6f);
            leftKneeEuler = new Vector3(56f * w, 0f, 0f);
            leftFootEuler = new Vector3(-16f * w, 0f, 0f);
            rightHipEuler = new Vector3(28f * w, 6f, 6f);
            rightKneeEuler = new Vector3(24f * w, 0f, 0f);
            rightFootEuler = new Vector3(36f * w, 0f, 0f);
        }

        // Layer hit stagger recoil
        if (_hitFlinch > 0.01f)
        {
            spineEuler.x -= _hitFlinch * 16f;
            chestEuler.x -= _hitFlinch * 20f;
            chestEuler.y += _hitFlinch * 18f;
            leftShoulderEuler.x -= _hitFlinch * 24f;
            rightShoulderEuler.x -= _hitFlinch * 24f;
        }

        float rotSpeed = (_isStriking || _animState == EnemyAnimState.Windup) ? blendSpeed * 1.85f : blendSpeed;
        hipsPivot.localPosition = Vector3.Lerp(hipsPivot.localPosition, _hipsBaseLocalPos + hipsOffset, rotSpeed * dt);
        BlendLocalEuler(hipsPivot, hipsEuler, rotSpeed, dt);
        BlendLocalEuler(spinePivot, spineEuler, rotSpeed, dt);
        BlendLocalEuler(chestPivot, chestEuler, rotSpeed * 0.92f, dt);

        BlendLocalEuler(leftShoulderPivot, leftShoulderEuler, rotSpeed, dt);
        BlendLocalEuler(leftElbowPivot, leftElbowEuler, rotSpeed, dt);
        BlendLocalEuler(leftHandPivot, leftHandEuler, rotSpeed * 1.15f, dt);

        BlendLocalEuler(rightShoulderPivot, rightShoulderEuler, rotSpeed, dt);
        BlendLocalEuler(rightElbowPivot, rightElbowEuler, rotSpeed, dt);
        BlendLocalEuler(rightHandPivot, rightHandEuler, rotSpeed * 1.25f, dt);

        BlendLocalEuler(leftHipPivot, leftHipEuler, rotSpeed, dt);
        BlendLocalEuler(leftKneePivot, leftKneeEuler, rotSpeed, dt);
        BlendLocalEuler(leftFootPivot, leftFootEuler, rotSpeed * 1.2f, dt);

        BlendLocalEuler(rightHipPivot, rightHipEuler, rotSpeed, dt);
        BlendLocalEuler(rightKneePivot, rightKneeEuler, rotSpeed, dt);
        BlendLocalEuler(rightFootPivot, rightFootEuler, rotSpeed * 1.2f, dt);

        UpdateNeckAndHead(hipsEuler + spineEuler + chestEuler, dt);
        UpdateBlade(targetBladeLen, emitTrail, dt);
    }

    private void EvaluateHumanLeg(float phase, float amp, float sprintBlend, out float thighX, out float kneeX, out float ankleX)
    {
        float p = Mathf.Repeat(phase, Mathf.PI * 2f) / (Mathf.PI * 2f);
        float maxSwing = Mathf.Lerp(32f, 50f, sprintBlend);
        float maxSwingKnee = Mathf.Lerp(54f, 84f, sprintBlend);

        float sinVal = Mathf.Sin(phase);
        thighX = (-sinVal * maxSwing + 4f * sprintBlend) * amp;

        float stanceCushion = Mathf.Exp(-Mathf.Pow((p - 0.12f) / 0.11f, 2f)) * Mathf.Lerp(14f, 22f, sprintBlend);
        float swingFold = Mathf.Exp(-Mathf.Pow((p - 0.68f) / 0.17f, 2f)) * maxSwingKnee;
        kneeX = 10f + (stanceCushion + swingFold) * amp;

        float toeOff = Mathf.Exp(-Mathf.Pow((p - 0.54f) / 0.13f, 2f)) * Mathf.Lerp(22f, 36f, sprintBlend);
        float heelPrep = Mathf.Exp(-Mathf.Pow((Mathf.Repeat(p + 0.06f, 1f) - 0.06f) / 0.12f, 2f)) * Mathf.Lerp(14f, 19f, sprintBlend);
        ankleX = (toeOff - heelPrep) * amp;
    }

    private void UpdateNeckAndHead(Vector3 accumulatedTorso, float dt)
    {
        if (headPivot == null) return;

        Vector3 targetEuler = new Vector3(-accumulatedTorso.x * 0.55f, -accumulatedTorso.y * 0.6f, -accumulatedTorso.z * 0.5f);
        if (_lookTarget != null && _animState != EnemyAnimState.Idle)
        {
            Transform refParent = neckPivot != null ? neckPivot.parent : headPivot.parent;
            Vector3 toTarget = (_lookTarget.position + Vector3.up * 1.35f) - headPivot.position;
            if (toTarget.sqrMagnitude > 0.05f && refParent != null)
            {
                Vector3 localDir = refParent.InverseTransformDirection(toTarget.normalized);
                float yaw = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;
                float pitch = -Mathf.Asin(Mathf.Clamp(localDir.y, -1f, 1f)) * Mathf.Rad2Deg;
                targetEuler = new Vector3(Mathf.Clamp(pitch, -24f, 24f), Mathf.Clamp(yaw, -54f, 54f), 0f);
            }
        }

        if (_hitFlinch > 0.01f)
            targetEuler.x -= _hitFlinch * 24f;

        if (neckPivot != null)
        {
            BlendLocalEuler(neckPivot, targetEuler * 0.42f, 11f, dt);
            BlendLocalEuler(headPivot, targetEuler * 0.58f, 13f, dt);
        }
        else
        {
            BlendLocalEuler(headPivot, targetEuler, 12f, dt);
        }
    }

    private void UpdateBlade(float targetLen, bool emitTrail, float dt)
    {
        if (energyBladePivot == null) return;
        _bladeLength = Mathf.Lerp(_bladeLength, targetLen, 16f * dt);
        energyBladePivot.localScale = new Vector3(0.06f, 0.06f, _bladeLength);
        energyBladePivot.localPosition = new Vector3(0f, -0.02f, _bladeLength * 0.5f + 0.08f);

        if (_bladeTrail != null)
            _bladeTrail.emitting = emitTrail;
    }

    private void ApplyDeathCollapse(float dt)
    {
        _deathTimer += dt;
        float t = Mathf.Clamp01(_deathTimer / 0.50f);
        float speed = Mathf.Lerp(7f, 14f, t * t);

        hipsPivot.localPosition = Vector3.Lerp(hipsPivot.localPosition, new Vector3(0f, 0.16f, -0.32f), speed * dt);
        BlendLocalEuler(hipsPivot, new Vector3(-86f, -12f, 8f), speed, dt);
        BlendLocalEuler(spinePivot, new Vector3(8f, 6f, -4f), speed, dt);
        BlendLocalEuler(chestPivot, new Vector3(6f, 4f, -3f), speed, dt);
        BlendLocalEuler(neckPivot, new Vector3(12f, -14f, 8f), speed, dt);
        BlendLocalEuler(headPivot, new Vector3(10f, -18f, 12f), speed, dt);

        BlendLocalEuler(leftHipPivot, new Vector3(-12f, 0f, -16f), speed, dt);
        BlendLocalEuler(leftKneePivot, new Vector3(26f, 0f, 0f), speed, dt);
        BlendLocalEuler(leftFootPivot, new Vector3(22f, 0f, 0f), speed, dt);
        BlendLocalEuler(rightHipPivot, new Vector3(-8f, 0f, 14f), speed, dt);
        BlendLocalEuler(rightKneePivot, new Vector3(18f, 0f, 0f), speed, dt);
        BlendLocalEuler(rightFootPivot, new Vector3(26f, 0f, 0f), speed, dt);

        BlendLocalEuler(leftShoulderPivot, new Vector3(18f, -12f, -58f), speed, dt);
        BlendLocalEuler(leftElbowPivot, new Vector3(-24f, 0f, 0f), speed, dt);
        BlendLocalEuler(rightShoulderPivot, new Vector3(12f, 16f, 52f), speed, dt);
        BlendLocalEuler(rightElbowPivot, new Vector3(-30f, 0f, 0f), speed, dt);
    }

    private static void BlendLocalEuler(Transform pivot, Vector3 targetEuler, float speed, float dt)
    {
        if (pivot == null) return;
        pivot.localRotation = Quaternion.Slerp(pivot.localRotation, Quaternion.Euler(targetEuler), speed * dt);
    }
}

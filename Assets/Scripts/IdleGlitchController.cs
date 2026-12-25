using System.Collections.Generic;
using PrimeTween;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Reusable PrimeTween-driven idle glitch controller for Glitchborn characters (Raven & Cami).
/// Works with SkinnedMeshRenderer(s) (and automatically falls back to child MeshRenderers on placeholder rigs).
/// Periodically fires a punchy _GlitchIntensity burst while the character is Idle, and immediately
/// resets _GlitchIntensity to 0 on movement, dash, attack, damage, disable, or destroy.
/// </summary>
public class IdleGlitchController : MonoBehaviour
{
    private static readonly int GlitchIntensityId = Shader.PropertyToID("_GlitchIntensity");
    private static readonly int GlitchColorId = Shader.PropertyToID("_GlitchColor");
    private static readonly int AnimatorSpeedHash = Animator.StringToHash("Speed");

    [Header("Target Renderers")]
    [SerializeField] private List<SkinnedMeshRenderer> skinnedRenderers = new List<SkinnedMeshRenderer>();
    [SerializeField] private bool includeMeshRenderersFallback = true;

    [Header("Glitch Appearance")]
    [ColorUsage(true, true)]
    [SerializeField] private Color glitchColor = new Color(0.25f, 1.4f, 2.2f, 1f);
    [SerializeField] private float minInterval = 3f;
    [SerializeField] private float maxInterval = 6f;
    [SerializeField] private float glitchDuration = 0.15f;
    [Range(0f, 1f)]
    [SerializeField] private float maxIntensity = 0.8f;

    [Header("Idle Detection")]
    [SerializeField] private float idleVelocityThreshold = 0.12f;
    [SerializeField] private float attackSuppressionDuration = 0.45f;

    public bool IsIdle { get; private set; }
    public bool IsGlitching { get; private set; }

    private readonly List<Material> _runtimeMaterials = new List<Material>(8);
    private readonly List<Material> _ownedMaterialClones = new List<Material>(8);

    private CharacterController _characterController;
    private NavMeshAgent _navAgent;
    private PlayerMovement _playerMovement;
    private PlayerCombat _playerCombat;
    private SupportCombat _supportCombat;
    private PlayerHealth _playerHealth;
    private PlayerInput _playerInput;
    private Animator _animator;
    private bool _animatorHasSpeedParam;

    private Vector3 _lastPosition;
    private float _nextGlitchTimer;
    private float _suppressUntil = -10f;
    private Tween _activeGlitchTween;

    private void Awake()
    {
        CacheComponents();
        CollectAndBindMaterials();
        ApplyGlitchColor();
        SetGlitchIntensity(0f);
        ResetIdleTimer();
    }

    private void OnEnable()
    {
        _lastPosition = transform.position;
        SubscribeCombatEvents();
        ApplyGlitchColor();
        SetGlitchIntensity(0f);
        ResetIdleTimer();
    }

    private void OnDisable()
    {
        UnsubscribeCombatEvents();
        CancelGlitchImmediate();
    }

    private void OnDestroy()
    {
        UnsubscribeCombatEvents();
        CancelGlitchImmediate();

        for (int i = 0; i < _ownedMaterialClones.Count; i++)
        {
            if (_ownedMaterialClones[i] != null)
                Destroy(_ownedMaterialClones[i]);
        }
        _ownedMaterialClones.Clear();
        _runtimeMaterials.Clear();
    }

    private void Update()
    {
        if (CheckAttackInputPressed())
            SuppressGlitchForAction();

        bool currentlyIdle = EvaluateIdleState();
        IsIdle = currentlyIdle;

        if (!currentlyIdle)
        {
            if (IsGlitching)
                CancelGlitchImmediate();

            ResetIdleTimer();
            _lastPosition = transform.position;
            return;
        }

        _lastPosition = transform.position;

        if (IsGlitching)
            return;

        _nextGlitchTimer -= Time.deltaTime;
        if (_nextGlitchTimer <= 0f)
        {
            TriggerGlitchBurst();
        }
    }

    /// <summary>
    /// Triggers a single punchy PrimeTween glitch burst on all bound character materials
    /// plus a cyber-glitch holographic micro-ring & digital shard scatter.
    /// </summary>
    public void TriggerGlitchBurst()
    {
        if (!isActiveAndEnabled)
            return;

        CombatSlashVfx.SpawnGlitchPulse(transform.position + Vector3.up * 0.95f, glitchColor, 0.34f);

        if (_runtimeMaterials.Count == 0)
        {
            ResetIdleTimer();
            return;
        }

        CancelGlitchImmediate();
        ApplyGlitchColor();

        IsGlitching = true;
        float clampedDuration = Mathf.Max(0.04f, glitchDuration);
        float rampIn = clampedDuration * 0.28f;
        float rampOut = clampedDuration - rampIn;
        float peak = Mathf.Clamp01(maxIntensity);

        _activeGlitchTween = Tween.Custom(
                this,
                0f,
                peak,
                rampIn,
                static (ctrl, val) => ctrl.SetGlitchIntensity(val),
                Ease.OutExpo)
            .OnComplete(this, ctrl =>
            {
                if (ctrl == null || !ctrl.isActiveAndEnabled) return;

                ctrl._activeGlitchTween = Tween.Custom(
                        ctrl,
                        peak,
                        0f,
                        rampOut,
                        static (c, val) => c.SetGlitchIntensity(val),
                        Ease.InOutQuad)
                    .OnComplete(ctrl, static c =>
                    {
                        if (c == null) return;
                        c.SetGlitchIntensity(0f);
                        c.IsGlitching = false;
                        c.ResetIdleTimer();
                    });
            });
    }

    public void SetGlitchColor(Color hdrColor)
    {
        glitchColor = hdrColor;
        ApplyGlitchColor();
    }

    public void CancelGlitchImmediate()
    {
        _activeGlitchTween.Stop();
        Tween.StopAll(this);
        IsGlitching = false;
        SetGlitchIntensity(0f);
    }

    private void CacheComponents()
    {
        _characterController = GetComponent<CharacterController>();
        _navAgent = GetComponent<NavMeshAgent>();
        _playerMovement = GetComponent<PlayerMovement>();
        _playerCombat = GetComponent<PlayerCombat>();
        _supportCombat = GetComponent<SupportCombat>();
        _playerHealth = GetComponent<PlayerHealth>();
        _playerInput = GetComponent<PlayerInput>();
        _animator = GetComponentInChildren<Animator>(true);

        _animatorHasSpeedParam = false;
        if (_animator != null && _animator.runtimeAnimatorController != null)
        {
            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == AnimatorSpeedHash &&
                    parameters[i].type == AnimatorControllerParameterType.Float)
                {
                    _animatorHasSpeedParam = true;
                    break;
                }
            }
        }
    }

    private void CollectAndBindMaterials()
    {
        _runtimeMaterials.Clear();
        var targetRenderers = new List<Renderer>(16);

        // 1. Prefer explicitly assigned SkinnedMeshRenderers
        for (int i = 0; i < skinnedRenderers.Count; i++)
        {
            if (skinnedRenderers[i] != null)
                targetRenderers.Add(skinnedRenderers[i]);
        }

        // 2. Auto-discover child SkinnedMeshRenderers if none assigned
        if (targetRenderers.Count == 0)
        {
            SkinnedMeshRenderer[] foundSkinned = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < foundSkinned.Length; i++)
            {
                if (foundSkinned[i] != null)
                {
                    skinnedRenderers.Add(foundSkinned[i]);
                    targetRenderers.Add(foundSkinned[i]);
                }
            }
        }

        // 3. Fallback to child MeshRenderers (e.g. procedural placeholder rigs)
        if (targetRenderers.Count == 0 && includeMeshRenderersFallback)
        {
            MeshRenderer[] foundMeshes = GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < foundMeshes.Length; i++)
            {
                if (foundMeshes[i] != null)
                    targetRenderers.Add(foundMeshes[i]);
            }
        }

        // Clone each unique glitch-capable shared material ONCE per character so shared materials
        // (e.g. M_Mannequin_Joint) never bleed glitch state between Raven and Cami.
        var sharedToClone = new Dictionary<Material, Material>(8);

        for (int r = 0; r < targetRenderers.Count; r++)
        {
            Renderer rend = targetRenderers[r];
            if (rend == null) continue;

            Material[] sharedMats = rend.sharedMaterials;
            if (sharedMats == null || sharedMats.Length == 0) continue;

            bool replacedAny = false;
            Material[] assignedMats = new Material[sharedMats.Length];

            for (int m = 0; m < sharedMats.Length; m++)
            {
                Material src = sharedMats[m];
                if (src != null && src.HasProperty(GlitchIntensityId))
                {
                    if (!sharedToClone.TryGetValue(src, out Material clone))
                    {
                        clone = new Material(src) { name = $"{src.name}_{gameObject.name}_GlitchInst" };
                        sharedToClone.Add(src, clone);
                        _ownedMaterialClones.Add(clone);
                        _runtimeMaterials.Add(clone);
                    }
                    assignedMats[m] = clone;
                    replacedAny = true;
                }
                else
                {
                    assignedMats[m] = src;
                }
            }

            if (replacedAny)
                rend.sharedMaterials = assignedMats;
        }
    }

    private bool EvaluateIdleState()
    {
        if (Time.time < _suppressUntil)
            return false;

        if (_playerHealth != null && _playerHealth.IsDead)
            return false;

        if (_playerMovement != null && _playerMovement.enabled && _playerMovement.IsDashing)
            return false;

        // Check Animator speed if a rigged Animator Controller is present
        if (_animator != null && _animator.isActiveAndEnabled && _animatorHasSpeedParam)
        {
            if (_animator.GetFloat(AnimatorSpeedHash) > idleVelocityThreshold)
                return false;
        }

        // Check active locomotion controller velocity
        if (_characterController != null && _characterController.enabled)
        {
            Vector3 v = _characterController.velocity;
            if (v.sqrMagnitude > idleVelocityThreshold * idleVelocityThreshold)
                return false;
        }

        if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
        {
            if (_navAgent.velocity.sqrMagnitude > idleVelocityThreshold * idleVelocityThreshold)
                return false;
        }

        // Check actual frame displacement (catches jumps, lunges, knockback, or external motion)
        float dt = Time.deltaTime;
        if (dt > 0.0001f)
        {
            float speed = (transform.position - _lastPosition).magnitude / dt;
            if (speed > idleVelocityThreshold)
                return false;
        }

        return true;
    }

    private bool CheckAttackInputPressed()
    {
        if (_playerInput == null || !_playerInput.enabled || _playerInput.actions == null)
            return false;

        InputAction attack = _playerInput.actions.FindAction("Attack");
        return attack != null && attack.WasPressedThisFrame();
    }

    private void SubscribeCombatEvents()
    {
        if (_playerCombat != null)
            _playerCombat.OnAttackExecuted += HandleMeleeAttack;
        if (_supportCombat != null)
            _supportCombat.OnAttackHit += HandleSupportAttack;
        if (_playerHealth != null)
            _playerHealth.OnDamaged += HandleDamaged;
    }

    private void UnsubscribeCombatEvents()
    {
        if (_playerCombat != null)
            _playerCombat.OnAttackExecuted -= HandleMeleeAttack;
        if (_supportCombat != null)
            _supportCombat.OnAttackHit -= HandleSupportAttack;
        if (_playerHealth != null)
            _playerHealth.OnDamaged -= HandleDamaged;
    }

    private void HandleMeleeAttack(int comboStep, float damage) => SuppressGlitchForAction();
    private void HandleSupportAttack(int comboStep, float damage, int hits) => SuppressGlitchForAction();
    private void HandleDamaged(float amount) => SuppressGlitchForAction();

    private void SuppressGlitchForAction()
    {
        _suppressUntil = Time.time + attackSuppressionDuration;
        if (IsGlitching)
            CancelGlitchImmediate();
        ResetIdleTimer();
    }

    private void ApplyGlitchColor()
    {
        for (int i = 0; i < _runtimeMaterials.Count; i++)
        {
            Material mat = _runtimeMaterials[i];
            if (mat != null && mat.HasProperty(GlitchColorId))
                mat.SetColor(GlitchColorId, glitchColor);
        }
    }

    private void SetGlitchIntensity(float intensity)
    {
        float clamped = Mathf.Clamp01(intensity);
        for (int i = 0; i < _runtimeMaterials.Count; i++)
        {
            Material mat = _runtimeMaterials[i];
            if (mat != null)
                mat.SetFloat(GlitchIntensityId, clamped);
        }
    }

    private void ResetIdleTimer()
    {
        float min = Mathf.Max(0.25f, minInterval);
        float max = Mathf.Max(min, maxInterval);
        _nextGlitchTimer = Random.Range(min, max);
    }
}

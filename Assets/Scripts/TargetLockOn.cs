using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Combat target lock-on controller for Glitchborn.
/// Press LockOn (Tab / F / Middle Click / Right Stick Press) to lock onto the best enemy in view,
/// and Previous/Next (1/2 or D-pad Left/Right) to cycle targets while locked on.
/// </summary>
[RequireComponent(typeof(PlayerInput))]
public class TargetLockOn : MonoBehaviour
{
    [Header("Detection")]
    [SerializeField] private float lockOnRange = 20f;
    [SerializeField] private float maxLockBreakDistance = 26f;
    [SerializeField] private LayerMask targetLayers = ~0;
    [SerializeField] private bool requireLineOfSight = false;
    [SerializeField] private LayerMask lineOfSightBlockers = 1; // Default layer
    [SerializeField] private bool autoSwitchOnTargetDeath = true;

    [Header("Aim & Reticle")]
    [SerializeField] private float defaultTargetHeightOffset = 1.1f;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private Color reticleColor = new Color(0.13f, 0.83f, 0.93f, 1f);
    [SerializeField] private float reticleSize = 0.32f;
    [SerializeField] private float reticleSpinSpeed = 95f;

    public Transform CurrentTarget { get; private set; }
    public bool IsLockedOn => CurrentTarget != null;

    public event Action<Transform> OnTargetChanged;

    private PlayerInput _playerInput;
    private InputAction _lockOnAction;
    private InputAction _nextTargetAction;
    private InputAction _prevTargetAction;

    private readonly Collider[] _overlapBuffer = new Collider[32];
    private readonly List<Transform> _candidateBuffer = new List<Transform>(16);

    private Transform _reticleTransform;
    private Material _reticleMaterial;

    private void Awake()
    {
        _playerInput = GetComponent<PlayerInput>();

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        BindInputActions();
        CreateRuntimeReticle();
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
            _lockOnAction = _playerInput.actions.FindAction("LockOn");
            _nextTargetAction = _playerInput.actions.FindAction("Next");
            _prevTargetAction = _playerInput.actions.FindAction("Previous");
            _lockOnAction?.Enable();
            _nextTargetAction?.Enable();
            _prevTargetAction?.Enable();
        }
    }

    private void OnDestroy()
    {
        if (_reticleTransform != null)
            Destroy(_reticleTransform.gameObject);
        if (_reticleMaterial != null)
            Destroy(_reticleMaterial);
    }

    private void Update()
    {
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        if (_lockOnAction != null && _lockOnAction.WasPressedThisFrame())
        {
            if (IsLockedOn)
                ClearLock();
            else
                TryAcquireBestTarget();
        }

        if (IsLockedOn)
        {
            if (!IsTargetStillValid(CurrentTarget))
            {
                Transform previous = CurrentTarget;
                ClearLock();
                if (autoSwitchOnTargetDeath)
                    TryAcquireBestTarget(previous);
            }
            else
            {
                if (_nextTargetAction != null && _nextTargetAction.WasPressedThisFrame())
                    SwitchTarget(1);
                else if (_prevTargetAction != null && _prevTargetAction.WasPressedThisFrame())
                    SwitchTarget(-1);
            }
        }

        UpdateReticleVisual();
    }

    public Vector3 GetTargetAimPoint()
    {
        if (CurrentTarget == null)
            return transform.position + transform.forward * 5f + Vector3.up * defaultTargetHeightOffset;

        return GetAimPointFor(CurrentTarget);
    }

    public void ClearLock()
    {
        if (CurrentTarget == null) return;
        CurrentTarget = null;
        OnTargetChanged?.Invoke(null);
    }

    public bool TryAcquireBestTarget(Transform exclude = null)
    {
        GatherCandidates(exclude);
        if (_candidateBuffer.Count == 0)
            return false;

        Transform refCam = cameraTransform != null ? cameraTransform : transform;
        Transform best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < _candidateBuffer.Count; i++)
        {
            Transform candidate = _candidateBuffer[i];
            Vector3 toCandidate = GetAimPointFor(candidate) - refCam.position;
            float dist = toCandidate.magnitude;
            if (dist < 0.01f) continue;

            float angle = Vector3.Angle(refCam.forward, toCandidate / dist);
            // Strongly prefer targets near the center of view, then closer targets
            float score = angle * 1.4f + dist;
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        if (best != null)
        {
            SetTarget(best);
            return true;
        }

        return false;
    }

    public void SwitchTarget(int direction)
    {
        if (!IsLockedOn) return;

        GatherCandidates(CurrentTarget);
        if (_candidateBuffer.Count == 0) return;

        Transform refCam = cameraTransform != null ? cameraTransform : transform;
        Vector3 currentToTarget = (GetAimPointFor(CurrentTarget) - refCam.position).normalized;
        float bestMetric = float.MaxValue;
        Transform chosen = null;

        for (int i = 0; i < _candidateBuffer.Count; i++)
        {
            Transform candidate = _candidateBuffer[i];
            Vector3 dir = (GetAimPointFor(candidate) - refCam.position).normalized;
            float signedAngle = Vector3.SignedAngle(currentToTarget, dir, Vector3.up);

            if ((direction > 0 && signedAngle > 0f) || (direction < 0 && signedAngle < 0f))
            {
                float absAngle = Mathf.Abs(signedAngle);
                if (absAngle < bestMetric)
                {
                    bestMetric = absAngle;
                    chosen = candidate;
                }
            }
        }

        if (chosen == null)
        {
            // Wrap around to the closest remaining candidate
            chosen = _candidateBuffer[0];
        }

        SetTarget(chosen);
    }

    private void SetTarget(Transform newTarget)
    {
        if (CurrentTarget == newTarget) return;
        CurrentTarget = newTarget;
        OnTargetChanged?.Invoke(CurrentTarget);
    }

    private void GatherCandidates(Transform exclude)
    {
        _candidateBuffer.Clear();

        int count = Physics.OverlapSphereNonAlloc(transform.position, lockOnRange, _overlapBuffer, targetLayers);
        for (int i = 0; i < count; i++)
        {
            Collider col = _overlapBuffer[i];
            if (col == null || col.transform.root == transform.root) continue;

            IDamageable damageable = col.GetComponentInParent<IDamageable>();
            if (damageable is not Component comp) continue;

            Transform candidateRoot = comp.transform;
            if (candidateRoot == exclude || candidateRoot == transform) continue;
            if (!candidateRoot.gameObject.activeInHierarchy) continue;
            if (_candidateBuffer.Contains(candidateRoot)) continue;

            if (requireLineOfSight && !HasLineOfSight(candidateRoot))
                continue;

            _candidateBuffer.Add(candidateRoot);
        }
    }

    private bool IsTargetStillValid(Transform target)
    {
        if (target == null || !target.gameObject.activeInHierarchy)
            return false;

        float dist = Vector3.Distance(transform.position, target.position);
        return dist <= maxLockBreakDistance;
    }

    private bool HasLineOfSight(Transform target)
    {
        Vector3 origin = transform.position + Vector3.up * 1.4f;
        Vector3 dest = GetAimPointFor(target);
        Vector3 delta = dest - origin;
        float dist = delta.magnitude;
        if (dist < 0.1f) return true;

        if (Physics.Raycast(origin, delta / dist, out RaycastHit hit, dist, lineOfSightBlockers, QueryTriggerInteraction.Ignore))
        {
            return hit.transform.root == target.root;
        }
        return true;
    }

    private Vector3 GetAimPointFor(Transform target)
    {
        if (target.TryGetComponent<Collider>(out var col))
            return col.bounds.center;

        return target.position + Vector3.up * defaultTargetHeightOffset;
    }

    private void CreateRuntimeReticle()
    {
        var root = new GameObject("LockOnReticle");
        _reticleTransform = root.transform;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        _reticleMaterial = new Material(shader);
        if (_reticleMaterial.HasProperty("_BaseColor"))
            _reticleMaterial.SetColor("_BaseColor", reticleColor);
        else if (_reticleMaterial.HasProperty("_Color"))
            _reticleMaterial.SetColor("_Color", reticleColor);

        // Build a crisp 4-bar hollow diamond frame around the locked target
        float thickness = 0.12f;
        float length = 0.85f;
        float offset = 0.38f;
        CreateReticleBar("TopBar", new Vector3(0f, offset, 0f), new Vector3(length, thickness, thickness));
        CreateReticleBar("BottomBar", new Vector3(0f, -offset, 0f), new Vector3(length, thickness, thickness));
        CreateReticleBar("LeftBar", new Vector3(-offset, 0f, 0f), new Vector3(thickness, length, thickness));
        CreateReticleBar("RightBar", new Vector3(offset, 0f, 0f), new Vector3(thickness, length, thickness));

        root.SetActive(false);
    }

    private void CreateReticleBar(string barName, Vector3 localPos, Vector3 localScale)
    {
        var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = barName;
        bar.transform.SetParent(_reticleTransform, false);
        bar.transform.localPosition = localPos;
        bar.transform.localScale = localScale;
        if (bar.TryGetComponent<Collider>(out var col))
            Destroy(col);

        var renderer = bar.GetComponent<Renderer>();
        renderer.sharedMaterial = _reticleMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void UpdateReticleVisual()
    {
        if (_reticleTransform == null) return;

        if (!IsLockedOn)
        {
            if (_reticleTransform.gameObject.activeSelf)
                _reticleTransform.gameObject.SetActive(false);
            return;
        }

        if (!_reticleTransform.gameObject.activeSelf)
            _reticleTransform.gameObject.SetActive(true);

        Transform refCam = cameraTransform != null ? cameraTransform : transform;
        Vector3 aimPoint = GetTargetAimPoint();
        Vector3 towardCam = (refCam.position - aimPoint).normalized;

        // Float slightly toward the camera so the reticle stays readable over the enemy mesh
        _reticleTransform.position = aimPoint + towardCam * 0.55f;
        Quaternion billboard = Quaternion.LookRotation(-towardCam, Vector3.up);
        float spin = Time.time * reticleSpinSpeed;
        _reticleTransform.rotation = billboard * Quaternion.Euler(0f, 0f, 45f + spin);

        float pulse = 1f + Mathf.Sin(Time.time * 6f) * 0.08f;
        _reticleTransform.localScale = Vector3.one * (reticleSize * pulse);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.13f, 0.83f, 0.93f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, lockOnRange);
    }
}

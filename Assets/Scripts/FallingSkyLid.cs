using PrimeTween;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Damaged, collapsing sky-box "lid" platform for Project Glitchborn's intro sequence.
/// Descends dramatically from high above the map into the arena using PrimeTween,
/// with irregular glitch tilt/wobble, micro-shake on a child visual pivot, smooth rider
/// tracking so a CharacterController standing on the lid descends cleanly, and an onLidLanded UnityEvent.
/// </summary>
public class FallingSkyLid : MonoBehaviour
{
    [Header("Descent Motion")]
    [SerializeField] private float fallDistance = 99.6f;
    [SerializeField] private float fallDuration = 6.5f;
    [SerializeField] private Ease fallEase = Ease.InOutCubic;
    [SerializeField] private bool triggerOnStart = false;

    [Header("Glitch & Damage Wobble")]
    [SerializeField] private Transform visualPivot;
    [SerializeField] private float tiltAngle = 7.5f;
    [SerializeField] private float wobbleCycleDuration = 0.85f;
    [SerializeField] private float microShakeStrength = 0.09f;
    [SerializeField] private float microShakeFrequency = 18f;

    [Header("Landing VFX & Events")]
    [SerializeField] private bool spawnLandingShockwave = true;
    [SerializeField] private Color landingVfxColor = new Color(0.18f, 0.90f, 1.0f, 1f);
    [SerializeField] private UnityEvent onLidLanded;

    public bool IsFalling => _isFalling;
    public bool HasLanded => _hasLanded;

    private Vector3 _initialPosition;
    private Quaternion _initialRotation;
    private Vector3 _initialVisualLocalPos;
    private Quaternion _initialVisualLocalRot;
    private bool _initialCaptured;

    private bool _isFalling;
    private bool _hasLanded;
    private Vector3 _lastPosition;
    private Transform _riderTransform;
    private CharacterController _riderController;

    private Tween _fallTween;
    private Tween _tiltXTween;
    private Tween _tiltZTween;
    private Tween _shakeTween;

    private void Awake()
    {
        CaptureInitialState();
    }

    private void Start()
    {
        if (triggerOnStart)
            StartFalling();
    }

    private void LateUpdate()
    {
        if (!_isFalling)
        {
            _lastPosition = transform.position;
            return;
        }

        Vector3 delta = transform.position - _lastPosition;
        _lastPosition = transform.position;

        // Carry the player smoothly down with the descending lid so CharacterController doesn't bounce
        if (_riderTransform != null && delta.sqrMagnitude > 0.0000001f)
        {
            if (_riderController != null && _riderController.enabled)
                _riderController.Move(delta);
            else
                _riderTransform.position += delta;
        }
    }

    private void OnDestroy()
    {
        StopAllManagedTweens();
    }

    public void SetRider(Transform rider)
    {
        _riderTransform = rider;
        _riderController = rider != null ? rider.GetComponent<CharacterController>() : null;
    }

    public void ResetLid()
    {
        CaptureInitialState();
        StopAllManagedTweens();

        _isFalling = false;
        _hasLanded = false;
        transform.SetPositionAndRotation(_initialPosition, _initialRotation);
        _lastPosition = _initialPosition;

        if (visualPivot != null)
        {
            visualPivot.localPosition = _initialVisualLocalPos;
            visualPivot.localRotation = _initialVisualLocalRot;
        }
    }

    /// <summary>
    /// Begins the dramatic inward descent of the damaged sky-box lid using PrimeTween.
    /// </summary>
    public void StartFalling()
    {
        CaptureInitialState();
        if (_isFalling) return;

        StopAllManagedTweens();

        _isFalling = true;
        _hasLanded = false;
        _lastPosition = transform.position;

        float targetY = transform.position.y - Mathf.Abs(fallDistance);
        float duration = Mathf.Max(0.25f, fallDuration);

        // Primary vertical descent
        _fallTween = Tween.PositionY(transform, targetY, duration, fallEase)
            .OnComplete(this, static lid => lid.HandleLidLanded());

        // Irregular damaged tilt/wobble + micro-shake on the visual pivot (or root if unassigned)
        Transform wobbleTarget = visualPivot != null ? visualPivot : transform;
        if (Mathf.Abs(tiltAngle) > 0.01f)
        {
            float halfCycle = Mathf.Max(0.18f, wobbleCycleDuration * 0.5f);
            _tiltXTween = Tween.LocalEulerAngles(
                wobbleTarget,
                new Vector3(-tiltAngle * 0.85f, 0f, -tiltAngle * 0.55f),
                new Vector3(tiltAngle, 0f, tiltAngle * 0.70f),
                halfCycle,
                Ease.InOutSine,
                cycles: -1,
                cycleMode: CycleMode.Yoyo);

            // Offset secondary Z wobble for irregular damaged feel
            _tiltZTween = Tween.LocalRotation(
                wobbleTarget,
                Quaternion.Euler(tiltAngle * 0.65f, 1.8f, -tiltAngle),
                halfCycle * 1.37f,
                Ease.InOutSine,
                cycles: -1,
                cycleMode: CycleMode.Yoyo);
        }

        if (microShakeStrength > 0.001f && visualPivot != null)
        {
            _shakeTween = Tween.ShakeLocalPosition(
                visualPivot,
                strength: new Vector3(microShakeStrength, microShakeStrength * 0.45f, microShakeStrength),
                duration: duration,
                frequency: microShakeFrequency,
                enableFalloff: false);
        }
    }

    private void HandleLidLanded()
    {
        _isFalling = false;
        _hasLanded = true;
        StopWobbleTweens();

        // Settle the fractured lid with a subtle damaged resting tilt
        Transform settleTarget = visualPivot != null ? visualPivot : transform;
        if (settleTarget != null)
        {
            Tween.LocalRotation(settleTarget, Quaternion.Euler(1.8f, 0f, -2.4f), 0.28f, Ease.OutBack);
            if (visualPivot != null)
                Tween.LocalPosition(visualPivot, _initialVisualLocalPos, 0.22f, Ease.OutQuad);
        }

        if (spawnLandingShockwave)
        {
            CombatSlashVfx.SpawnFinisherShockwave(transform.position + Vector3.up * 0.45f, landingVfxColor, 5.2f, 0.55f);
        }

        _riderTransform = null;
        _riderController = null;
        onLidLanded?.Invoke();
    }

    private void CaptureInitialState()
    {
        if (_initialCaptured) return;
        _initialCaptured = true;
        _initialPosition = transform.position;
        _initialRotation = transform.rotation;
        _lastPosition = _initialPosition;

        if (visualPivot != null)
        {
            _initialVisualLocalPos = visualPivot.localPosition;
            _initialVisualLocalRot = visualPivot.localRotation;
        }
    }

    private void StopWobbleTweens()
    {
        if (_tiltXTween.isAlive) _tiltXTween.Stop();
        if (_tiltZTween.isAlive) _tiltZTween.Stop();
        if (_shakeTween.isAlive) _shakeTween.Stop();
    }

    private void StopAllManagedTweens()
    {
        if (_fallTween.isAlive) _fallTween.Stop();
        StopWobbleTweens();
        Tween.StopAll(transform);
        if (visualPivot != null)
            Tween.StopAll(visualPivot);
    }
}

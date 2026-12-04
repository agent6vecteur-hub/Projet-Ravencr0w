using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Smooth third-person action camera with mouse/gamepad orbit, wall collision avoidance,
/// and seamless combat lock-on framing driven by TargetLockOn.
/// </summary>
public class ThirdPersonCamera : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform target;
    [SerializeField] private TargetLockOn targetLockOn;
    [SerializeField] private PlayerInput playerInput;

    [Header("Free-Look Orbit")]
    [SerializeField] private Vector3 followOffset = new Vector3(0f, 1.55f, 0f);
    [SerializeField] private float distance = 5.5f;
    [SerializeField] private float mouseSensitivity = 0.14f;
    [SerializeField] private float gamepadSensitivity = 160f;
    [SerializeField] private float minPitch = -22f;
    [SerializeField] private float maxPitch = 65f;
    [SerializeField] private float positionSmoothTime = 0.07f;
    [SerializeField] private float rotationSmoothSpeed = 14f;

    [Header("Lock-On Framing")]
    [SerializeField] private float lockOnDistance = 5.4f;
    [SerializeField] private float lockOnShoulderOffset = 0.7f;
    [SerializeField] private float lockOnHeightOffset = 0.45f;
    [SerializeField] private float lockOnPitchBias = 8f;
    [SerializeField] private float lockOnMinPitch = 5f;
    [SerializeField] private float lockOnMaxPitch = 40f;
    [SerializeField] private float lockOnBlendSpeed = 9f;

    [Header("Collision & Cursor")]
    [SerializeField] private LayerMask collisionLayers = 1; // Default layer
    [SerializeField] private float collisionRadius = 0.25f;
    [SerializeField] private float minCollisionDistance = 1.0f;
    [SerializeField] private bool lockCursorOnPlay = true;

    private InputAction _lookAction;
    private float _yaw;
    private float _pitch = 16f;
    private Vector3 _positionVelocity;
    private float _currentDistance;
    private float _shakeIntensity;

    public void AddShake(float intensity)
    {
        _shakeIntensity = Mathf.Clamp01(_shakeIntensity + intensity);
    }

    public void SetTarget(Transform newTarget, TargetLockOn newLockOn, PlayerInput newInput)
    {
        target = newTarget;
        targetLockOn = newLockOn;
        playerInput = newInput;
        _lookAction = (playerInput != null && playerInput.actions != null)
            ? playerInput.actions.FindAction("Look")
            : null;
        _lookAction?.Enable();
    }

    private void Awake()
    {
        if (target == null)
        {
            var movement = FindAnyObjectByType<PlayerMovement>();
            if (movement != null) target = movement.transform;
        }

        if (target != null)
        {
            if (targetLockOn == null) targetLockOn = target.GetComponent<TargetLockOn>();
            if (playerInput == null) playerInput = target.GetComponent<PlayerInput>();
        }

        if (playerInput != null && playerInput.actions != null)
        {
            _lookAction = playerInput.actions.FindAction("Look");
        }

        Vector3 euler = transform.eulerAngles;
        _yaw = euler.y;
        _pitch = euler.x > 180f ? euler.x - 360f : euler.x;
        _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
        _currentDistance = distance;
    }

    private void Start()
    {
        if (lockCursorOnPlay)
            SetCursorLocked(true);
    }

    private void Update()
    {
        if (!lockCursorOnPlay) return;

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            SetCursorLocked(false);
        }
        else if (Cursor.lockState != CursorLockMode.Locked &&
                 Mouse.current != null &&
                 Mouse.current.leftButton.wasPressedThisFrame)
        {
            SetCursorLocked(true);
        }
    }

    private void LateUpdate()
    {
        if (target == null) return;

        float dt = Time.deltaTime;
        Vector3 pivot = target.position + followOffset;

        if (targetLockOn != null && targetLockOn.IsLockedOn)
        {
            UpdateLockOnCamera(pivot, dt);
        }
        else
        {
            UpdateFreeLookCamera(pivot, dt);
        }

        if (_shakeIntensity > 0.001f)
        {
            Vector3 shakeOffset = Random.insideUnitSphere * (_shakeIntensity * 0.25f);
            transform.position += shakeOffset;
            _shakeIntensity = Mathf.Max(0f, _shakeIntensity - dt * 2.4f);
        }
    }

    private void UpdateFreeLookCamera(Vector3 pivot, float dt)
    {
        if (_lookAction != null && (!lockCursorOnPlay || Cursor.lockState == CursorLockMode.Locked))
        {
            Vector2 look = _lookAction.ReadValue<Vector2>();
            bool isGamepad = _lookAction.activeControl?.device is Gamepad;
            if (isGamepad)
            {
                _yaw += look.x * gamepadSensitivity * dt;
                _pitch -= look.y * gamepadSensitivity * dt;
            }
            else
            {
                _yaw += look.x * mouseSensitivity;
                _pitch -= look.y * mouseSensitivity;
            }
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
        }

        Quaternion desiredRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        float desiredDist = ResolveCollisionDistance(pivot, desiredRotation * Vector3.back, distance);
        _currentDistance = Mathf.Lerp(_currentDistance, desiredDist, 16f * dt);

        Vector3 desiredPosition = pivot + desiredRotation * new Vector3(0f, 0f, -_currentDistance);
        transform.position = Vector3.SmoothDamp(transform.position, desiredPosition, ref _positionVelocity, positionSmoothTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, desiredRotation, rotationSmoothSpeed * dt);
    }

    private void UpdateLockOnCamera(Vector3 pivot, float dt)
    {
        Vector3 enemyAim = targetLockOn.GetTargetAimPoint();
        Vector3 toEnemy = enemyAim - pivot;
        Vector3 flatToEnemy = new Vector3(toEnemy.x, 0f, toEnemy.z);

        if (flatToEnemy.sqrMagnitude > 0.01f)
        {
            float targetYaw = Mathf.Atan2(flatToEnemy.x, flatToEnemy.z) * Mathf.Rad2Deg;
            float horizDist = flatToEnemy.magnitude;
            float rawPitch = -Mathf.Atan2(toEnemy.y, horizDist) * Mathf.Rad2Deg + lockOnPitchBias;
            float targetPitch = Mathf.Clamp(rawPitch, lockOnMinPitch, lockOnMaxPitch);

            _yaw = Mathf.LerpAngle(_yaw, targetYaw, lockOnBlendSpeed * dt);
            _pitch = Mathf.Lerp(_pitch, targetPitch, lockOnBlendSpeed * dt);
        }

        Quaternion orbitRot = Quaternion.Euler(_pitch, _yaw, 0f);
        Vector3 shoulderOffset = orbitRot * new Vector3(lockOnShoulderOffset, lockOnHeightOffset, 0f);
        Vector3 anchor = pivot + shoulderOffset;

        float safeDist = ResolveCollisionDistance(anchor, orbitRot * Vector3.back, lockOnDistance);
        _currentDistance = Mathf.Lerp(_currentDistance, safeDist, 14f * dt);

        Vector3 desiredPosition = anchor + orbitRot * new Vector3(0f, 0f, -_currentDistance);
        transform.position = Vector3.SmoothDamp(transform.position, desiredPosition, ref _positionVelocity, positionSmoothTime);

        // Aim at a weighted point between the player and locked enemy so both stay framed
        Vector3 focusPoint = Vector3.Lerp(pivot, enemyAim, 0.68f);
        Vector3 lookDir = focusPoint - transform.position;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            Quaternion lookRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, lockOnBlendSpeed * dt);
        }
    }

    private float ResolveCollisionDistance(Vector3 origin, Vector3 direction, float maxDist)
    {
        if (Physics.SphereCast(origin, collisionRadius, direction, out RaycastHit hit, maxDist, collisionLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.root != target.root)
            {
                return Mathf.Clamp(hit.distance - 0.1f, minCollisionDistance, maxDist);
            }
        }
        return maxDist;
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}

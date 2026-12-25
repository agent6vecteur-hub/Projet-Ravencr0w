using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInput))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Caméra")]
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private TargetLockOn targetLockOn;

    [Header("Déplacement")]
    [SerializeField] private float walkSpeed = 1.5f;
    [SerializeField] private float sprintSpeed = 6.2f;
    [SerializeField] private float rotationSpeed = 12f;

    [Header("Saut & Gravité")]
    [SerializeField] private float jumpHeight = 2f;
    [SerializeField] private float gravity = -22f;

    [Header("Dash")]
    [SerializeField] private float dashSpeed = 22f;
    [SerializeField] private float dashDuration = 0.18f;
    [SerializeField] private float dashCooldown = 0.8f;
    [SerializeField] private float dashInvulnerabilityDuration = 0.24f;
    [SerializeField] private float knockbackDamping = 10f;
    [SerializeField] private float afterimageInterval = 0.052f;
    [SerializeField] private Color dashVfxColor = new Color(0.133f, 0.867f, 0.980f, 1f);

    private CharacterController _controller;
    private PlayerInput _playerInput;
    private PlayerHealth _playerHealth;
    private InputAction _moveAction;
    private InputAction _sprintAction;
    private InputAction _jumpAction;
    private InputAction _dashAction;

    private float _verticalVelocity;
    private bool _isDashing;
    private float _dashEndTime;
    private float _nextAfterimageTime;
    private float _lastDashTime = -10f;
    private Vector3 _dashDirection;
    private Vector3 _knockbackVelocity;
    private Vector3 _lungeVelocity;

    public bool IsDashing => _isDashing;
    public float WalkSpeed => walkSpeed;
    public float SprintSpeed => sprintSpeed;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        _playerInput = GetComponent<PlayerInput>();
        _playerHealth = GetComponent<PlayerHealth>();

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        if (targetLockOn == null)
            targetLockOn = GetComponent<TargetLockOn>();

        BindInputActions();
    }

    private void OnEnable()
    {
        BindInputActions();
    }

    private void BindInputActions()
    {
        if (_playerInput == null) _playerInput = GetComponent<PlayerInput>();
        if (_playerInput == null || _playerInput.actions == null) return;

        // FindAction sécurisé : ne crash pas si une action n'existe pas encore
        _moveAction = _playerInput.actions.FindAction("Move");
        _sprintAction = _playerInput.actions.FindAction("Sprint");
        _jumpAction = _playerInput.actions.FindAction("Jump");
        _dashAction = _playerInput.actions.FindAction("Dash");

        _moveAction?.Enable();
        _sprintAction?.Enable();
        _jumpAction?.Enable();
        _dashAction?.Enable();
    }

    private void Update()
    {
        if (_controller == null || !_controller.enabled)
            return;

        Vector2 input = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
        Vector3 moveDir = GetCameraRelativeDirection(input);

        // Gestion du Dash
        if (!_isDashing && _dashAction != null && _dashAction.WasPressedThisFrame() && Time.time >= _lastDashTime + dashCooldown)
        {
            StartDash(moveDir);
		PlayerHabitTracker.Instance?.RegisterDash();

        }

        Vector3 finalVelocity;

        if (_isDashing)
        {
            if (Time.time >= _dashEndTime)
            {
                _isDashing = false;
                finalVelocity = Vector3.zero;
            }
            else
            {
                // Dash bien sec sans gravité + hologram afterimages
                finalVelocity = _dashDirection * dashSpeed;
                if (Time.time >= _nextAfterimageTime)
                {
                    _nextAfterimageTime = Time.time + afterimageInterval;
                    CombatSlashVfx.SpawnDashAfterimage(transform, GetEffectiveDashColor(), 0.24f);
                }
            }
        }
        else
        {
            bool isGrounded = _controller.isGrounded;
            if (isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f; // Garde le perso collé aux pentes

            // Saut
            if (isGrounded && _jumpAction != null && _jumpAction.WasPressedThisFrame())
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

            _verticalVelocity += gravity * Time.deltaTime;

            // Vitesse marche / sprint
            bool isSprinting = _sprintAction != null && _sprintAction.IsPressed();
            float currentSpeed = isSprinting ? sprintSpeed : walkSpeed;

            // Rotation fluide : face à l'ennemi en Lock-On, sinon vers la direction de déplacement
            if (targetLockOn != null && targetLockOn.IsLockedOn)
            {
                Vector3 toTarget = targetLockOn.CurrentTarget.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.01f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(toTarget);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
                }
            }
            else if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
            }

            finalVelocity = moveDir * currentSpeed;
            finalVelocity.y = _verticalVelocity;
        }

        // Ajoute knockback et micro-lunge d'attaque proprement
        if (_knockbackVelocity.sqrMagnitude > 0.05f)
        {
            finalVelocity += _knockbackVelocity;
            _knockbackVelocity = Vector3.Lerp(_knockbackVelocity, Vector3.zero, knockbackDamping * Time.deltaTime);
        }
        if (_lungeVelocity.sqrMagnitude > 0.05f)
        {
            finalVelocity += _lungeVelocity;
            _lungeVelocity = Vector3.Lerp(_lungeVelocity, Vector3.zero, 14f * Time.deltaTime);
        }

        // Un seul Move() par frame pour une détection du sol 100% fiable
        _controller.Move(finalVelocity * Time.deltaTime);
    }

    public void ApplyKnockback(Vector3 knockback)
    {
        _knockbackVelocity = new Vector3(knockback.x, 0f, knockback.z);
    }

    public void ApplyAttackLunge(Vector3 direction, float force)
    {
        Vector3 flatDir = new Vector3(direction.x, 0f, direction.z);
        if (flatDir.sqrMagnitude > 0.001f)
            _lungeVelocity = flatDir.normalized * force;
    }

    private void StartDash(Vector3 moveDir)
    {
        _isDashing = true;
        _lastDashTime = Time.time;
        _dashEndTime = Time.time + dashDuration;
        _nextAfterimageTime = Time.time + afterimageInterval;
        _verticalVelocity = 0f;
        _dashDirection = moveDir.sqrMagnitude > 0.01f ? moveDir : transform.forward;
        transform.rotation = Quaternion.LookRotation(_dashDirection);
        _playerHealth?.GrantInvulnerability(dashInvulnerabilityDuration);

        Color fxColor = GetEffectiveDashColor();
        CombatSlashVfx.SpawnDashBurst(transform.position + Vector3.up * 0.95f, _dashDirection, fxColor);
        CombatSlashVfx.SpawnDashAfterimage(transform, fxColor, 0.28f);
    }

    private Color GetEffectiveDashColor()
    {
        if (GetComponent<SupportCombat>() != null)
            return new Color(0.18f, 0.96f, 0.64f, 1f);
        return dashVfxColor;
    }

    private Vector3 GetCameraRelativeDirection(Vector2 input)
    {
        if (input.sqrMagnitude < 0.01f) return Vector3.zero;

        Transform refCam = cameraTransform != null ? cameraTransform : transform;
        Vector3 forward = refCam.forward;
        Vector3 right = refCam.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        Vector3 dir = forward * input.y + right * input.x;
        return dir.sqrMagnitude > 1f ? dir.normalized : dir;
    }
}


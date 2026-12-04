using UnityEngine;

/// <summary>
/// Manages the active respawn checkpoint and handles player respawn for GlitchbornHUD.
/// </summary>
public class CheckpointManager : MonoBehaviour
{
    public static CheckpointManager Instance { get; private set; }

    [Header("References")]
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private CamiStealth camiStealth;
    [SerializeField] private Transform activeCheckpoint;

    private bool _hasCustomCheckpoint;
    private Vector3 _checkpointPosition;
    private Quaternion _checkpointRotation;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (playerHealth == null)
            playerHealth = FindAnyObjectByType<PlayerHealth>();

        if (camiStealth == null && playerHealth != null)
            camiStealth = playerHealth.GetComponent<CamiStealth>();

        if (activeCheckpoint != null)
        {
            _hasCustomCheckpoint = true;
            _checkpointPosition = activeCheckpoint.position;
            _checkpointRotation = activeCheckpoint.rotation;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void SetCheckpoint(Transform checkpoint)
    {
        if (checkpoint == null) return;
        activeCheckpoint = checkpoint;
        _hasCustomCheckpoint = true;
        _checkpointPosition = checkpoint.position;
        _checkpointRotation = checkpoint.rotation;
    }

    public void SetCheckpoint(Vector3 position, Quaternion rotation)
    {
        _hasCustomCheckpoint = true;
        _checkpointPosition = position;
        _checkpointRotation = rotation;
    }

    public void RespawnPlayer()
    {
        if (playerHealth == null)
            playerHealth = FindAnyObjectByType<PlayerHealth>();

        if (playerHealth != null)
        {
            playerHealth.Respawn();

            if (_hasCustomCheckpoint)
            {
                if (playerHealth.TryGetComponent<CharacterController>(out var cc))
                {
                    cc.enabled = false;
                    playerHealth.transform.SetPositionAndRotation(_checkpointPosition, _checkpointRotation);
                    cc.enabled = true;
                }
                else
                {
                    playerHealth.transform.SetPositionAndRotation(_checkpointPosition, _checkpointRotation);
                }
            }
        }

        if (camiStealth == null && playerHealth != null)
            camiStealth = playerHealth.GetComponent<CamiStealth>();

        if (camiStealth != null)
            camiStealth.ResetEnergy();
    }
}

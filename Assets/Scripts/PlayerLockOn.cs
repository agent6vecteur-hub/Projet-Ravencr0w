using UnityEngine;

/// <summary>
/// Adapter component exposing IsLocked and CurrentTarget for GlitchbornHUD
/// by forwarding to the project's existing TargetLockOn system.
/// </summary>
public class PlayerLockOn : MonoBehaviour
{
    [SerializeField] private TargetLockOn targetLockOn;

    public bool IsLocked => targetLockOn != null && targetLockOn.IsLockedOn;
    public Transform CurrentTarget => targetLockOn != null ? targetLockOn.CurrentTarget : null;

    private void Awake()
    {
        if (targetLockOn == null)
            targetLockOn = GetComponent<TargetLockOn>();
    }
}

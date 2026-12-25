using UnityEngine;

/// <summary>
/// Dynamically swaps the 3D weapon model held in a character's RightHand bone
/// whenever their equipped Primary Weapon changes in PlayerInventory.
/// For two-handed rifle classes (Rifle 1 variants whose barrel points along -Z),
/// smoothly aligns the rifle from RightHand through LeftHand in LateUpdate so
/// the grip sits in the right palm, the foregrip rests in the left hand, and the scope stays upright.
/// </summary>
[DefaultExecutionOrder(25)]
public class CharacterWeaponVisuals : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private Animator targetAnimator;
    [SerializeField] private GameObject fallbackWeaponObject;

    [Header("Two-Handed Rifle Alignment")]
    [SerializeField] private bool enableTwoHandRifleAlignment = true;
    [SerializeField] private float maxTwoHandSpan = 0.56f;
    [SerializeField] private Vector3 twoHandGripOffset = new Vector3(0.01f, 0.02f, 0.02f);

    private Transform _rightHandBone;
    private Transform _leftHandBone;
    private GameObject _activeVisualInstance;
    private ItemData _displayedItem;
    private bool _isCurrentRifle;

    private void Awake()
    {
        if (inventory == null) inventory = GetComponent<PlayerInventory>();
        if (targetAnimator == null) targetAnimator = GetComponentInChildren<Animator>(true);
        ResolveBonesAndFallback();
    }

    private void OnEnable()
    {
        if (inventory != null)
            inventory.OnInventoryChanged += RefreshEquippedWeaponVisual;
        RefreshEquippedWeaponVisual();
    }

    private void OnDisable()
    {
        if (inventory != null)
            inventory.OnInventoryChanged -= RefreshEquippedWeaponVisual;
    }

    private void OnDestroy()
    {
        ClearActiveVisual();
    }

    private void LateUpdate()
    {
        if (_activeVisualInstance == null || _rightHandBone == null)
            return;

        if (!enableTwoHandRifleAlignment || !_isCurrentRifle || _leftHandBone == null)
            return;

        Vector3 rightPos = _rightHandBone.position;
        Vector3 leftPos = _leftHandBone.position;
        Vector3 toLeft = leftPos - rightPos;
        float dist = toLeft.magnitude;

        if (dist > 0.08f && dist < maxTwoHandSpan)
        {
            // Rifle 1.fbx barrel points along -Z and scope points along +Y
            Vector3 barrelDir = toLeft / dist;
            Vector3 upHint = transform.up;
            // Ensure upHint is not parallel to barrelDir
            if (Mathf.Abs(Vector3.Dot(barrelDir, upHint)) > 0.92f)
                upHint = transform.forward;

            Quaternion worldRot = Quaternion.LookRotation(-barrelDir, upHint);
            _activeVisualInstance.transform.rotation = worldRot;
            _activeVisualInstance.transform.position = rightPos + worldRot * twoHandGripOffset;
        }
        else if (_displayedItem != null)
        {
            // Single-hand relaxed hold fallback
            float parentScale = Mathf.Max(0.001f, _rightHandBone.lossyScale.x);
            _activeVisualInstance.transform.localPosition = _displayedItem.equipLocalPosition / parentScale;
            _activeVisualInstance.transform.localRotation = Quaternion.Euler(_displayedItem.equipLocalEuler);
        }
    }

    public void RefreshEquippedWeaponVisual()
    {
        ResolveBonesAndFallback();
        ItemData activeWeapon = GetActiveEquippedWeapon();
        if (activeWeapon == _displayedItem && (_activeVisualInstance != null || activeWeapon == null || activeWeapon.equippedVisualPrefab == null))
            return;

        _displayedItem = activeWeapon;
        _isCurrentRifle = activeWeapon != null && (ItemData.IsRifleClass(activeWeapon.weaponClass) || activeWeapon.weaponClass == WeaponClass.SMG);
        ClearActiveVisual();

        if (activeWeapon != null && activeWeapon.equippedVisualPrefab != null && _rightHandBone != null)
        {
            if (fallbackWeaponObject != null)
                fallbackWeaponObject.SetActive(false);

            _activeVisualInstance = Instantiate(activeWeapon.equippedVisualPrefab, _rightHandBone, false);
            _activeVisualInstance.name = $"Equipped_{activeWeapon.weaponClass}";

            float parentScale = Mathf.Max(0.001f, _rightHandBone.lossyScale.x);
            float invScale = 1f / parentScale;

            _activeVisualInstance.transform.localPosition = activeWeapon.equipLocalPosition * invScale;
            _activeVisualInstance.transform.localRotation = Quaternion.Euler(activeWeapon.equipLocalEuler);
            _activeVisualInstance.transform.localScale = Vector3.Scale(activeWeapon.equipLocalScale, Vector3.one * invScale);

            int targetLayer = ResolveBodyRenderLayer();
            SetLayerRecursive(_activeVisualInstance, targetLayer);
        }
        else
        {
            if (fallbackWeaponObject != null)
                fallbackWeaponObject.SetActive(true);
        }
    }

    private ItemData GetActiveEquippedWeapon()
    {
        if (inventory == null) return null;

        ItemData firstWithVisual = null;
        ItemData firstAny = null;
        for (int i = 0; i < PlayerInventory.WeaponSlotCount; i++)
        {
            ItemData wep = inventory.GetSlot(InventorySlotGroup.Weapon, i);
            if (wep == null) continue;
            if (firstAny == null) firstAny = wep;
            if (wep.equippedVisualPrefab != null)
            {
                if (ItemData.IsRifleClass(wep.weaponClass))
                    return wep;
                if (firstWithVisual == null)
                    firstWithVisual = wep;
            }
        }
        return firstWithVisual != null ? firstWithVisual : firstAny;
    }

    private void ResolveBonesAndFallback()
    {
        if (targetAnimator == null)
            targetAnimator = GetComponentInChildren<Animator>(true);

        if (targetAnimator != null && targetAnimator.isHuman)
        {
            if (_rightHandBone == null)
                _rightHandBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            if (_leftHandBone == null)
                _leftHandBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
        }

        if (fallbackWeaponObject == null && _rightHandBone != null)
        {
            Transform pulse = _rightHandBone.Find("PulseBlaster");
            if (pulse != null) fallbackWeaponObject = pulse.gameObject;
        }
    }

    private int ResolveBodyRenderLayer()
    {
        SkinnedMeshRenderer smr = GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (smr != null) return smr.gameObject.layer;
        return _rightHandBone != null ? _rightHandBone.gameObject.layer : gameObject.layer;
    }

    private void ClearActiveVisual()
    {
        if (_activeVisualInstance != null)
        {
            Destroy(_activeVisualInstance);
            _activeVisualInstance = null;
        }
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        Transform t = go.transform;
        for (int i = 0; i < t.childCount; i++)
            SetLayerRecursive(t.GetChild(i).gameObject, layer);
    }
}

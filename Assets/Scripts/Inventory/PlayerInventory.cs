using System;
using UnityEngine;

/// <summary>
/// Holds the player's equipped Armor (4), Weapons (3), Capacities (4), and Backpack storage (12).
/// Every slot initializes empty (null) by default.
/// </summary>
public class PlayerInventory : MonoBehaviour
{
    public const int ArmorSlotCount = 4;     // Head, Chest, Arms, Legs
    public const int WeaponSlotCount = 3;    // Primary, Secondary, Sidearm
    public const int CapacitySlotCount = 4;  // Capacity 1..4
    public const int BackpackSlotCount = 12; // 4x3 storage grid

    [Header("Character Ownership")]
    [SerializeField] private EquipOwnerRestriction characterOwner = EquipOwnerRestriction.Any;

    [Header("Equipped Armor (Empty by default)")]
    [SerializeField] private ItemData[] armorSlots = new ItemData[ArmorSlotCount];

    [Header("Equipped Weapons (Empty by default)")]
    [SerializeField] private ItemData[] weaponSlots = new ItemData[WeaponSlotCount];

    [Header("Equipped Capacities (Empty by default)")]
    [SerializeField] private ItemData[] capacitySlots = new ItemData[CapacitySlotCount];

    [Header("Backpack Storage (Empty by default)")]
    [SerializeField] private ItemData[] backpackSlots = new ItemData[BackpackSlotCount];

    public EquipOwnerRestriction CharacterOwner => ResolveCharacterOwner();

    public event Action OnInventoryChanged;

    private void Awake()
    {
        EnsureSlotArraySizes();
        if (characterOwner == EquipOwnerRestriction.Any)
            characterOwner = ResolveCharacterOwner();
    }

    private void OnValidate()
    {
        EnsureSlotArraySizes();
    }

    private void EnsureSlotArraySizes()
    {
        if (armorSlots == null || armorSlots.Length != ArmorSlotCount)
            Array.Resize(ref armorSlots, ArmorSlotCount);
        if (weaponSlots == null || weaponSlots.Length != WeaponSlotCount)
            Array.Resize(ref weaponSlots, WeaponSlotCount);
        if (capacitySlots == null || capacitySlots.Length != CapacitySlotCount)
            Array.Resize(ref capacitySlots, CapacitySlotCount);
        if (backpackSlots == null || backpackSlots.Length != BackpackSlotCount)
            Array.Resize(ref backpackSlots, BackpackSlotCount);
    }

    public ItemData GetSlot(InventorySlotGroup group, int index)
    {
        ItemData[] array = GetArrayFor(group);
        if (array == null || index < 0 || index >= array.Length) return null;
        return array[index];
    }

    public int GetSlotCount(InventorySlotGroup group)
    {
        return group switch
        {
            InventorySlotGroup.Armor => ArmorSlotCount,
            InventorySlotGroup.Weapon => WeaponSlotCount,
            InventorySlotGroup.Capacity => CapacitySlotCount,
            InventorySlotGroup.Backpack => BackpackSlotCount,
            _ => 0
        };
    }

    public static string GetSlotLabel(InventorySlotGroup group, int index)
    {
        return group switch
        {
            InventorySlotGroup.Armor => index switch
            {
                0 => "HEAD",
                1 => "CHEST",
                2 => "ARMS",
                3 => "LEGS",
                _ => $"ARMOR {index + 1}"
            },
            InventorySlotGroup.Weapon => index switch
            {
                0 => "PRIMARY",
                1 => "SECONDARY",
                2 => "SIDEARM",
                _ => $"WEAPON {index + 1}"
            },
            InventorySlotGroup.Capacity => $"CAP 0{index + 1}",
            InventorySlotGroup.Backpack => $"SLOT {index + 1:00}",
            _ => "SLOT"
        };
    }

    public bool CanPlaceInSlot(ItemData item, InventorySlotGroup group, int index)
    {
        if (item == null) return true;

        if (group != InventorySlotGroup.Backpack && !item.CanBeEquippedBy(ResolveCharacterOwner()))
            return false;

        return group switch
        {
            InventorySlotGroup.Backpack => index >= 0 && index < BackpackSlotCount,
            InventorySlotGroup.Armor => item.category == ItemCategory.Armor && (int)item.armorSlot == index,
            InventorySlotGroup.Weapon => item.category == ItemCategory.Weapon && index >= 0 && index < WeaponSlotCount,
            InventorySlotGroup.Capacity => item.category == ItemCategory.Capacity && index >= 0 && index < CapacitySlotCount,
            _ => false
        };
    }

    public bool CanEquipItem(ItemData item)
    {
        if (item == null || item.category == ItemCategory.Material) return false;
        return item.CanBeEquippedBy(ResolveCharacterOwner());
    }

    private EquipOwnerRestriction ResolveCharacterOwner()
    {
        if (characterOwner != EquipOwnerRestriction.Any)
            return characterOwner;

        if (GetComponent<SupportCombat>() != null || gameObject.name.Contains("Support"))
            return EquipOwnerRestriction.CamiOnly;

        if (GetComponent<PlayerCombat>() != null || gameObject.name == "Player")
            return EquipOwnerRestriction.RavenOnly;

        return EquipOwnerRestriction.Any;
    }

    public bool AddItemToBackpack(ItemData item)
    {
        if (item == null) return false;
        EnsureSlotArraySizes();

        for (int i = 0; i < backpackSlots.Length; i++)
        {
            if (backpackSlots[i] == null)
            {
                backpackSlots[i] = item;
                OnInventoryChanged?.Invoke();
                return true;
            }
        }
        return false;
    }

    public bool TryAutoEquipFromBackpack(int backpackIndex)
    {
        ItemData item = GetSlot(InventorySlotGroup.Backpack, backpackIndex);
        if (item == null) return false;
        if (!item.CanBeEquippedBy(ResolveCharacterOwner())) return false;

        if (item.category == ItemCategory.Armor)
        {
            int targetIdx = (int)item.armorSlot;
            SwapSlots(InventorySlotGroup.Backpack, backpackIndex, InventorySlotGroup.Armor, targetIdx);
            return true;
        }

        if (item.category == ItemCategory.Weapon)
        {
            int targetIdx = FindFirstEmptyOrZero(weaponSlots);
            SwapSlots(InventorySlotGroup.Backpack, backpackIndex, InventorySlotGroup.Weapon, targetIdx);
            return true;
        }

        if (item.category == ItemCategory.Capacity)
        {
            int targetIdx = FindFirstEmptyOrZero(capacitySlots);
            SwapSlots(InventorySlotGroup.Backpack, backpackIndex, InventorySlotGroup.Capacity, targetIdx);
            return true;
        }

        return false;
    }

    public bool TryUnequipToBackpack(InventorySlotGroup group, int slotIndex)
    {
        if (group == InventorySlotGroup.Backpack) return false;
        ItemData equipped = GetSlot(group, slotIndex);
        if (equipped == null) return false;

        for (int i = 0; i < backpackSlots.Length; i++)
        {
            if (backpackSlots[i] == null)
            {
                backpackSlots[i] = equipped;
                GetArrayFor(group)[slotIndex] = null;
                OnInventoryChanged?.Invoke();
                return true;
            }
        }
        return false;
    }

    public bool SwapSlots(InventorySlotGroup groupA, int indexA, InventorySlotGroup groupB, int indexB)
    {
        ItemData[] arrA = GetArrayFor(groupA);
        ItemData[] arrB = GetArrayFor(groupB);
        if (arrA == null || arrB == null) return false;
        if (indexA < 0 || indexA >= arrA.Length || indexB < 0 || indexB >= arrB.Length) return false;

        ItemData itemA = arrA[indexA];
        ItemData itemB = arrB[indexB];

        if (!CanPlaceInSlot(itemA, groupB, indexB) || !CanPlaceInSlot(itemB, groupA, indexA))
            return false;

        arrA[indexA] = itemB;
        arrB[indexB] = itemA;
        OnInventoryChanged?.Invoke();
        return true;
    }

    private ItemData[] GetArrayFor(InventorySlotGroup group)
    {
        EnsureSlotArraySizes();
        return group switch
        {
            InventorySlotGroup.Armor => armorSlots,
            InventorySlotGroup.Weapon => weaponSlots,
            InventorySlotGroup.Capacity => capacitySlots,
            InventorySlotGroup.Backpack => backpackSlots,
            _ => null
        };
    }

    private static int FindFirstEmptyOrZero(ItemData[] slots)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null) return i;
        }
        return 0;
    }
}

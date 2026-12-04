using UnityEngine;

public enum ItemCategory
{
    Armor,
    Weapon,
    Capacity,
    Material
}

public enum ArmorSlotType
{
    Head = 0,
    Chest = 1,
    Arms = 2,
    Legs = 3
}

public enum InventorySlotGroup
{
    Armor,
    Weapon,
    Capacity,
    Backpack
}

/// <summary>
/// ScriptableObject definition for any Glitchborn equippable or storable item
/// (Armor, Weapon, Capacity, or Open-World Material).
/// </summary>
[CreateAssetMenu(fileName = "NewItem", menuName = "Glitchborn/Inventory Item")]
public class ItemData : ScriptableObject
{
    [Header("Identity")]
    public string itemId;
    public string displayName;
    [TextArea(2, 4)]
    public string description;
    public Sprite icon;

    [Header("Classification")]
    public ItemCategory category = ItemCategory.Weapon;
    public ArmorSlotType armorSlot = ArmorSlotType.Chest;

    [Header("Stats")]
    public float bonusDamage;
    public float bonusArmor;
    public float bonusMaxHealth;
    public float cooldownSeconds;
}

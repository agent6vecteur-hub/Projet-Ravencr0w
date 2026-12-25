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

public enum EquipOwnerRestriction
{
    Any = 0,
    RavenOnly = 1,
    CamiOnly = 2
}

public enum WeaponClass
{
    None = 0,

    // Raven-only Melee Blade Classes
    ClassicSword = 1,
    LongSword = 2,
    Dagger = 3,
    Katana = 4,

    // Cami-only Gun-Based Classes
    Pistol = 100,
    Revolver = 101,
    SMG = 102,
    AssaultRifle = 103,
    Shotgun = 104,
    SniperRifle = 105,
    BurstCarbine = 106,
    PlasmaCannon = 107,
    Railgun = 108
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
    public WeaponClass weaponClass = WeaponClass.None;
    public EquipOwnerRestriction ownerRestriction = EquipOwnerRestriction.Any;

    [Header("Stats")]
    public float bonusDamage;
    public float bonusArmor;
    public float bonusMaxHealth;
    public float cooldownSeconds;

    [Header("Weapon Class Profile")]
    public float attackSpeedMultiplier = 1f;
    public float effectiveRange = 2.5f;
    public int projectilesPerShot = 1;
    public int burstCount = 1;

    [Header("3D Equipped Visual")]
    public GameObject equippedVisualPrefab;
    public Vector3 equipLocalPosition = new Vector3(0.02f, 0.08f, 0.04f);
    public Vector3 equipLocalEuler = new Vector3(0f, 90f, -90f);
    public Vector3 equipLocalScale = Vector3.one;

    /// <summary>
    /// Resolves the effective character restriction: all sword/blade classes are strictly Raven-only,
    /// and all gun-based classes are strictly Cami-only.
    /// </summary>
    public EquipOwnerRestriction GetEffectiveOwnerRestriction()
    {
        if (category == ItemCategory.Weapon)
        {
            if (IsRavenBladeClass(weaponClass)) return EquipOwnerRestriction.RavenOnly;
            if (IsCamiGunClass(weaponClass)) return EquipOwnerRestriction.CamiOnly;
        }
        return ownerRestriction;
    }

    public bool CanBeEquippedBy(EquipOwnerRestriction characterOwner)
    {
        EquipOwnerRestriction required = GetEffectiveOwnerRestriction();
        if (required == EquipOwnerRestriction.Any || characterOwner == EquipOwnerRestriction.Any)
            return true;
        return required == characterOwner;
    }

    public static bool IsRavenBladeClass(WeaponClass wc)
    {
        return wc == WeaponClass.ClassicSword
            || wc == WeaponClass.LongSword
            || wc == WeaponClass.Dagger
            || wc == WeaponClass.Katana;
    }

    public static bool IsCamiGunClass(WeaponClass wc)
    {
        return wc == WeaponClass.Pistol
            || wc == WeaponClass.Revolver
            || wc == WeaponClass.SMG
            || wc == WeaponClass.AssaultRifle
            || wc == WeaponClass.Shotgun
            || wc == WeaponClass.SniperRifle
            || wc == WeaponClass.BurstCarbine
            || wc == WeaponClass.PlasmaCannon
            || wc == WeaponClass.Railgun;
    }

    public static bool IsRifleClass(WeaponClass wc)
    {
        return wc == WeaponClass.AssaultRifle
            || wc == WeaponClass.SniperRifle
            || wc == WeaponClass.BurstCarbine
            || wc == WeaponClass.Railgun;
    }

    public string GetWeaponClassDisplayName()
    {
        return weaponClass switch
        {
            WeaponClass.ClassicSword => "CLASSIC SWORD",
            WeaponClass.LongSword => "LONG SWORD",
            WeaponClass.Dagger => "DAGGER",
            WeaponClass.Katana => "KATANA",
            WeaponClass.Pistol => "PISTOL",
            WeaponClass.Revolver => "REVOLVER",
            WeaponClass.SMG => "SMG",
            WeaponClass.AssaultRifle => "ASSAULT RIFLE",
            WeaponClass.Shotgun => "SHOTGUN",
            WeaponClass.SniperRifle => "SNIPER RIFLE",
            WeaponClass.BurstCarbine => "BURST CARBINE",
            WeaponClass.PlasmaCannon => "PLASMA CANNON",
            WeaponClass.Railgun => "RAILGUN",
            _ => "WEAPON"
        };
    }

    public string GetOwnerTag()
    {
        return GetEffectiveOwnerRestriction() switch
        {
            EquipOwnerRestriction.RavenOnly => "RAVEN ONLY",
            EquipOwnerRestriction.CamiOnly => "CAMI ONLY",
            _ => string.Empty
        };
    }
}

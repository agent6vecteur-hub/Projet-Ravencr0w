using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// Controls the Glitchborn UI Toolkit Inventory screen (toggled with 'I' or Gamepad Select).
/// Displays empty-by-default slots for Armor (4), Weapons (3), Capacities (4), and Backpack (12),
/// unlocks the cursor while open, and pauses player camera/combat input cleanly.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class InventoryUIController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerInventory playerInventory;
    [SerializeField] private PlayerInput playerInput;
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private PlayerCombat playerCombat;
    [SerializeField] private SupportCombat supportCombat;
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private ThirdPersonCamera thirdPersonCamera;

    public bool IsOpen { get; private set; }

    private UIDocument _document;
    private InputAction _inventoryAction;

    private VisualElement _backdrop;
    private Button _closeButton;

    private VisualElement _armorGrid;
    private VisualElement _weaponGrid;
    private VisualElement _capacityGrid;
    private VisualElement _backpackGrid;

    private Label _armorCount;
    private Label _weaponCount;
    private Label _capacityCount;
    private Label _backpackCount;

    private Label _detailsTitle;
    private Label _detailsMeta;
    private Label _detailsDesc;
    private Button _equipActionButton;

    private struct SlotView
    {
        public InventorySlotGroup Group;
        public int Index;
        public VisualElement Root;
        public Image Icon;
        public Label NameLabel;
    }

    private readonly List<SlotView> _slotViews = new List<SlotView>(24);
    private bool _hasSelection;
    private InventorySlotGroup _selectedGroup;
    private int _selectedIndex;

    private void Awake()
    {
        _document = GetComponent<UIDocument>();

        if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInventory>();
        if (playerInput == null) playerInput = FindAnyObjectByType<PlayerInput>();
        if (playerMovement == null) playerMovement = FindAnyObjectByType<PlayerMovement>();
        if (playerCombat == null) playerCombat = FindAnyObjectByType<PlayerCombat>();
        if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
        if (thirdPersonCamera == null) thirdPersonCamera = FindAnyObjectByType<ThirdPersonCamera>();

        if (playerInput != null && playerInput.actions != null)
            _inventoryAction = playerInput.actions.FindAction("Inventory");
    }

    private void OnEnable()
    {
        BuildUI();
        if (playerInventory != null)
            playerInventory.OnInventoryChanged += RefreshAllSlots;
        RefreshAllSlots();

        // Hide overlay initially without interfering with gameplay script startup order
        IsOpen = false;
        if (_backdrop != null)
            _backdrop.AddToClassList("inv-hidden");
    }

    private void OnDisable()
    {
        if (playerInventory != null)
            playerInventory.OnInventoryChanged -= RefreshAllSlots;
        if (_closeButton != null)
            _closeButton.clicked -= HandleCloseClicked;
        if (_equipActionButton != null)
            _equipActionButton.clicked -= HandleEquipActionClicked;
    }

    private void Update()
    {
        bool togglePressed = (_inventoryAction != null && _inventoryAction.WasPressedThisFrame())
                             || (Keyboard.current != null && Keyboard.current.iKey.wasPressedThisFrame);

        if (togglePressed)
        {
            SetOpen(!IsOpen);
            return;
        }

        if (IsOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            SetOpen(false);
        }
    }

    public void SetOpen(bool open)
    {
        IsOpen = open;

        if (_backdrop != null)
            _backdrop.EnableInClassList("inv-hidden", !open);

        if (open)
        {
            RefreshAllSlots();
            SetGameplayControlsEnabled(false);
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }
        else
        {
            SetGameplayControlsEnabled(true);
            UnityEngine.Cursor.lockState = CursorLockMode.Locked;
            UnityEngine.Cursor.visible = false;
        }
    }

    private void SetGameplayControlsEnabled(bool enabled)
    {
        bool playerAlive = playerHealth == null || !playerHealth.IsDead;

        if (playerMovement != null)
            playerMovement.enabled = enabled && playerAlive;
        if (playerCombat != null)
            playerCombat.enabled = enabled && playerAlive;
        if (supportCombat != null)
            supportCombat.enabled = enabled && playerAlive;
        if (thirdPersonCamera != null)
            thirdPersonCamera.enabled = enabled;
    }

    public void SetActiveCharacter(GameObject activeGo)
    {
        if (activeGo == null) return;

        if (playerInventory != null)
            playerInventory.OnInventoryChanged -= RefreshAllSlots;

        playerInventory = activeGo.GetComponent<PlayerInventory>();
        playerInput = activeGo.GetComponent<PlayerInput>();
        playerMovement = activeGo.GetComponent<PlayerMovement>();
        playerCombat = activeGo.GetComponent<PlayerCombat>();
        supportCombat = activeGo.GetComponent<SupportCombat>();
        playerHealth = activeGo.GetComponent<PlayerHealth>();

        _inventoryAction = (playerInput != null && playerInput.actions != null)
            ? playerInput.actions.FindAction("Inventory")
            : null;

        if (playerInventory != null)
            playerInventory.OnInventoryChanged += RefreshAllSlots;

        RefreshAllSlots();
    }

    private void BuildUI()
    {
        if (_document == null || _document.rootVisualElement == null) return;
        VisualElement root = _document.rootVisualElement;

        _backdrop = root.Q<VisualElement>("InventoryBackdrop");
        _closeButton = root.Q<Button>("CloseButton");
        _armorGrid = root.Q<VisualElement>("ArmorGrid");
        _weaponGrid = root.Q<VisualElement>("WeaponGrid");
        _capacityGrid = root.Q<VisualElement>("CapacityGrid");
        _backpackGrid = root.Q<VisualElement>("BackpackGrid");

        _armorCount = root.Q<Label>("ArmorCount");
        _weaponCount = root.Q<Label>("WeaponCount");
        _capacityCount = root.Q<Label>("CapacityCount");
        _backpackCount = root.Q<Label>("BackpackCount");

        _detailsTitle = root.Q<Label>("DetailsTitle");
        _detailsMeta = root.Q<Label>("DetailsMeta");
        _detailsDesc = root.Q<Label>("DetailsDesc");
        _equipActionButton = root.Q<Button>("EquipActionButton");

        if (_closeButton != null)
        {
            _closeButton.clicked -= HandleCloseClicked;
            _closeButton.clicked += HandleCloseClicked;
        }

        if (_equipActionButton != null)
        {
            _equipActionButton.clicked -= HandleEquipActionClicked;
            _equipActionButton.clicked += HandleEquipActionClicked;
        }

        _slotViews.Clear();
        BuildSlotGroup(_armorGrid, InventorySlotGroup.Armor, PlayerInventory.ArmorSlotCount, null);
        BuildSlotGroup(_weaponGrid, InventorySlotGroup.Weapon, PlayerInventory.WeaponSlotCount, "inv-slot--weapon");
        BuildSlotGroup(_capacityGrid, InventorySlotGroup.Capacity, PlayerInventory.CapacitySlotCount, null);
        BuildSlotGroup(_backpackGrid, InventorySlotGroup.Backpack, PlayerInventory.BackpackSlotCount, "inv-slot--backpack");
    }

    private void BuildSlotGroup(VisualElement container, InventorySlotGroup group, int count, string extraClass)
    {
        if (container == null) return;
        container.Clear();

        for (int i = 0; i < count; i++)
        {
            int capturedIndex = i;
            var slotEl = new VisualElement();
            slotEl.AddToClassList("inv-slot");
            if (!string.IsNullOrEmpty(extraClass))
                slotEl.AddToClassList(extraClass);

            var tagLabel = new Label(PlayerInventory.GetSlotLabel(group, i));
            tagLabel.AddToClassList("inv-slot-tag");

            var icon = new Image { scaleMode = ScaleMode.ScaleToFit };
            icon.AddToClassList("inv-slot-icon");
            icon.AddToClassList("inv-hidden");

            var nameLabel = new Label("EMPTY");
            nameLabel.AddToClassList("inv-slot-name");

            slotEl.Add(tagLabel);
            slotEl.Add(icon);
            slotEl.Add(nameLabel);

            slotEl.RegisterCallback<ClickEvent>(_ => SelectSlot(group, capturedIndex));
            container.Add(slotEl);

            _slotViews.Add(new SlotView
            {
                Group = group,
                Index = i,
                Root = slotEl,
                Icon = icon,
                NameLabel = nameLabel
            });
        }
    }

    private void RefreshAllSlots()
    {
        int armorFilled = 0;
        int weaponFilled = 0;
        int capacityFilled = 0;
        int backpackFilled = 0;

        for (int i = 0; i < _slotViews.Count; i++)
        {
            SlotView view = _slotViews[i];
            ItemData item = playerInventory != null ? playerInventory.GetSlot(view.Group, view.Index) : null;
            bool occupied = item != null;

            if (occupied)
            {
                switch (view.Group)
                {
                    case InventorySlotGroup.Armor: armorFilled++; break;
                    case InventorySlotGroup.Weapon: weaponFilled++; break;
                    case InventorySlotGroup.Capacity: capacityFilled++; break;
                    case InventorySlotGroup.Backpack: backpackFilled++; break;
                }
            }

            view.Root.EnableInClassList("inv-slot--filled", occupied);
            view.Root.EnableInClassList("inv-slot--selected", _hasSelection && _selectedGroup == view.Group && _selectedIndex == view.Index);

            if (occupied && item.icon != null)
            {
                view.Icon.sprite = item.icon;
                view.Icon.RemoveFromClassList("inv-hidden");
            }
            else
            {
                view.Icon.sprite = null;
                view.Icon.AddToClassList("inv-hidden");
            }

            view.NameLabel.text = occupied
                ? (string.IsNullOrWhiteSpace(item.displayName) ? item.name : item.displayName)
                : "EMPTY";
        }

        if (_armorCount != null) _armorCount.text = $"{armorFilled} / {PlayerInventory.ArmorSlotCount}";
        if (_weaponCount != null) _weaponCount.text = $"{weaponFilled} / {PlayerInventory.WeaponSlotCount}";
        if (_capacityCount != null) _capacityCount.text = $"{capacityFilled} / {PlayerInventory.CapacitySlotCount}";
        if (_backpackCount != null) _backpackCount.text = $"{backpackFilled} / {PlayerInventory.BackpackSlotCount}";

        RefreshInspector();
    }

    private void SelectSlot(InventorySlotGroup group, int index)
    {
        _hasSelection = true;
        _selectedGroup = group;
        _selectedIndex = index;
        RefreshAllSlots();
    }

    private void RefreshInspector()
    {
        if (!_hasSelection)
        {
            if (_detailsTitle != null) _detailsTitle.text = "SELECT A SLOT";
            if (_detailsMeta != null) _detailsMeta.text = "All slots start empty";
            if (_detailsDesc != null) _detailsDesc.text = "Click any Armor, Weapon, Capacity, or Backpack slot to inspect or equip looted items.";
            _equipActionButton?.AddToClassList("inv-hidden");
            return;
        }

        string slotLabel = PlayerInventory.GetSlotLabel(_selectedGroup, _selectedIndex);
        ItemData item = playerInventory != null ? playerInventory.GetSlot(_selectedGroup, _selectedIndex) : null;

        if (item == null)
        {
            if (_detailsTitle != null) _detailsTitle.text = $"EMPTY — {slotLabel}";
            if (_detailsMeta != null) _detailsMeta.text = GetExpectedTypeHint(_selectedGroup, _selectedIndex);
            if (_detailsDesc != null) _detailsDesc.text = "Nothing equipped in this slot yet.";
            _equipActionButton?.AddToClassList("inv-hidden");
            return;
        }

        if (_detailsTitle != null)
            _detailsTitle.text = string.IsNullOrWhiteSpace(item.displayName) ? item.name : item.displayName;

        if (_detailsMeta != null)
            _detailsMeta.text = $"{item.category}  •  {slotLabel}";

        if (_detailsDesc != null)
        {
            string stats = BuildStatsSummary(item);
            string desc = string.IsNullOrWhiteSpace(item.description) ? "No description." : item.description;
            _detailsDesc.text = string.IsNullOrEmpty(stats) ? desc : $"{desc}\n{stats}";
        }

        if (_equipActionButton != null)
        {
            bool canEquip = _selectedGroup == InventorySlotGroup.Backpack && item.category != ItemCategory.Material;
            bool canUnequip = _selectedGroup != InventorySlotGroup.Backpack;

            if (canEquip)
            {
                _equipActionButton.text = "EQUIP ITEM";
                _equipActionButton.RemoveFromClassList("inv-hidden");
            }
            else if (canUnequip)
            {
                _equipActionButton.text = "UNEQUIP TO BACKPACK";
                _equipActionButton.RemoveFromClassList("inv-hidden");
            }
            else
            {
                _equipActionButton.AddToClassList("inv-hidden");
            }
        }
    }

    private void HandleCloseClicked()
    {
        SetOpen(false);
    }

    private void HandleEquipActionClicked()
    {
        if (!_hasSelection || playerInventory == null) return;

        if (_selectedGroup == InventorySlotGroup.Backpack)
            playerInventory.TryAutoEquipFromBackpack(_selectedIndex);
        else
            playerInventory.TryUnequipToBackpack(_selectedGroup, _selectedIndex);
    }

    private static string GetExpectedTypeHint(InventorySlotGroup group, int index)
    {
        return group switch
        {
            InventorySlotGroup.Armor => $"Accepts: Armor ({(ArmorSlotType)index})",
            InventorySlotGroup.Weapon => "Accepts: Weapon",
            InventorySlotGroup.Capacity => "Accepts: Capacity / Active Skill",
            _ => "Accepts: Any looted item"
        };
    }

    private static string BuildStatsSummary(ItemData item)
    {
        var parts = new List<string>(4);
        if (item.bonusDamage != 0f) parts.Add($"+{item.bonusDamage:0} DMG");
        if (item.bonusArmor != 0f) parts.Add($"+{item.bonusArmor:0} ARMOR");
        if (item.bonusMaxHealth != 0f) parts.Add($"+{item.bonusMaxHealth:0} HP");
        if (item.cooldownSeconds > 0f) parts.Add($"{item.cooldownSeconds:0.0}s CD");
        return string.Join("  |  ", parts);
    }
}

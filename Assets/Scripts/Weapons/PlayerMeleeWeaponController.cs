using UnityEngine;

/// <summary>Equips a carried melee weapon for Q attacks and returns it to its sheath.</summary>
[DisallowMultipleComponent]
public sealed class PlayerMeleeWeaponController : MonoBehaviour
{
    public enum MeleeVisualMode
    {
        Sheathed,
        Drawn,
        Empty
    }

    private const string PlayerAnimatorPath = "PlayerAnimator";
    private const string OffhandKnifePath = "root/pelvis/abdomen/chest/shoulder_r/arm_r/forearm_r/hand_r/CombatKnife_OffHand";
    private const string SheathedKnifePath = "root/pelvis/hip/CombatKnife_Sheath";
    [Header("Visuals")]
    [SerializeField] private SpriteRenderer offhandKnifeRenderer;
    [SerializeField] private SpriteRenderer sheathedKnifeRenderer;

    private PlayerItemInventory playerItemInventory;
    private PlayerMeleeAttackController attackController;
    private Transform playerAnimatorTransform;
    private bool attackVisualActive;
    public MeleeWeaponDefinition EquippedWeapon { get; private set; }
    public MeleeVisualMode VisualMode { get; private set; }

    private void OnEnable()
    {
        attackVisualActive = false;
        ResolveReferences();
        if (playerItemInventory != null)
        {
            playerItemInventory.Changed += HandleInventoryChanged;
        }

        HandleInventoryChanged(playerItemInventory);
    }

    private void OnDisable()
    {
        if (playerItemInventory != null)
        {
            playerItemInventory.Changed -= HandleInventoryChanged;
        }

        attackController?.CancelMeleeAttack();
        EquippedWeapon = null;
        attackVisualActive = false;
        RefreshVisuals();
    }

    /// <summary>Shows the hand knife only during the committed attack's draw-to-resheath interval; otherwise shows the hip knife.</summary>
    public void SetAttackVisualActive(bool active)
    {
        attackVisualActive = active;
        RefreshVisuals();
    }

    private void ResolveReferences()
    {
        if (playerItemInventory == null)
        {
            playerItemInventory = GetComponent<PlayerItemInventory>();
        }

        if (attackController == null)
        {
            attackController = GetComponent<PlayerMeleeAttackController>();
        }

        if (playerAnimatorTransform == null)
        {
            playerAnimatorTransform = transform.Find(PlayerAnimatorPath);
        }

        if (playerAnimatorTransform == null)
        {
            return;
        }

        if (offhandKnifeRenderer == null)
        {
            Transform knifeTransform = playerAnimatorTransform.Find(OffhandKnifePath);
            if (knifeTransform != null)
            {
                offhandKnifeRenderer = knifeTransform.GetComponent<SpriteRenderer>();
            }
        }

        if (sheathedKnifeRenderer == null)
        {
            Transform knifeTransform = playerAnimatorTransform.Find(SheathedKnifePath);
            if (knifeTransform != null)
            {
                sheathedKnifeRenderer = knifeTransform.GetComponent<SpriteRenderer>();
            }
        }
    }

    private void HandleInventoryChanged(PlayerItemInventory inventory)
    {
        EquippedWeapon = null;
        if (inventory && inventory.Inventory != null)
        {
            foreach (var item in inventory.Inventory.Items)
            {
                if (item != null && item.IsEquipped && item.Definition is MeleeWeaponDefinition melee)
                {
                    EquippedWeapon = melee;
                    break;
                }
            }
        }
        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        bool isKnifeDrawn = isActiveAndEnabled && EquippedWeapon && attackVisualActive;
        VisualMode = !EquippedWeapon ? MeleeVisualMode.Empty :
            isKnifeDrawn ? MeleeVisualMode.Drawn : MeleeVisualMode.Sheathed;
        if (offhandKnifeRenderer != null)
        {
            offhandKnifeRenderer.enabled = isKnifeDrawn;
        }

        if (sheathedKnifeRenderer != null)
        {
            sheathedKnifeRenderer.enabled = EquippedWeapon && !isKnifeDrawn;
        }
    }
}

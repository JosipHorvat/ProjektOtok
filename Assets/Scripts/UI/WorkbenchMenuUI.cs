using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class WorkbenchMenuUI : StationMenuUI
{
    private static readonly Page[] Tabs = { Page.Upgrades, Page.Attachments, Page.Recipes };
    protected override Page[] Pages => Tabs;
    protected override string Heading => "WORKBENCH";

    public bool Open(WorkbenchStation workbench) =>
        Show(workbench, workbench ? workbench.PlayerInRange : null);

    protected override void Populate()
    {
        if (page == Page.Recipes)
        {
            foreach (var recipe in ((WorkbenchStation)station).Recipes)
                if (recipe) AddRecipe(recipe);
        }
        else
        {
            int number = 0;
            foreach (var item in inventory.Inventory.Items)
            {
                if (!(item.Definition is WeaponDefinition gun)) continue;
                string label = $"{++number:00}   {gun.DisplayName}" + (item.IsEquipped ? "   /   Equipped" : "");
                var installed = inventory.GetInstalledAttachmentsForWeapon(item.InstanceId);
                var stats = WeaponRuntimeStats.Resolve(gun,item,installed);
                if (page == Page.Upgrades)
                {
                    var seen = new HashSet<WeaponUpgradeType>();
                    foreach (var option in gun.upgradeOptions ?? Array.Empty<WeaponUpgradeOption>())
                    {
                        var type = option.upgradeType;
                        if (!seen.Add(type)) continue;
                        int level = item.GetUpgradeLevel(type);
                        bool priced = inventory.TryGetWeaponUpgradeCost(item.InstanceId,type,out int cost);
                        bool max = level >= option.maximumLevel;
                        string name = type == WeaponUpgradeType.FireRate ? "Fire rate" : type.ToString();
                        var next = WeaponRuntimeStats.Resolve(gun,item,installed,type);
                        jobs.Add(new Job {
                            subject = label, title = name, action = "Upgrade", icon = gun.InventoryIcon,
                            summary = $"Level {level} / {option.maximumLevel}", cost = cost,
                            preview = max ? "Maximum level reached." : Compare(stats,next),
                            blocked = max ? "MAX" : !priced ? "Unavailable" : inventory.Credits < cost ? "Not enough credits" : null,
                            success = $"{name} upgraded to level {level+1}.",
                            apply = () => inventory.TryPurchaseWeaponUpgrade(item.InstanceId,type,cost)
                        });
                    }
                    continue;
                }
                void Part(ItemInstance part, bool remove)
                {
                    if (!(part.Definition is WeaponAttachmentDefinition def) || !IsCompatible(gun,def)) return;
                    bool occupied = !remove && HasInstalledSlot(item, inventory,def.AttachmentSlotId);
                    var next = WeaponRuntimeStats.Resolve(gun,item,installed,null,part,remove);
                    jobs.Add(new Job {
                        subject = label, title = def.DisplayName, action = remove ? "Remove" : "Install",
                        icon = def.InventoryIcon ? def.InventoryIcon : gun.InventoryIcon,
                        summary = remove ? "Installed" : "In case", preview = Compare(stats,next),
                        blocked = occupied ? "Slot occupied" : null,
                        success = def.DisplayName + (remove ? " returned to case." : " installed."),
                        apply = () => remove ? inventory.TryRemoveWeaponAttachment(item.InstanceId,part.InstanceId)
                            : inventory.TryInstallWeaponAttachment(item.InstanceId,part.InstanceId)
                    });
                }
                foreach (var part in installed) Part(part,true);
                foreach (var part in inventory.Inventory.Items) Part(part,false);
            }
        }
    }

    private static string Compare(WeaponRuntimeStats before, WeaponRuntimeStats after)
    {
        string Line(string label,float a,float b,string unit) =>
            $"{label}    {a:0.##}  >  {b:0.##} {unit}";
        var rows = new List<string>();
        if (before.ShotsPerSecond != after.ShotsPerSecond)
            rows.Add(Line("Fire rate",before.ShotsPerSecond,after.ShotsPerSecond,"/ s"));
        if (before.HipFireSpread != after.HipFireSpread)
            rows.Add(Line("Hip spread",before.HipFireSpread,after.HipFireSpread,"deg"));
        if (before.AimedSpread != after.AimedSpread)
            rows.Add(Line("Aim spread",before.AimedSpread,after.AimedSpread,"deg"));
        if (before.MaximumAimedSpread != after.MaximumAimedSpread)
            rows.Add(Line("Max spread",before.MaximumAimedSpread,after.MaximumAimedSpread,"deg"));
        return rows.Count == 0 ? "No change to fire rate or spread." : string.Join("\n",rows);
    }

    private void AddRecipe(ItemRecipeDefinition recipe)
    {
        if (recipe.Outputs == null || recipe.Outputs.Count == 0 || !recipe.Outputs[0].Definition) return;
        var output = recipe.Outputs[0].Definition;
        var materials = new StringBuilder();
        bool missing = false;
        var required = new Dictionary<ItemDefinition,int>();
        foreach (var entry in recipe.Ingredients)
        {
            if (!entry.Definition) return;
            required.TryGetValue(entry.Definition,out int n);
            required[entry.Definition] = n + entry.Quantity;
        }
        foreach (var pair in required)
        {
            int owned = 0;
            foreach (var item in inventory.Inventory.Items)
                if (item.Definition == pair.Key && !item.IsEquipped) owned += item.Quantity;
            materials.AppendLine($"{pair.Key.DisplayName}    {owned} / {pair.Value}");
            missing |= owned < pair.Value;
        }
        jobs.Add(new Job {
            subject = "Recipe", title = FormatEntries(recipe.Outputs), action = "Craft",
            icon = output.InventoryIcon, summary = "Materials", preview = materials.ToString().TrimEnd(),
            blocked = missing ? "Missing materials" : null, success = $"Crafted {output.DisplayName}.",
            apply = () => inventory.TryCraftRecipe(recipe)
        });
    }

    private static bool IsCompatible(WeaponDefinition weaponDefinition, WeaponAttachmentDefinition attachmentDefinition)
    {
        if (weaponDefinition == null || attachmentDefinition == null ||
            string.IsNullOrWhiteSpace(attachmentDefinition.AttachmentSlotId))
        {
            return false;
        }

        string[] requiredTags = attachmentDefinition.CompatibleWeaponTags;
        string[] weaponTags = weaponDefinition.Tags;
        if (requiredTags == null || weaponTags == null || requiredTags.Length == 0)
        {
            return false;
        }

        for (int requiredIndex = 0; requiredIndex < requiredTags.Length; requiredIndex++)
        {
            if (string.IsNullOrWhiteSpace(requiredTags[requiredIndex]))
            {
                continue;
            }

            for (int weaponTagIndex = 0; weaponTagIndex < weaponTags.Length; weaponTagIndex++)
            {
                if (string.Equals(requiredTags[requiredIndex], weaponTags[weaponTagIndex], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasInstalledSlot(ItemInstance weaponItem, PlayerItemInventory playerInventory, string slotId)
    {
        IReadOnlyList<ItemInstance> installed = playerInventory.GetInstalledAttachmentsForWeapon(weaponItem.InstanceId);
        for (int index = 0; index < installed.Count; index++)
        {
            if (installed[index].Definition is WeaponAttachmentDefinition installedDefinition &&
                string.Equals(installedDefinition.AttachmentSlotId, slotId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string FormatEntries(IReadOnlyList<ItemRecipeEntry> entries)
    {
        if (entries == null || entries.Count == 0)
        {
            return "none";
        }

        StringBuilder description = new StringBuilder();
        for (int index = 0; index < entries.Count; index++)
        {
            if (index > 0)
            {
                description.Append(", ");
            }

            ItemRecipeEntry entry = entries[index];
            description.Append(entry.Definition != null ? entry.Definition.DisplayName : "Missing item");
            description.Append(" ×");
            description.Append(entry.Quantity);
        }

        return description.ToString();
    }

}

using UnityEngine;

/// <summary>One purchase buys the displayed package. A sale transfers the selected stack.</summary>
[DisallowMultipleComponent]
public sealed class ShopMenuUI : StationMenuUI
{
    private static readonly Page[] Tabs = { Page.Buy, Page.Sell };
    protected override Page[] Pages => Tabs;
    protected override string Heading => "SUPPLY SHOP";

    public bool Open(ShopStation shop) => Show(shop, shop ? shop.PlayerInRange : null);

    protected override void Populate()
    {
        var shop = (ShopStation)station;
        if (page == Page.Buy)
        {
            foreach (var entry in shop.StockEntries)
            {
                if (entry == null || !entry.ItemDefinition) continue;
                var def = entry.ItemDefinition;
                if (!def.CanBePurchased || def.BuyPrice <= 0) continue;
                int quantity = entry.QuantityPerPurchase;
                long total = (long)quantity * def.BuyPrice;
                int carried = 0;
                foreach (var item in inventory.Inventory.Items)
                    if (item.Definition == def) carried += item.Quantity;
                jobs.Add(new Job {
                    title = $"{def.DisplayName}  ×{quantity}", icon = def.InventoryIcon,
                    subject = entry.CurrentStock < quantity ? "Sold out" : $"In stock   {entry.CurrentStock}     /     Carrying   {carried}",
                    summary = $"Pack of {quantity}    /    {total} Credits",
                    action = "Buy", cost = total, preview = def.Description,
                    blocked = entry.CurrentStock < quantity ? "Sold out" : total > inventory.Credits ? "Not enough credits" : null,
                    trade = () =>
                    {
                        if (entry.QuantityPerPurchase != quantity || (long)quantity * def.BuyPrice != total)
                            return (false, "Price changed. Review the new offer.");
                        bool ok = shop.TryBuy(inventory,def.StableItemId,out string message);
                        return (ok,message);
                    }
                });
            }
            return;
        }

        foreach (var item in inventory.Inventory.Items)
        {
            var def = item.Definition;
            int quantity = item.Quantity;
            long total = (long)quantity * def.SellPrice;
            string blocked = ShopStation.SaleRestriction(item);
            jobs.Add(new Job {
                title = $"{def.DisplayName}  ×{quantity}", icon = def.InventoryIcon,
                subject = blocked ?? (quantity > 1 ? "Entire stack" : "In your case"),
                summary = blocked ?? $"You receive {total} Credits",
                preview = quantity > 1 ? $"All {quantity} units will leave your case." : def.Description,
                action = "Sell", cost = total, blocked = blocked,
                trade = () =>
                {
                    if (item.Quantity != quantity || (long)quantity * def.SellPrice != total)
                        return (false, "Offer changed. Review the new total.");
                    bool ok = shop.TrySell(inventory,item.InstanceId,out string message);
                    return (ok,message);
                }
            });
        }
    }
}

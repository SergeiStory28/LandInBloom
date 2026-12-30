// SPDX-License-Identifier: MPL-2.0

using System;
using System.Text;
using Vintagestory.API.Common;

namespace LandInBloom.Systems.Core;

public class CollectibleBehaviorProduceQuality : CollectibleBehavior
{
    public CollectibleBehaviorProduceQuality(CollectibleObject collObj) : base(collObj) { }

    public override void GetHeldItemName(StringBuilder sb, ItemStack itemStack)
    {
        var quality = ProduceQuality.GetQuality(itemStack);
        string? prefix = quality switch
        {
            EnumProduceQuality.Meager => "Meager ",
            EnumProduceQuality.Plump  => "Plump ",
            EnumProduceQuality.Prize  => "Prize ",
            _ => null
        };

        if (prefix != null) sb.Insert(0, prefix);
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        var quality = ProduceQuality.GetQuality(inSlot.Itemstack);
        if (quality == EnumProduceQuality.Ordinary) return;

        (string label, string color) = quality switch
        {
            EnumProduceQuality.Meager => ("Meager", "#ff8484"),
            EnumProduceQuality.Plump  => ("Plump",  "#84ff84"),
            EnumProduceQuality.Prize  => ("Prize",  "#ffd97d"),
            _ => ("Ordinary", "#ffffff")
        };

        int pct = (int)MathF.Round(((ProduceQuality.GetSatietyMultiplier(quality) - 1f) * 100f));
        bool juiceable = collObj.Attributes?["juiceableProperties"]?.Exists == true;
        string effect = juiceable ? $"{pct:+0;-0}% satiety & juice" : $"{pct:+0;-0}% satiety";

        dsc.AppendLine($"<font color=\"{color}\">Quality: {label} ({effect})</font>");
    }
}
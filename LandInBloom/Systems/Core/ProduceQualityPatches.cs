// SPDX-License-Identifier: MPL-2.0
// ReSharper disable InconsistentNaming

using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.Core;

[HarmonyPatch(typeof(CollectibleObject), nameof(CollectibleObject.GetNutritionProperties))]
public static class ProduceSatietyPatch
{
    public static void Postfix(ItemStack? itemstack, ref FoodNutritionProperties? __result)
    {
        if (__result == null || itemstack == null) return;
        var quality = ProduceQuality.GetQuality(itemstack);
        if (quality == EnumProduceQuality.Ordinary) return;

        __result = __result.Clone(); // NEVER mutate the shared vanilla singleton!
        __result.Satiety *= ProduceQuality.GetSatietyMultiplier(quality);
    }
}

[HarmonyPatch(typeof(BlockEntityFruitPress), "getJuiceableProps")]
public static class ProduceJuicePatch
{
    public static void Postfix(ItemStack? __0, JuiceableProperties? __result)
    {
        if (__0 == null || __result?.LitresPerItem == null) return;
        var quality = ProduceQuality.GetQuality(__0);
        if (quality == EnumProduceQuality.Ordinary) return;

        __result.LitresPerItem *= ProduceQuality.GetJuiceMultiplier(quality);
    }
}

[HarmonyPatch(typeof(CollectibleObject), nameof(CollectibleObject.GetTransitionRateMul))]
public static class ProduceSpoilagePatch
{
    public static void Postfix(ItemSlot? inSlot, EnumTransitionType transType, ref float __result)
    {
        if (transType != EnumTransitionType.Perish || inSlot?.Itemstack == null) return;
        var quality = ProduceQuality.GetQuality(inSlot.Itemstack);
        if (quality == EnumProduceQuality.Ordinary) return;

        __result *= ProduceQuality.GetPerishRateMultiplier(quality);
    }
}

[HarmonyPatch(typeof(CollectibleBehaviorHandbookTextAndExtraInfo), "getjuiceableProps")]
public static class ProduceJuiceTooltipPatch
{
    public static void Postfix(ItemStack? __0, JuiceableProperties? __result)
    {
        if (__0 == null || __result?.LitresPerItem == null) return;
        var quality = ProduceQuality.GetQuality(__0);
        if (quality == EnumProduceQuality.Ordinary) return;

        __result.LitresPerItem *= ProduceQuality.GetJuiceMultiplier(quality);
    }
}
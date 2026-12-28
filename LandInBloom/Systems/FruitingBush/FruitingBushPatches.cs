// SPDX-License-Identifier: MPL-2.0

using HarmonyLib;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.FruitingBush;

[HarmonyPatch(typeof(BEBehaviorFruitingBush))]
public static class FruitingBushPatches
{
    [HarmonyPrefix]
    [HarmonyPatch("genTraits")]
    public static bool SuppressVanillaTraits(BEBehaviorFruitingBush __instance)
    {
        __instance.BState.Traits = [];
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch("getYieldMul")]
    public static void ApplyYieldMultiplier(BEBehaviorFruitingBush __instance, ref float __result)
    {
        var heredity = __instance.Blockentity?.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity != null) __result *= heredity.Data.YieldMultiplier;
    }

    [HarmonyPostfix]
    [HarmonyPatch("getRipeTimeMul")]
    public static void ApplyRipeDurationMultiplier(BEBehaviorFruitingBush __instance, ref float __result)
    {
        var heredity = __instance.Blockentity?.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity != null) __result *= heredity.Data.RipeDurationMultiplier;
    }

    [HarmonyPostfix]
    [HarmonyPatch("getNutrientUseMul")]
    public static void ApplyNutrientUseMultiplier(BEBehaviorFruitingBush __instance, ref float __result)
    {
        var heredity = __instance.Blockentity?.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity != null) __result *= heredity.Data.NutrientUseMultiplier;
    }
}
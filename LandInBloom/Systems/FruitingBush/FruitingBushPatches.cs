// SPDX-License-Identifier: MPL-2.0

using HarmonyLib;
using Vintagestory.GameContent;
using LandInBloom.Systems.Core;

namespace LandInBloom.Systems.FruitingBush;

[HarmonyPatch(typeof(BEBehaviorFruitingBush))]
public static class FruitingBushPatches
{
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
    
    [HarmonyPostfix]
    [HarmonyPatch("onUpdate")]
    public static void WrapOnUpdate(BEBehaviorFruitingBush __instance, ref FarmlandFastForwardUpdate? __result)
    {
        if (__result == null) return;

        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity == null) return;

        var original = __result;
        bool isCultivated = __instance.BState.WildBushState == null;
        int soilFertility = __instance.Api.World.BlockAccessor.GetBlock(__instance.Pos.DownCopy()).Fertility;
        float hoursPerYear = __instance.Api.World.Calendar.DaysPerYear * __instance.Api.World.Calendar.HoursPerDay;

        __result = (hourInterval, conds, lightGrowthSpeedFactor, growthPaused) =>
        {
            if (heredity.Condition.IsDead) return;
            
            float realTemp = conds.Temperature;

            if (isCultivated && heredity.Data.Plasticity > 0f)
            {
                bool isYoung = __instance.BState.Growthstate == EnumFruitingBushGrowthState.Young;
                Plasticity.ApplyStep(heredity.Data, realTemp, soilFertility, (float)hourInterval, hoursPerYear, isYoung);
            }
            
            if (isCultivated)
            {
                bool isDormant = __instance.BState.Growthstate == EnumFruitingBushGrowthState.Dormant;
                bool died = Plasticity.ApplyConditionStep(
                    heredity.Data, heredity.Condition, realTemp, soilFertility,
                    heredity.BaseFrostDieTemp, heredity.BaseHeatDieTemp,
                    (float)hourInterval, isDormant);

                if (died)
                {
                    __instance.BState.Growthstate = EnumFruitingBushGrowthState.Dormant;
                    __instance.Blockentity.MarkDirty(true);
                    return;
                }

                __instance.Blockentity.MarkDirty();
            }
            
            if (realTemp < 15f)
                conds.Temperature = realTemp + heredity.Data.ColdHardinessOffset;
            else if (realTemp > 20f)
                conds.Temperature = realTemp - heredity.Data.HeatToleranceOffset;

            try
            {
                original(hourInterval, conds, lightGrowthSpeedFactor, growthPaused);
            }
            finally
            {
                conds.Temperature = realTemp;
            }
        };
    }
    

    [HarmonyPrefix]
    [HarmonyPatch("OnBlockInteractStart")]
    public static bool BlockDeadInteract(BEBehaviorFruitingBush __instance, ref bool __result)
    {
        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity?.Condition.IsDead == true)
        {
            __result = false;
            return false;
        }
        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch("IsHarvestable")]
    public static bool BlockDeadCutting(BEBehaviorFruitingBush __instance, ref bool __result)
    {
        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity?.Condition.IsDead == true)
        {
            __result = false;
            return false;
        }
        return true;
    }
}
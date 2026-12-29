// SPDX-License-Identifier: MPL-2.0

using System;
using HarmonyLib;
using Vintagestory.GameContent;
using LandInBloom.Systems.Core;
using Vintagestory.API.Common;

namespace LandInBloom.Systems.FruitingBush;

[HarmonyPatch(typeof(BEBehaviorFruitingBush))]
public static class FruitingBushPatches
{
    [HarmonyPostfix]
    [HarmonyPatch("getYieldMul")]
    public static void ApplyYieldMultiplier(BEBehaviorFruitingBush __instance, ref float __result)
    {
        var heredity = __instance.Blockentity?.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity != null)
        {
            var climate = __instance.Api.World.BlockAccessor.GetClimateAt(__instance.Pos, EnumGetClimateMode.WorldGenValues);
            float climateFactor = climate != null
                ? Plasticity.GetClimateYieldFactor(heredity.Data, climate.WorldGenTemperature, climate.WorldgenRainfall)
                : 1f;
            var (_, _, k) = GetBushNutrients(__instance);
            __result *= heredity.Data.YieldMultiplier * climateFactor * Plasticity.GetPotassiumYieldFactor(k);
        }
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
        
        var localClimate = __instance.Api.World.BlockAccessor.GetClimateAt(__instance.Pos, EnumGetClimateMode.WorldGenValues);
        float localAvgRain = localClimate?.WorldgenRainfall ?? 0.5f;

        var original = __result;
        bool isCultivated = __instance.BState.WildBushState == null;
        float hoursPerYear = __instance.Api.World.Calendar.DaysPerYear * __instance.Api.World.Calendar.HoursPerDay;

        __result = (hourInterval, conds, lightGrowthSpeedFactor, growthPaused) =>
        {
            
            if (heredity.Condition.IsDead) return;
            
            float realTemp = conds.Temperature;
            
            var (n, p, k) = GetBushNutrients(__instance);
            bool isYoung = __instance.BState.Growthstate == EnumFruitingBushGrowthState.Young;

            if (isCultivated && heredity.Data.Plasticity > 0f)
            {
                Plasticity.ApplyStep(
                    heredity.Data, realTemp, localAvgRain, (float)lightGrowthSpeedFactor,
                    n, p, k, (float)hourInterval, hoursPerYear, isYoung);
            }

            if (isCultivated)
            {
                bool isDormant = __instance.BState.Growthstate == EnumFruitingBushGrowthState.Dormant;
                bool died = Plasticity.ApplyConditionStep(
                    heredity.Data, heredity.Condition, realTemp, n, p,
                    heredity.BaseFrostDieTemp, heredity.BaseHeatDieTemp,
                    (float)hourInterval, isDormant);

                if (died)
                {
                    __instance.BState.Growthstate = EnumFruitingBushGrowthState.Dormant;
                    __instance.Blockentity.MarkDirty(true);
                    return;
                }

                if (isYoung && !growthPaused && realTemp >= 4f && realTemp <= 30f)
                {
                    float nFactor = Plasticity.GetNitrogenGrowthFactor(n);
                    double extraHours = hourInterval * (nFactor - 1f);
                    __instance.BState.MatureTotalDays -= extraHours / __instance.Api.World.Calendar.HoursPerDay;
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

    [ThreadStatic]
    internal static EnumProduceQuality? ActiveHarvestQuality;

    [HarmonyPrefix]
    [HarmonyPatch("OnBlockInteractStop")]
    public static void BeginHarvestQuality(BEBehaviorFruitingBush __instance, IWorldAccessor world)
    {
        if (world.Side != EnumAppSide.Server) return;
        ActiveHarvestQuality = GetBushHarvestQuality(__instance);
    }

    [HarmonyFinalizer]
    [HarmonyPatch("OnBlockInteractStop")]
    public static void EndHarvestQuality()
    {
        ActiveHarvestQuality = null;
    }

    [HarmonyPostfix]
    [HarmonyPatch("GetRipeDrops")]
    public static void StampRipeDrops(BEBehaviorFruitingBush __instance, ItemStack[]? __result)
    {
        if (__result == null) return;
        var quality = GetBushHarvestQuality(__instance);
        if (quality == EnumProduceQuality.Ordinary) return;

        foreach (var stack in __result)
        {
            if (stack != null) ProduceQuality.SetQuality(stack, quality);
        }
    }

    private static EnumProduceQuality GetBushHarvestQuality(BEBehaviorFruitingBush bush)
    {
        var heredity = bush.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity == null) return EnumProduceQuality.Ordinary;

        var climate = bush.Api.World.BlockAccessor.GetClimateAt(bush.Pos, EnumGetClimateMode.WorldGenValues);
        float climateFactor = climate != null
            ? Plasticity.GetClimateYieldFactor(heredity.Data, climate.WorldGenTemperature, climate.WorldgenRainfall)
            : 1f;
        var (_, _, k) = GetBushNutrients(bush);
        return ProduceQuality.ComputeFromPlant(heredity.Data, climateFactor * Plasticity.GetPotassiumYieldFactor(k));
    }
    
    private static (float n, float p, float k) GetBushNutrients(BEBehaviorFruitingBush bush)
    {
        var belowPos = bush.Pos.DownCopy();
        if (bush.BState.WildBushState == null &&
            bush.Api.World.BlockAccessor.GetBlockEntity<BlockEntitySoilNutrition>(belowPos) is { } soil)
        {
            return (soil.Nutrients[0], soil.Nutrients[1], soil.Nutrients[2]);
        }

        float fallback = Plasticity.SoilFertilityToNutrient(bush.Api.World.BlockAccessor.GetBlock(belowPos).Fertility);
        return (fallback, fallback, fallback);
    }
    
    [HarmonyPrefix]
    [HarmonyPatch("consumeNutrients")]
    public static void CapturePotassiumBeforeConsume(BEBehaviorFruitingBush __instance, out float __state)
    {
        __state = -1f;
        if (__instance.BState.WildBushState != null) return;

        var soil = __instance.Api.World.BlockAccessor.GetBlockEntity<BlockEntitySoilNutrition>(__instance.Pos.DownCopy());
        if (soil != null) __state = soil.Nutrients[2];
    }

    [HarmonyPostfix]
    [HarmonyPatch("consumeNutrients")]
    public static void ApplyExtraPotassiumDrain(BEBehaviorFruitingBush __instance, float __state)
    {
        if (__state < 0f) return;

        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity == null || heredity.Data.YieldMultiplier <= 1.0f) return;

        var soil = __instance.Api.World.BlockAccessor.GetBlockEntity<BlockEntitySoilNutrition>(__instance.Pos.DownCopy());
        if (soil == null) return;

        float kUsed = __state - soil.Nutrients[2];
        if (kUsed <= 0f) return;

        float extraK = kUsed * (heredity.Data.YieldMultiplier - 1f) * 0.5f;
        soil.ConsumeNutrients(EnumSoilNutrient.K, extraK);
    }
}

[HarmonyPatch(typeof(BlockDropItemStack), nameof(BlockDropItemStack.GetNextItemStack))]
public static class HarvestDropQualityPatch
{
    public static void Postfix(ItemStack? __result)
    {
        if (__result != null && FruitingBushPatches.ActiveHarvestQuality is { } q)
        {
            ProduceQuality.SetQuality(__result, q);
        }
    }
}
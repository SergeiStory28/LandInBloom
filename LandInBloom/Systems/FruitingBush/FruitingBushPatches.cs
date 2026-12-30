// SPDX-License-Identifier: MPL-2.0

using System;
using HarmonyLib;
using Vintagestory.GameContent;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.Seeds;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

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
            float beeBonus = heredity.CurrentPollination?.BeeBoosted == true ? Pollination.BeeYieldBonus : 1f;
            __result *= heredity.Data.YieldMultiplier * climateFactor * Plasticity.GetPotassiumYieldFactor(k) * beeBonus;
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
    
    [ThreadStatic]
    internal static bool InFastForwardUpdate;

    [ThreadStatic]
    internal static Action? PendingBushUpdateFinish;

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
        bool isCultivated = !BEBehaviorBushHeredity.IsWildBush(__instance.Block);
        float hoursPerYear = __instance.Api.World.Calendar.DaysPerYear * __instance.Api.World.Calendar.HoursPerDay;
        var fastForwardBe = __instance.Blockentity as BlockEntityFastForwardGrowth
                            ?? __instance.Api.World.BlockAccessor.GetBlockEntity<BlockEntityFastForwardGrowth>(__instance.Pos.DownCopy());
        float greenhouseBonus = ClimateHelper.GetGreenhouseTempBonus(__instance.Api.World, __instance.Pos);
        bool dirty = false;
        bool dirtyMesh = false;

        void FinishUpdate()
        {
            if (!heredity.Condition.IsDead)
            {
                var gState = __instance.BState.Growthstate;
                if (gState is EnumFruitingBushGrowthState.Flowering
                    or EnumFruitingBushGrowthState.Ripening
                    or EnumFruitingBushGrowthState.Ripe)
                {
                    bool isFlowering = gState == EnumFruitingBushGrowthState.Flowering;
                    var existing = heredity.CurrentPollination;
                    if (existing == null || (isFlowering && existing.Source == EnumPollinationSource.Self))
                    {
                        string species = __instance.Block.Variant.TryGetValue("type", out var t) ? t : "";
                        var rec = PollinationScanner.PollinateBushNaturally(
                            __instance.Api.World, __instance.Pos, species, heredity.Data, requireFlowering: isFlowering);
                        if (existing == null ||
                            rec.Source != EnumPollinationSource.Self ||
                            rec.BeeBoosted != existing.BeeBoosted)
                        {
                            heredity.CurrentPollination = rec;
                            dirtyMesh = true;
                        }
                    }
                }
                else if (heredity.CurrentPollination != null)
                {
                    heredity.CurrentPollination = null;
                    dirtyMesh = true;
                }
            }

            if (dirtyMesh) __instance.Blockentity.MarkDirty(true);
            else if (dirty) __instance.Blockentity.MarkDirty();

            dirty = false;
            dirtyMesh = false;
        }

        if (InFastForwardUpdate)
        {
            PendingBushUpdateFinish = FinishUpdate;
        }

        __result = (hourInterval, conds, lightGrowthSpeedFactor, growthPaused) =>
        {
            if (heredity.Condition.IsDead) return;

            float origCondsTemp = conds.Temperature;
            float realTemp = origCondsTemp;
            if (fastForwardBe != null &&
                __instance.Api.World.Calendar.TotalHours - fastForwardBe.TotalHoursLastUpdate < hourInterval)
            {
                var liveClimate = __instance.Api.World.BlockAccessor.GetClimateAt(__instance.Pos, EnumGetClimateMode.NowValues);
                if (liveClimate != null)
                {
                    realTemp = liveClimate.Temperature + greenhouseBonus;
                }
            }
            
            var (n, p, k) = GetBushNutrients(__instance);
            bool isYoung = __instance.BState.Growthstate == EnumFruitingBushGrowthState.Young;

            if (isCultivated && heredity.Data.Plasticity > 0f)
            {
                Plasticity.ApplyStep(
                    heredity.Data, realTemp, localAvgRain, (float)lightGrowthSpeedFactor,
                    n, p, k, (float)hourInterval, hoursPerYear, isYoung,
                    baseFrostDie: heredity.BaseFrostDieTemp);
                dirty = true;
            }

            float effectiveTemp = realTemp;
            if (realTemp < 18f)
                effectiveTemp = MathF.Min(18f, realTemp + heredity.Data.ColdHardinessOffset);
            else if (realTemp > 22f)
                effectiveTemp = MathF.Max(22f, realTemp - heredity.Data.HeatToleranceOffset);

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
                    heredity.CurrentPollination = null;
                    dirtyMesh = true;
                    if (!InFastForwardUpdate) FinishUpdate();
                    return;
                }

                if (isYoung && !growthPaused && effectiveTemp >= 4f && effectiveTemp <= 30f)
                {
                    float nFactor = Plasticity.GetNitrogenGrowthFactor(n);
                    double extraHours = hourInterval * (nFactor - 1f);
                    __instance.BState.MatureTotalDays -= extraHours / __instance.Api.World.Calendar.HoursPerDay;
                }

                dirty = true;
            }
            
            conds.Temperature = effectiveTemp;

            try
            {
                original(hourInterval, conds, lightGrowthSpeedFactor, growthPaused);
            }
            finally
            {
                conds.Temperature = origCondsTemp;
            }
            
            var gState = __instance.BState.Growthstate;
            if (gState is not (EnumFruitingBushGrowthState.Flowering
                or EnumFruitingBushGrowthState.Ripening
                or EnumFruitingBushGrowthState.Ripe) &&
                heredity.CurrentPollination != null)
            {
                heredity.CurrentPollination = null;
                dirtyMesh = true;
            }

            if (!InFastForwardUpdate) FinishUpdate();
        };
    }
    

    [HarmonyPrefix]
    [HarmonyPatch(nameof(BEBehaviorFruitingBush.GetBlockInfo))]
    public static bool SuppressDeadVanillaHud(BEBehaviorFruitingBush __instance)
    {
        var heredity = __instance.Blockentity?.GetBehavior<BEBehaviorBushHeredity>();
        return heredity?.Condition.IsDead != true;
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
    public static bool BlockDeadCutting(BEBehaviorFruitingBush __instance, Entity forEntity, ref bool __result)
    {
        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity?.Condition.IsDead == true)
        {
            __result = false;
            return false;
        }

        if (__instance.BState.Growthstate == EnumFruitingBushGrowthState.Ripe &&
            (forEntity as EntityAgent)?.Controls?.Sneak == true)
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
        float beeBonus = heredity.CurrentPollination?.BeeBoosted == true ? 1.08f : 1f;
        return ProduceQuality.ComputeFromPlant(heredity.Data, climateFactor * Plasticity.GetPotassiumYieldFactor(k) * beeBonus);
    }
    
    private static (float n, float p, float k) GetBushNutrients(BEBehaviorFruitingBush bush)
    {
        var belowPos = bush.Pos.DownCopy();
        if (!BEBehaviorBushHeredity.IsWildBush(bush.Block) &&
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

[HarmonyPatch(typeof(BlockEntityFastForwardGrowth), "Update")]
public static class BushFastForwardEndPatch
{
    public static void Prefix()
    {
        FruitingBushPatches.InFastForwardUpdate = true;
        FruitingBushPatches.PendingBushUpdateFinish = null;
    }

    public static void Finalizer()
    {
        try
        {
            FruitingBushPatches.PendingBushUpdateFinish?.Invoke();
        }
        finally
        {
            FruitingBushPatches.PendingBushUpdateFinish = null;
            FruitingBushPatches.InFastForwardUpdate = false;
        }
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


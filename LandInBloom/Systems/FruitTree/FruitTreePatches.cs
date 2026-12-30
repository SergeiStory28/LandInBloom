// SPDX-License-Identifier: MPL-2.0

using System;
using HarmonyLib;
using LandInBloom.Systems.Core;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using System.Reflection;

namespace LandInBloom.Systems.FruitTree;

[HarmonyPatch(typeof(FruitTreeRootBH))]
public static class FruitTreeRootPatches
{
    private const float TreeYoungDecayPerYear = 0.15f;
    private const float TreeMatureDecayPerYear = 0.40f;

    [HarmonyPostfix]
    [HarmonyPatch(nameof(FruitTreeRootBH.RegisterTreeType))]
    public static void OnRegisterTreeType(FruitTreeRootBH __instance, string treeType)
    {
        if (string.IsNullOrEmpty(treeType)) return;

        var heredity = GetOrAttachHeredity(__instance.Blockentity);
        heredity.EnsureTreeType(treeType, FruitTreeInitRootPatches.PendingCuttingHeredity);

        if (__instance.propsByType.TryGetValue(treeType, out var props))
        {
            props.DieBelowTemp = -999f;

            if (heredity.DataByType.TryGetValue(treeType, out var data))
            {
                FruitTreeGrafting.ApplySeasonalAdaptation(props, heredity.GetTypeProps(treeType), data);
            }
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch("onRootTick")]
    public static void CaptureLastTickDays(FruitTreeRootBH __instance, out double __state)
    {
        __state = __instance.LastRootTickTotalDays;
    }

    [HarmonyPostfix]
    [HarmonyPatch("onRootTick")]
    public static void StepTreeHeredity(FruitTreeRootBH __instance, double __state)
    {
        double elapsedDays = __instance.LastRootTickTotalDays - __state;
        if (elapsedDays <= 0.001) return;
        
        var heredity = GetOrAttachHeredity(__instance.Blockentity);

        var world = __instance.Api.World;
        var rootPos = __instance.Blockentity.Pos;
        var baseClimate = world.BlockAccessor.GetClimateAt(rootPos, EnumGetClimateMode.WorldGenValues);
        if (baseClimate == null) return;

        float localAvgRain = baseClimate.WorldgenRainfall;
        float hoursPerDay = world.Calendar.HoursPerDay;
        float hoursPerYear = world.Calendar.DaysPerYear * hoursPerDay;
        float soilNpk = Plasticity.SoilFertilityToNutrient(
            world.BlockAccessor.GetBlock(rootPos.DownCopy()).Fertility);
        float sunlight = Math.Clamp(
            world.BlockAccessor.GetLightLevel(rootPos.UpCopy(), EnumLightLevelType.OnlySunLight) / 32f,
            0.25f, 1f);

        // Step in ~8-hour chunks (or 1-day chunks if fast-forwarding a long time)
        double stepDays = elapsedDays > 10.0 ? 1.0 : 1.0 / 3.0;
        bool dirty = false;

        for (double day = __state; day < __instance.LastRootTickTotalDays; day += stepDays)
        {
            double dtDays = Math.Min(stepDays, __instance.LastRootTickTotalDays - day);
            float dtHours = (float)(dtDays * hoursPerDay);

            double sampleDay = Math.Floor(day) + 0.5;
            var dayClimate = world.BlockAccessor.GetClimateAt(
                rootPos, baseClimate, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, sampleDay);
            float tempC = dayClimate?.Temperature ?? baseClimate.Temperature;

            foreach (var (treeType, props) in __instance.propsByType)
            {
                heredity.EnsureTreeType(treeType);
                props.DieBelowTemp = -999f;

                if (!heredity.DataByType.TryGetValue(treeType, out var data)) continue;
                if (!heredity.ConditionByType.TryGetValue(treeType, out var cond)) continue;

                if (props.State == EnumFruitTreeState.Dead || cond.IsDead)
                {
                    if (props.State != EnumFruitTreeState.Dead)
                    {
                        props.State = EnumFruitTreeState.Dead;
                        dirty = true;
                    }
                    continue;
                }

                bool isYoung = props.State == EnumFruitTreeState.Young || __instance.IsYoung;
                bool isDormant = props.State is EnumFruitTreeState.Dormant or EnumFruitTreeState.DormantVernalized;

                if (data.Plasticity > 0f)
                {
                    Plasticity.ApplyStep(
                        data, tempC, localAvgRain, sunlight,
                        soilNpk, soilNpk, soilNpk,
                        dtHours, hoursPerYear, isYoung,
                        TreeYoungDecayPerYear, TreeMatureDecayPerYear);
                    dirty = true;
                }

                bool died = Plasticity.ApplyConditionStep(
                    data, cond, tempC, soilNpk, soilNpk,
                    heredity.GetBaseFrostDieTemp(treeType),
                    heredity.GetBaseHeatDieTemp(treeType),
                    dtHours, isDormant);

                if (died)
                {
                    props.State = EnumFruitTreeState.Dead;
                    props.lastStateChangeTotalDays = world.Calendar.TotalDays;
                }
                
                if (!died)
                {
                    FruitTreeGrafting.ApplySeasonalAdaptation(props, heredity.GetTypeProps(treeType), data);

                    if (props.State == EnumFruitTreeState.DormantVernalized && data.ColdHardinessOffset > 0.5f)
                    {
                        float wakeTemp = 14f - FruitTreeGrafting.GetColdWakeShift(data); // 13.5C down to 8C
                        if (tempC >= wakeTemp)
                        {
                            props.State = EnumFruitTreeState.Flowering;
                            props.lastStateChangeTotalDays = day;
                        }
                    }
                }

                dirty = true;
            }
            
            if (__instance.propsByType.Count > 1 &&
                __instance.Blockentity is BlockEntityFruitTreeBranch rootBranch &&
                !string.IsNullOrEmpty(rootBranch.TreeType) &&
                heredity.DataByType.TryGetValue(rootBranch.TreeType, out var stockData))
            {
                float dtYears = dtHours / hoursPerYear;
                foreach (var (scionType, scionProps) in __instance.propsByType)
                {
                    if (scionType == rootBranch.TreeType || scionProps.State == EnumFruitTreeState.Dead) continue;
                    if (!heredity.DataByType.TryGetValue(scionType, out var scionData)) continue;

                    FruitTreeGrafting.ApplyMentorStep(scionData, stockData, dtYears);
                    FruitTreeGrafting.ApplyMentorStep(stockData, scionData, dtYears);
                    dirty = true;
                }
            }
        }

        if (dirty) __instance.Blockentity.MarkDirty(true);
    }
    
    private static BEBehaviorFruitTreeHeredity GetOrAttachHeredity(BlockEntity be)
    {
        var heredity = be.GetBehavior<BEBehaviorFruitTreeHeredity>();
        if (heredity == null)
        {
            heredity = new BEBehaviorFruitTreeHeredity(be);
            heredity.Initialize(be.Api, null!);
            be.Behaviors.Add(heredity);
        }
        return heredity;
    }
}

[HarmonyPatch(typeof(BlockEntityFruitTreePart))]
public static class FruitTreeHarvestPatches
{
    [ThreadStatic]
    internal static (EnumProduceQuality Quality, float YieldMul)? ActiveTreeHarvest;

    [HarmonyPrefix]
    [HarmonyPatch(nameof(BlockEntityFruitTreePart.OnBlockInteractStop))]
    public static void BeginInteractHarvest(BlockEntityFruitTreePart __instance)
        => BeginHarvest(__instance);

    [HarmonyFinalizer]
    [HarmonyPatch(nameof(BlockEntityFruitTreePart.OnBlockInteractStop))]
    public static void EndInteractHarvest() => ActiveTreeHarvest = null;

    [HarmonyPrefix]
    [HarmonyPatch(nameof(BlockEntityFruitTreePart.OnBlockBroken))]
    public static void BeginBreakHarvest(BlockEntityFruitTreePart __instance)
        => BeginHarvest(__instance);

    [HarmonyFinalizer]
    [HarmonyPatch(nameof(BlockEntityFruitTreePart.OnBlockBroken))]
    public static void EndBreakHarvest() => ActiveTreeHarvest = null;

    private static void BeginHarvest(BlockEntityFruitTreePart part)
    {
        if (part.Api?.Side != EnumAppSide.Server || string.IsNullOrEmpty(part.TreeType)) return;

        var root = part.GetBehavior<BEBehaviorFruitTreeHeredity>()?.GetRootBehavior();
        if (root == null || !root.DataByType.TryGetValue(part.TreeType, out var data)) return;

        var climate = part.Api.World.BlockAccessor.GetClimateAt(
            root.Pos, EnumGetClimateMode.WorldGenValues);
        float climateFactor = climate != null
            ? Plasticity.GetClimateYieldFactor(data, climate.WorldGenTemperature, climate.WorldgenRainfall)
            : 1f;

        float yieldMul = data.YieldMultiplier * climateFactor;
        var quality = ProduceQuality.ComputeFromPlant(data, climateFactor);
        ActiveTreeHarvest = (quality, yieldMul);
    }
}

[HarmonyPatch(typeof(BlockDropItemStack), nameof(BlockDropItemStack.GetNextItemStack))]
public static class FruitTreeDropPatch
{
    public static void Prefix(ref float dropQuantityMultiplier)
    {
        if (FruitTreeHarvestPatches.ActiveTreeHarvest is { } active)
        {
            dropQuantityMultiplier *= active.YieldMul;
        }
    }

    public static void Postfix(ItemStack? __result)
    {
        if (__result != null && FruitTreeHarvestPatches.ActiveTreeHarvest is { } active)
        {
            ProduceQuality.SetQuality(__result, active.Quality);
        }
    }
}

[HarmonyPatch(typeof(FruitTreeGrowingBranchBH), "OnTick")]
public static class FruitTreeCoolGrowthPatch
{
    private static readonly MethodInfo? TryGrowMethod =
        AccessTools.Method(typeof(FruitTreeGrowingBranchBH), "TryGrow");

    public static void Prefix(FruitTreeGrowingBranchBH __instance)
    {
        if (TryGrowMethod == null || __instance.Api?.Side != EnumAppSide.Server) return;
        if (__instance.Blockentity is not BlockEntityFruitTreeBranch ownBe) return;
        if (ownBe.FoliageState == EnumFoliageState.Dead || string.IsNullOrEmpty(ownBe.TreeType)) return;

        var rootHeredity = ownBe.GetBehavior<BEBehaviorFruitTreeHeredity>()?.GetRootBehavior();
        if (rootHeredity == null || !rootHeredity.DataByType.TryGetValue(ownBe.TreeType, out var data)) return;
        if (data.ColdHardinessOffset <= 0.5f) return;

        var rootBh = rootHeredity.Blockentity.GetBehavior<FruitTreeRootBH>();
        if (rootBh == null || !rootBh.propsByType.TryGetValue(ownBe.TreeType, out var props)) return;

        float minGrowTemp = 12f - FruitTreeGrafting.GetColdWakeShift(data); // down to 6C
        var world = __instance.Api.World;
        double totalDays = world.Calendar.TotalDays;
        double stepDays = props.GrowthStepDays;
        if (stepDays <= 0 || totalDays - ownBe.lastGrowthAttemptTotalDays <= stepDays) return;

        var baseClimate = world.BlockAccessor.GetClimateAt(ownBe.Pos, EnumGetClimateMode.WorldGenValues);
        if (baseClimate == null) return;
        float hoursPerDay = world.Calendar.HoursPerDay;

        while (totalDays - ownBe.lastGrowthAttemptTotalDays > stepDays)
        {
            double sampleDay = (int)ownBe.lastGrowthAttemptTotalDays + hoursPerDay / 2f;
            var climate = world.BlockAccessor.GetClimateAt(
                ownBe.Pos, baseClimate, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, sampleDay);
            float temp = climate?.Temperature ?? 0f;

            // Only step the cool northern window [minGrowTemp, 12C) that vanilla OnTick would skip.
            if (temp < minGrowTemp || temp >= 12f) break;

            TryGrowMethod.Invoke(__instance, null);
            ownBe.lastGrowthAttemptTotalDays += stepDays;
            ownBe.GrowTries++;
        }
    }
}
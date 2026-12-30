// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;
using HarmonyLib;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.Seeds;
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
        bool isGraft = FruitTreeInitRootPatches.PendingInitBranch != null &&
                       !ReferenceEquals(__instance.Blockentity, FruitTreeInitRootPatches.PendingInitBranch);

        string resolvedKey = heredity.RegisterLineage(
            treeType,
            FruitTreeInitRootPatches.PendingCuttingHeredity,
            isGraft);

        if (isGraft)
        {
            FruitTreeInitRootPatches.PendingResolvedKey = resolvedKey;
        }

        if (__instance.propsByType.TryGetValue(treeType, out var props))
        {
            props.DieBelowTemp = -999f;

            if (isGraft && props.State == EnumFruitTreeState.Dead)
            {
                string? rootType = (__instance.Blockentity as BlockEntityFruitTreeBranch)?.TreeType;
                bool rootAlive = !string.IsNullOrEmpty(rootType) &&
                                 __instance.propsByType.TryGetValue(rootType, out var rootProps) &&
                                 rootProps.State != EnumFruitTreeState.Dead;
                if (rootAlive)
                {
                    props.State = EnumFruitTreeState.Young;
                    props.lastStateChangeTotalDays = __instance.Api.World.Calendar.TotalDays;
                }
            }

            if (resolvedKey == treeType && heredity.DataByType.TryGetValue(treeType, out var data))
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
        foreach (var props in __instance.propsByType.Values)
        {
            props.DieBelowTemp = -999f;
        }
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
        var sunSamplePos = rootPos.UpCopy();
        for (int i = 0; i < 8; i++)
        {
            if (world.BlockAccessor.GetBlock(sunSamplePos) is not BlockFruitTreePart) break;
            sunSamplePos.Up();
        }
        float maxSun = MathF.Max(1f, world.SunBrightness);
        float sunlight = Math.Clamp(
            world.BlockAccessor.GetLightLevel(sunSamplePos, EnumLightLevelType.OnlySunLight) / maxSun,
            0.25f, 1f);
        float greenhouseBonus = ClimateHelper.GetGreenhouseTempBonus(world, rootPos);

        foreach (var (treeType, props) in __instance.propsByType)
        {
            heredity.EnsureTreeType(treeType);
            props.DieBelowTemp = -999f;
        }

        double maxBackfillDays = Math.Max(1.0, world.Calendar.DaysPerYear * 4.0);
        double startDay = elapsedDays > maxBackfillDays
            ? __instance.LastRootTickTotalDays - maxBackfillDays
            : __state;
        double effectiveElapsed = __instance.LastRootTickTotalDays - startDay;

        double stepDays = effectiveElapsed > 10.0 ? 0.5 : 1.0 / 3.0;
        bool dirty = false;
        HashSet<string>? coldWokenTypes = null;

        for (double day = startDay; day < __instance.LastRootTickTotalDays; day += stepDays)
        {
            double dtDays = Math.Min(stepDays, __instance.LastRootTickTotalDays - day);
            double stepEndDay = day + dtDays;
            float dtHours = (float)(dtDays * hoursPerDay);

            double dayFloor = Math.Floor(day);
            double sampleDay = stepDays >= 0.5
                ? dayFloor + ((day - dayFloor) < 0.5 ? 0.17 : 0.58)
                : day + dtDays * 0.5;
            bool isLiveStep = __instance.LastRootTickTotalDays - stepEndDay < 0.05 &&
                              dtDays <= 0.5 &&
                              Math.Abs(world.Calendar.TotalDays - __instance.LastRootTickTotalDays) < 0.5;
            var dayClimate = isLiveStep
                ? world.BlockAccessor.GetClimateAt(rootPos, EnumGetClimateMode.NowValues)
                : world.BlockAccessor.GetClimateAt(
                    rootPos, baseClimate, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, sampleDay);
            float tempC = (dayClimate?.Temperature ?? baseClimate.Temperature) + greenhouseBonus;

            foreach (var (key, data) in heredity.DataByType)
            {
                string treeType = BEBehaviorFruitTreeHeredity.GetSpeciesFromKey(key);
                if (!__instance.propsByType.TryGetValue(treeType, out var props)) continue;

                heredity.EnsureCondition(key);
                if (!heredity.ConditionByType.TryGetValue(key, out var cond)) continue;

                bool isPrimary = key == treeType;

                if (props.State == EnumFruitTreeState.Dead || cond.IsDead)
                {
                    if (isPrimary && props.State != EnumFruitTreeState.Dead)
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
                        TreeYoungDecayPerYear, TreeMatureDecayPerYear,
                        heredity.GetBaseFrostDieTemp(treeType));
                    dirty = true;
                }

                bool died = Plasticity.ApplyConditionStep(
                    data, cond, tempC, soilNpk, soilNpk,
                    heredity.GetBaseFrostDieTemp(treeType),
                    heredity.GetBaseHeatDieTemp(treeType),
                    dtHours, isDormant);

                if (died)
                {
                    if (isPrimary)
                    {
                        props.State = EnumFruitTreeState.Dead;
                        props.lastStateChangeTotalDays = world.Calendar.TotalDays;
                    }
                }
                else if (isPrimary)
                {
                    FruitTreeGrafting.ApplySeasonalAdaptation(props, heredity.GetTypeProps(treeType), data);

                    if (props.State == EnumFruitTreeState.DormantVernalized && data.ColdHardinessOffset > 0.5f)
                    {
                        float wakeTemp = 14f - FruitTreeGrafting.GetColdWakeShift(data); // 13.5C down to 8C
                        if (tempC >= wakeTemp)
                        {
                            props.State = EnumFruitTreeState.Flowering;
                            props.lastStateChangeTotalDays = stepEndDay;
                            (coldWokenTypes ??= []).Add(treeType);
                        }
                    }
                    else if (coldWokenTypes != null && coldWokenTypes.Contains(treeType))
                    {
                        if (props.State == EnumFruitTreeState.Flowering &&
                            stepEndDay >= props.lastStateChangeTotalDays + props.FloweringDays)
                        {
                            props.State = tempC < props.EnterDormancyTemp
                                ? EnumFruitTreeState.Empty
                                : EnumFruitTreeState.Fruiting;
                            props.lastStateChangeTotalDays = stepEndDay;
                        }
                        else if (props.State == EnumFruitTreeState.Fruiting &&
                                 stepEndDay >= props.lastStateChangeTotalDays + props.FruitingDays)
                        {
                            props.State = EnumFruitTreeState.Ripe;
                            props.lastStateChangeTotalDays = stepEndDay;
                        }
                        else if (props.State == EnumFruitTreeState.Ripe &&
                                 stepEndDay >= props.lastStateChangeTotalDays + props.RipeDays)
                        {
                            props.State = EnumFruitTreeState.Empty;
                            props.lastStateChangeTotalDays = stepEndDay;
                        }
                    }
                }

                dirty = true;
            }
            
            if (heredity.DataByType.Count > 1 &&
                __instance.Blockentity is BlockEntityFruitTreeBranch rootBranch &&
                !string.IsNullOrEmpty(rootBranch.TreeType) &&
                __instance.propsByType.TryGetValue(rootBranch.TreeType, out var rootProps) &&
                rootProps.State != EnumFruitTreeState.Dead)
            {
                string rootKey = heredity.GetEffectiveKey();
                if (heredity.DataByType.TryGetValue(rootKey, out var stockData) &&
                    !(heredity.ConditionByType.TryGetValue(rootKey, out var stockCond) && stockCond.IsDead))
                {
                    float dtYears = dtHours / hoursPerYear;
                    foreach (var (scionKey, scionData) in heredity.DataByType)
                    {
                        if (scionKey == rootKey) continue;
                        if (heredity.ConditionByType.TryGetValue(scionKey, out var scionCond) && scionCond.IsDead) continue;

                        string scionType = BEBehaviorFruitTreeHeredity.GetSpeciesFromKey(scionKey);
                        if (!__instance.propsByType.TryGetValue(scionType, out var scionProps) ||
                            scionProps.State == EnumFruitTreeState.Dead)
                            continue;

                        FruitTreeGrafting.ApplyMentorStep(scionData, stockData, dtYears);
                        FruitTreeGrafting.ApplyMentorStep(stockData, scionData, dtYears);
                        dirty = true;
                    }
                }
            }
        }
        
        foreach (var (key, data) in heredity.DataByType)
        {
            string treeType = BEBehaviorFruitTreeHeredity.GetSpeciesFromKey(key);
            if (__instance.propsByType.TryGetValue(treeType, out var props) &&
                props.State is EnumFruitTreeState.Flowering or EnumFruitTreeState.Fruiting or EnumFruitTreeState.Ripe &&
                !(heredity.ConditionByType.TryGetValue(key, out var cond) && cond.IsDead))
            {
                bool isFlowering = props.State == EnumFruitTreeState.Flowering;
                heredity.PollinationByType.TryGetValue(key, out var existing);
                if (existing == null || (isFlowering && existing.Source == EnumPollinationSource.Self))
                {
                    var rec = PollinationScanner.PollinateTreeNaturally(
                        world, rootPos, treeType, data, requireFlowering: isFlowering);
                    if (existing == null ||
                        rec.Source != EnumPollinationSource.Self ||
                        rec.BeeBoosted != existing.BeeBoosted)
                    {
                        heredity.PollinationByType[key] = rec;
                        dirty = true;
                    }
                }
            }
            else if (heredity.PollinationByType.Remove(key))
            {
                dirty = true;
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

        var partHeredity = part.GetBehavior<BEBehaviorFruitTreeHeredity>();
        var root = partHeredity?.GetRootBehavior();
        if (root == null || !root.TryGetHeredity(partHeredity, out var data)) return;

        var climate = part.Api.World.BlockAccessor.GetClimateAt(
            root.Pos, EnumGetClimateMode.WorldGenValues);
        float climateFactor = climate != null
            ? Plasticity.GetClimateYieldFactor(data, climate.WorldGenTemperature, climate.WorldgenRainfall)
            : 1f;

        float soilNpk = Plasticity.SoilFertilityToNutrient(
            part.Api.World.BlockAccessor.GetBlock(root.Pos.DownCopy()).Fertility);
        float soilFactor = Plasticity.GetTreeSoilYieldFactor(data, soilNpk);

        bool beeBoosted = root.TryGetPollination(partHeredity, out var poll) && poll.BeeBoosted;
        float yieldMul = data.YieldMultiplier * climateFactor * soilFactor * (beeBoosted ? Pollination.BeeYieldBonus : 1f);
        var quality = ProduceQuality.ComputeFromPlant(data, climateFactor * soilFactor * (beeBoosted ? 1.08f : 1f));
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

    public static bool Prefix(FruitTreeGrowingBranchBH __instance)
    {
        if (TryGrowMethod == null || __instance.Api?.Side != EnumAppSide.Server) return true;
        if (__instance.Blockentity is not BlockEntityFruitTreeBranch ownBe) return true;
        if (ownBe.RootOff == null || string.IsNullOrEmpty(ownBe.TreeType)) return true;
        if (ownBe.GrowTries > 60 || ownBe.FoliageState == EnumFoliageState.Dead) return true;

        var partHeredity = ownBe.GetBehavior<BEBehaviorFruitTreeHeredity>();
        var rootHeredity = partHeredity?.GetRootBehavior();
        if (rootHeredity == null || !rootHeredity.TryGetHeredity(partHeredity, out var data)) return true;

        if (rootHeredity.TryGetCondition(partHeredity, out var cond) && cond.IsDead)
        {
            ownBe.lastGrowthAttemptTotalDays = __instance.Api.World.Calendar.TotalDays;
            return false;
        }

        var rootBh = rootHeredity.Blockentity.GetBehavior<FruitTreeRootBH>();
        if (rootBh == null || !rootBh.propsByType.TryGetValue(ownBe.TreeType, out var props)) return true;

        var world = __instance.Api.World;
        float greenhouseBonus = ClimateHelper.GetGreenhouseTempBonus(world, ownBe.Pos);
        if (data.ColdHardinessOffset <= 0.5f && greenhouseBonus <= 0f) return true;

        double totalDays = world.Calendar.TotalDays;
        double maxBackfillDays = world.Calendar.DaysPerYear * 4.0;
        if (ownBe.lastGrowthAttemptTotalDays > totalDays)
        {
            ownBe.lastGrowthAttemptTotalDays = totalDays;
            return false;
        }
        ownBe.lastGrowthAttemptTotalDays = Math.Max(ownBe.lastGrowthAttemptTotalDays, totalDays - maxBackfillDays);

        double stepDays = props.GrowthStepDays;
        if (stepDays <= 0 || totalDays - ownBe.lastGrowthAttemptTotalDays <= stepDays) return false;

        var baseClimate = world.BlockAccessor.GetClimateAt(ownBe.Pos, EnumGetClimateMode.WorldGenValues);
        if (baseClimate == null) return false;

        float minGrowTemp = 12f - FruitTreeGrafting.GetColdWakeShift(data); // down to 6C

        while (totalDays - ownBe.lastGrowthAttemptTotalDays > stepDays &&
               ownBe.GrowTries <= 60 &&
               ownBe.FoliageState != EnumFoliageState.Dead)
        {
            double sampleDay = Math.Floor(ownBe.lastGrowthAttemptTotalDays) + 0.5;
            var climate = world.BlockAccessor.GetClimateAt(
                ownBe.Pos, baseClimate, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, sampleDay);
            float temp = (climate?.Temperature ?? 0f) + greenhouseBonus;

            if (temp >= minGrowTemp)
            {
                TryGrowMethod.Invoke(__instance, null);
                ownBe.GrowTries++;
            }

            ownBe.lastGrowthAttemptTotalDays += stepDays;
        }

        return false;
    }
}
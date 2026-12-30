// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;
using System.Text;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.Seeds;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.FruitTree;

public class BEBehaviorFruitTreeHeredity : BlockEntityBehavior
{
    public const float WildTreePlasticity = 0.10f;
    private const string HeredityMapKey = "landinbloom:treeHeredity";
    private const string ConditionMapKey = "landinbloom:treeCondition";
    private const string PollinationMapKey = "landinbloom:treePollination";
    public Dictionary<string, PollinationRecord> PollinationByType { get; } = new();
    
    public Dictionary<string, PlantHeredityData> DataByType { get; } = new();
    public Dictionary<string, PlantConditionState> ConditionByType { get; } = new();

    private const string CutQualityKey = "landinbloom:cutQuality";
    private const string SealantKey = "landinbloom:sealant";
    private const string WoodMaturityKey = "landinbloom:woodMaturity";
    private const string PartHeredityKeyAttr = "landinbloom:partKey";

    public EnumCutQuality CuttingQuality { get; set; } = EnumCutQuality.Standard;
    public EnumWoodMaturity CuttingWood { get; set; } = EnumWoodMaturity.SemiHardwood;
    public string? GraftSealant { get; set; }
    public bool IsSealed => !string.IsNullOrEmpty(GraftSealant);
    public string? PartHeredityKey { get; set; }

    private BlockEntityFruitTreePart? Part => Blockentity as BlockEntityFruitTreePart;
    public bool IsRoot => Part?.RootOff is { IsZero: true };

    public static string GetSpeciesFromKey(string key)
    {
        int sep = key.IndexOf('#');
        return sep >= 0 ? key[..sep] : key;
    }

    public string GetEffectiveKey()
        => !string.IsNullOrEmpty(PartHeredityKey) ? PartHeredityKey : (Part?.TreeType ?? "");

    public bool TryGetHeredity(BEBehaviorFruitTreeHeredity? partBehavior, out PlantHeredityData data)
    {
        string key = partBehavior?.GetEffectiveKey() ?? "";
        if (!string.IsNullOrEmpty(key) && DataByType.TryGetValue(key, out data!)) return true;

        string species = partBehavior?.Part?.TreeType ?? "";
        if (!string.IsNullOrEmpty(species) && DataByType.TryGetValue(species, out data!)) return true;

        data = null!;
        return false;
    }

    public bool TryGetCondition(BEBehaviorFruitTreeHeredity? partBehavior, out PlantConditionState condition)
    {
        string key = partBehavior?.GetEffectiveKey() ?? "";
        if (!string.IsNullOrEmpty(key) && ConditionByType.TryGetValue(key, out condition!)) return true;

        string species = partBehavior?.Part?.TreeType ?? "";
        if (!string.IsNullOrEmpty(species) && ConditionByType.TryGetValue(species, out condition!)) return true;

        condition = null!;
        return false;
    }

    public bool TryGetPollination(BEBehaviorFruitTreeHeredity? partBehavior, out PollinationRecord record)
    {
        string key = partBehavior?.GetEffectiveKey() ?? "";
        if (!string.IsNullOrEmpty(key) && PollinationByType.TryGetValue(key, out record!)) return true;

        string species = partBehavior?.Part?.TreeType ?? "";
        if (!string.IsNullOrEmpty(species) && PollinationByType.TryGetValue(species, out record!)) return true;

        record = null!;
        return false;
    }

    public void SetPollination(BEBehaviorFruitTreeHeredity? partBehavior, PollinationRecord record)
    {
        string key = partBehavior?.GetEffectiveKey() ?? "";
        if (string.IsNullOrEmpty(key)) return;
        PollinationByType[key] = record;
    }

    public BEBehaviorFruitTreeHeredity(BlockEntity blockentity) : base(blockentity) { }

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);

        if (api.Side != EnumAppSide.Server) return;

        // Worldgen trees (and reloaded trees) already have RootOff = (0,0,0) and TreeType set.
        if (IsRoot && !string.IsNullOrEmpty(Part?.TreeType))
        {
            EnsureTreeType(Part.TreeType);
        }
    }

    public void EnsureTreeType(string treeType, PlantHeredityData? fromCutting = null)
        => RegisterLineage(treeType, fromCutting, isGraft: false);

    public string RegisterLineage(string treeType, PlantHeredityData? fromCutting, bool isGraft)
    {
        if (string.IsNullOrEmpty(treeType) || Api?.Side != EnumAppSide.Server) return treeType;

        string targetKey = treeType;
        bool replaceDead = false;

        if (DataByType.TryGetValue(treeType, out var existing))
        {
            bool existingDead = ConditionByType.TryGetValue(treeType, out var existingCond) && existingCond.IsDead;
            if (isGraft && existingDead)
            {
                replaceDead = true;
            }
            else if (isGraft && fromCutting != null && fromCutting.LineageId != existing.LineageId)
            {
                targetKey = $"{treeType}#{fromCutting.LineageId:X16}";
                if (ConditionByType.TryGetValue(targetKey, out var scionCond) && scionCond.IsDead)
                {
                    replaceDead = true;
                }
            }
        }

        bool changed = false;

        if (replaceDead || !DataByType.ContainsKey(targetKey))
        {
            if (fromCutting != null)
            {
                DataByType[targetKey] = fromCutting.Clone();
            }
            else
            {
                var climate = Api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.WorldGenValues);
                DataByType[targetKey] = PlantHeredityData.CreateWildEcotype(
                    Pos, Api.World.Seed, climate, treeType, WildTreePlasticity);
            }
            changed = true;
        }

        if (replaceDead || !ConditionByType.ContainsKey(targetKey))
        {
            var nowClimate = Api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.NowValues);
            float nowTemp = nowClimate?.Temperature ?? 15f;
            ConditionByType[targetKey] = new PlantConditionState
            {
                WoodHardening = Math.Clamp((12f - nowTemp) / 14f, 0f, 1f)
            };
            PollinationByType.Remove(targetKey);
            changed = true;
        }

        if (changed) Blockentity.MarkDirty();
        return targetKey;
    }

    public void EnsureCondition(string key)
    {
        if (string.IsNullOrEmpty(key) || Api?.Side != EnumAppSide.Server || ConditionByType.ContainsKey(key)) return;

        var nowClimate = Api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.NowValues);
        float nowTemp = nowClimate?.Temperature ?? 15f;
        ConditionByType[key] = new PlantConditionState
        {
            WoodHardening = Math.Clamp((12f - nowTemp) / 14f, 0f, 1f)
        };
        Blockentity.MarkDirty();
    }

    private const long RemovedRootCacheMs = 2000;
    private static readonly Dictionary<(int X, int Y, int Z, int Dim), (BEBehaviorFruitTreeHeredity Root, long RemovedAtMs)> RecentlyRemovedRoots = new();

    internal static void ClearRemovedRootCache()
    {
        lock (RecentlyRemovedRoots)
        {
            RecentlyRemovedRoots.Clear();
        }
    }

    public override void OnBlockRemoved()
    {
        base.OnBlockRemoved();

        if (Api?.Side != EnumAppSide.Server || !IsRoot || DataByType.Count == 0) return;

        long nowMs = Api.World.ElapsedMilliseconds;
        var posKey = (Pos.X, Pos.Y, Pos.Z, Pos.dimension);

        lock (RecentlyRemovedRoots)
        {
            PruneRemovedRootCache(nowMs);
            RecentlyRemovedRoots[posKey] = (this, nowMs);
        }
    }

    private static void PruneRemovedRootCache(long nowMs)
    {
        if (RecentlyRemovedRoots.Count == 0) return;

        List<(int, int, int, int)>? expired = null;
        foreach (var (k, entry) in RecentlyRemovedRoots)
        {
            if (nowMs - entry.RemovedAtMs > RemovedRootCacheMs || nowMs < entry.RemovedAtMs)
            {
                (expired ??= []).Add(k);
            }
        }
        if (expired == null) return;
        foreach (var k in expired) RecentlyRemovedRoots.Remove(k);
    }

    public BEBehaviorFruitTreeHeredity? GetRootBehavior()
    {
        if (Part?.RootOff == null) return null;
        if (Part.RootOff.IsZero) return this;

        var rootPos = Pos.AddCopy(Part.RootOff);
        var live = Api.World.BlockAccessor.GetBlockEntity(rootPos)?.GetBehavior<BEBehaviorFruitTreeHeredity>();
        if (live != null) return live;

        if (Api.Side == EnumAppSide.Server)
        {
            long nowMs = Api.World.ElapsedMilliseconds;
            var posKey = (rootPos.X, rootPos.Y, rootPos.Z, rootPos.dimension);
            lock (RecentlyRemovedRoots)
            {
                if (RecentlyRemovedRoots.TryGetValue(posKey, out var cached) &&
                    nowMs >= cached.RemovedAtMs &&
                    nowMs - cached.RemovedAtMs <= RemovedRootCacheMs)
                {
                    return cached.Root;
                }
            }
        }

        return null;
    }

    public float GetBaseFrostDieTemp(string treeType)
    {
        var typeProps = GetTypeProps(treeType);
        return typeProps?.DieBelowTemp?.avg ?? -18f;
    }

    public float GetBaseHeatDieTemp(string treeType)
    {
        var typeProps = GetTypeProps(treeType);
        return typeProps?.CycleType == EnumTreeCycleType.Evergreen ? 46f : 41f;
    }

    public FruitTreeTypeProperties? GetTypeProps(string treeType)
    {
        if (Part?.blockBranch?.TypeProps != null &&
            Part.blockBranch.TypeProps.TryGetValue(treeType, out var props))
        {
            return props;
        }
        return null;
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
    {
        base.FromTreeAttributes(tree, worldAccessForResolve);
        
        CuttingQuality = (EnumCutQuality)tree.GetAsInt(CutQualityKey, 0);
        CuttingWood = (EnumWoodMaturity)tree.GetAsInt(WoodMaturityKey, 0);
        GraftSealant = tree.GetString(SealantKey);
        PartHeredityKey = tree.GetString(PartHeredityKeyAttr);

        DataByType.Clear();
        var heredityMap = tree.GetTreeAttribute(HeredityMapKey);
        if (heredityMap != null)
        {
            foreach (var entry in heredityMap)
            {
                if (entry.Value is ITreeAttribute sub)
                {
                    var data = new PlantHeredityData();
                    if (data.TryLoadFromTreeAttributes(sub)) DataByType[entry.Key] = data;
                }
            }
        }

        ConditionByType.Clear();
        var conditionMap = tree.GetTreeAttribute(ConditionMapKey);
        if (conditionMap != null)
        {
            foreach (var entry in conditionMap)
            {
                if (entry.Value is ITreeAttribute sub)
                {
                    var cond = new PlantConditionState();
                    if (cond.TryLoadFromTreeAttributes(sub)) ConditionByType[entry.Key] = cond;
                }
            }
        }
        
        PollinationByType.Clear();
        var pollMap = tree.GetTreeAttribute(PollinationMapKey);
        if (pollMap != null)
        {
            foreach (var entry in pollMap)
            {
                if (entry.Value is ITreeAttribute sub)
                {
                    var rec = PollinationRecord.FromTreeAttributes(sub, "rec");
                    if (rec != null) PollinationByType[entry.Key] = rec;
                }
            }
        }
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        
        if (CuttingQuality != EnumCutQuality.Standard) tree.SetInt(CutQualityKey, (int)CuttingQuality);
        if (CuttingWood != EnumWoodMaturity.SemiHardwood) tree.SetInt(WoodMaturityKey, (int)CuttingWood);
        if (IsSealed) tree.SetString(SealantKey, GraftSealant);
        if (!string.IsNullOrEmpty(PartHeredityKey)) tree.SetString(PartHeredityKeyAttr, PartHeredityKey);

        if (DataByType.Count > 0)
        {
            var heredityMap = tree.GetOrAddTreeAttribute(HeredityMapKey);
            foreach (var (type, data) in DataByType)
            {
                data.ToTreeAttributes(heredityMap.GetOrAddTreeAttribute(type));
            }
        }

        if (ConditionByType.Count > 0)
        {
            var conditionMap = tree.GetOrAddTreeAttribute(ConditionMapKey);
            foreach (var (type, cond) in ConditionByType)
            {
                cond.ToTreeAttributes(conditionMap.GetOrAddTreeAttribute(type));
            }
        }
        
        if (PollinationByType.Count > 0)
        {
            var pollMap = tree.GetOrAddTreeAttribute(PollinationMapKey);
            foreach (var (type, rec) in PollinationByType)
            {
                if (rec.IsPollinated) rec.ToTreeAttributes(pollMap.GetOrAddTreeAttribute(type), "rec");
            }
        }
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);

        string? treeType = Part?.TreeType;
        if (string.IsNullOrEmpty(treeType)) return;

        var root = GetRootBehavior();
        if (root == null || !root.TryGetHeredity(this, out var data)) return;

        root.TryGetCondition(this, out var cond);
        bool showDebug = Api is ICoreClientAPI capi && capi.Settings.Bool["extendedDebugInfo"];
        bool isDormant = Part?.FruitTreeState is EnumFruitTreeState.Dormant or EnumFruitTreeState.DormantVernalized;

        PlantHudFormatter.AppendPlantInfo(
            dsc, data, showDebug, cond, isDormant,
            root.GetBaseFrostDieTemp(treeType),
            root.GetBaseHeatDieTemp(treeType));
        
        if (cond is not { IsDead: true } &&
            root.TryGetPollination(this, out var poll) &&
            poll.IsPollinated &&
            Part?.FruitTreeState is EnumFruitTreeState.Flowering
                or EnumFruitTreeState.Fruiting
                or EnumFruitTreeState.Ripe)
        {
            dsc.AppendLine(Pollination.FormatHudLine(poll, data, treeType));
        }
        
        if (Part?.PartType == EnumTreePartType.Cutting)
        {
            if (CuttingQuality == EnumCutQuality.Bruised)
                dsc.AppendLine("<font color=\"#ff8484\">Cut: Bruised</font>");
            else if (CuttingQuality == EnumCutQuality.Clean)
                dsc.AppendLine("<font color=\"#84ff84\">Cut: Clean</font>");
            
            if (CuttingWood == EnumWoodMaturity.Hardwood)
                dsc.AppendLine("<font color=\"#84ff84\">Wood: Hardwood</font>");
            else if (CuttingWood == EnumWoodMaturity.Softwood)
                dsc.AppendLine("<font color=\"#ffd97d\">Wood: Softwood</font>");

            if (IsSealed)
                dsc.AppendLine($"<font color=\"#ffd97d\">Sealed ({GraftSealant})</font>");
        }
    }
    
}
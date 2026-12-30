// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;
using System.Text;
using LandInBloom.Systems.Core;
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
    
    public Dictionary<string, PlantHeredityData> DataByType { get; } = new();
    public Dictionary<string, PlantConditionState> ConditionByType { get; } = new();

    private const string CutQualityKey = "landinbloom:cutQuality";
    private const string SealantKey = "landinbloom:sealant";
    private const string WoodMaturityKey = "landinbloom:woodMaturity";

    public EnumCutQuality CuttingQuality { get; set; } = EnumCutQuality.Standard;
    public EnumWoodMaturity CuttingWood { get; set; } = EnumWoodMaturity.SemiHardwood;
    public string? GraftSealant { get; set; }
    public bool IsSealed => !string.IsNullOrEmpty(GraftSealant);

    private BlockEntityFruitTreePart? Part => Blockentity as BlockEntityFruitTreePart;
    public bool IsRoot => Part?.RootOff is { IsZero: true };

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
    {
        if (string.IsNullOrEmpty(treeType) || Api?.Side != EnumAppSide.Server) return;

        bool changed = false;

        if (!DataByType.ContainsKey(treeType))
        {
            if (fromCutting != null)
            {
                DataByType[treeType] = fromCutting.Clone();
            }
            else
            {
                var climate = Api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.WorldGenValues);
                DataByType[treeType] = PlantHeredityData.CreateWildEcotype(
                    Pos, Api.World.Seed, climate, treeType, WildTreePlasticity);
            }
            changed = true;
        }

        if (!ConditionByType.ContainsKey(treeType))
        {
            var nowClimate = Api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.NowValues);
            float nowTemp = nowClimate?.Temperature ?? 15f;
            ConditionByType[treeType] = new PlantConditionState
            {
                WoodHardening = Math.Clamp((12f - nowTemp) / 14f, 0f, 1f)
            };
            changed = true;
        }

        if (changed) Blockentity.MarkDirty();
    }

    public BEBehaviorFruitTreeHeredity? GetRootBehavior()
    {
        if (Part?.RootOff == null) return null;
        if (Part.RootOff.IsZero) return this;

        var rootPos = Pos.AddCopy(Part.RootOff);
        return Api.World.BlockAccessor.GetBlockEntity(rootPos)?.GetBehavior<BEBehaviorFruitTreeHeredity>();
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
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        
        if (CuttingQuality != EnumCutQuality.Standard) tree.SetInt(CutQualityKey, (int)CuttingQuality);
        if (CuttingWood != EnumWoodMaturity.SemiHardwood) tree.SetInt(WoodMaturityKey, (int)CuttingWood);
        if (IsSealed) tree.SetString(SealantKey, GraftSealant);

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
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);

        string? treeType = Part?.TreeType;
        if (string.IsNullOrEmpty(treeType)) return;

        var root = GetRootBehavior();
        if (root == null || !root.DataByType.TryGetValue(treeType, out var data)) return;

        root.ConditionByType.TryGetValue(treeType, out var cond);
        bool showDebug = Api is ICoreClientAPI capi && capi.Settings.Bool["extendedDebugInfo"];
        bool isDormant = Part?.FruitTreeState is EnumFruitTreeState.Dormant or EnumFruitTreeState.DormantVernalized;

        PlantHudFormatter.AppendPlantInfo(
            dsc, data, showDebug, cond, isDormant,
            root.GetBaseFrostDieTemp(treeType),
            root.GetBaseHeatDieTemp(treeType));
        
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
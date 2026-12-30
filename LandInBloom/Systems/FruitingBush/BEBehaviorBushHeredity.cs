// SPDX-License-Identifier: MPL-2.0

using System;
using System.Text;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.Seeds;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.FruitingBush;

public class BEBehaviorBushHeredity : BlockEntityBehavior
{
    public PlantHeredityData Data { get; private set; } = new();
    private bool isInitialized;
    private bool conditionInitialized;
    
    public PollinationRecord? CurrentPollination { get; set; }
    
    public BEBehaviorBushHeredity(BlockEntity blockEntity) : base(blockEntity) { }

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);

        if (api.Side != EnumAppSide.Server) return;

        if (!isInitialized)
        {
            var climate = api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.WorldGenValues);
            string species = Block.Variant.TryGetValue("type", out var t) ? t : Block.Code.Path;

            Data = PlantHeredityData.CreateWildEcotype(Pos, api.World.Seed, climate, species);
            isInitialized = true;
            Blockentity.MarkDirty();
        }

        if (!conditionInitialized)
        {
            var nowClimate = api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.NowValues);
            float nowTemp = nowClimate?.Temperature ?? 15f;
            Condition.WoodHardening = Math.Clamp((12f - nowTemp) / 14f, 0f, 1f);
            conditionInitialized = true;
            Blockentity.MarkDirty();
        }

        ClearVanillaTraits();
    }

    public override void OnBlockPlaced(ItemStack? byItemStack = null)
    {
        base.OnBlockPlaced(byItemStack);
        ClearVanillaTraits();
    }

    private void ClearVanillaTraits()
    {
        if (Api.Side != EnumAppSide.Server) return;
        var beBush = Blockentity.GetBehavior<BEBehaviorFruitingBush>();
        if (beBush != null && beBush.BState.Traits.Length > 0)
        {
            beBush.BState.Traits = [];
            Blockentity.MarkDirty();
        }
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
    {
        base.FromTreeAttributes(tree, worldAccessForResolve);
        isInitialized = Data.TryLoadFromTreeAttributes(tree);
        conditionInitialized = Condition.TryLoadFromTreeAttributes(tree);
        CurrentPollination = PollinationRecord.FromTreeAttributes(tree);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        if (isInitialized) Data.ToTreeAttributes(tree);
        if (conditionInitialized) Condition.ToTreeAttributes(tree);
        if (CurrentPollination != null) CurrentPollination.ToTreeAttributes(tree);
        else tree.RemoveAttribute("landinbloom:pollination");
    }

    public static bool IsWildBush(Block block)
        => block.Variant.TryGetValue("state", out var st) && st == "wild";

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);
        if (!isInitialized) return;

        bool showDebug = Api is ICoreClientAPI capi && capi.Settings.Bool["extendedDebugInfo"];
        var beBush = Blockentity.GetBehavior<BEBehaviorFruitingBush>();
        bool isDormant = beBush?.BState.Growthstate == EnumFruitingBushGrowthState.Dormant;
        bool isWild = IsWildBush(Block);

        PlantHudFormatter.AppendPlantInfo(
            dsc, Data, showDebug, isWild ? null : Condition, isDormant, BaseFrostDieTemp, BaseHeatDieTemp);
        
        if (!Condition.IsDead &&
            CurrentPollination is { IsPollinated: true } &&
            beBush?.BState.Growthstate is EnumFruitingBushGrowthState.Flowering
                or EnumFruitingBushGrowthState.Ripening
                or EnumFruitingBushGrowthState.Ripe)
        {
            string species = Block.Variant.TryGetValue("type", out var t) ? t : "";
            dsc.AppendLine(Pollination.FormatHudLine(CurrentPollination, Data, species));
        }
    }

    public void SetHeredity(PlantHeredityData data)
    {
        Data = data;
        isInitialized = true;
        Blockentity.MarkDirty();
    }
    
    public PlantConditionState Condition { get; private set; } = new();
    
    public float BaseFrostDieTemp => Block.Attributes?["landinbloom"]?["baseFrostDieTemp"].AsFloat(-18f) ?? -18f;
    public float BaseHeatDieTemp => Block.Attributes?["landinbloom"]?["baseHeatDieTemp"].AsFloat(39f) ?? 39f;
    
    
}
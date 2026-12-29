// SPDX-License-Identifier: MPL-2.0

using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Datastructures;
using LandInBloom.Systems.Core;
using Vintagestory.API.Common;

namespace LandInBloom.Systems.FruitingBush;

public class BEBehaviorCuttingHeredity : BlockEntityBehavior
{
    public bool IsInitialized { get; private set; }
    public PlantHeredityData Data { get; private set; } = new();
    public BEBehaviorCuttingHeredity(BlockEntity blockentity) : base(blockentity) { }
    
    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
    {
        base.FromTreeAttributes(tree, worldAccessForResolve);
        IsInitialized = Data.TryLoadFromTreeAttributes(tree);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        if (IsInitialized) Data.ToTreeAttributes(tree);
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);
        if (!IsInitialized) return;

        bool showDebug = Api is ICoreClientAPI capi && capi.Settings.Bool["extendedDebugInfo"];
        PlantHudFormatter.AppendPlantInfo(dsc, Data, showDebug);
    }

    public override void OnBlockPlaced(ItemStack? byItemStack = null)
    {
        base.OnBlockPlaced(byItemStack);
        if (byItemStack?.Attributes != null)
        {
            IsInitialized = Data.TryLoadFromTreeAttributes(byItemStack.Attributes);
        }

        if (!IsInitialized && Api.Side == EnumAppSide.Server)
        {
            var climate = Api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.WorldGenValues);
            string species = Block.Variant.TryGetValue("type", out var t) ? t : Block.Code.Path;
            Data = PlantHeredityData.CreateWildEcotype(Pos, Api.World.Seed, climate, species);
            IsInitialized = true;
        }
        Blockentity.MarkDirty();
    }
}
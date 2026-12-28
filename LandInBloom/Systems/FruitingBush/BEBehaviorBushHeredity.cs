// SPDX-License-Identifier: MPL-2.0

using System.Text;
using LandInBloom.Systems.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace LandInBloom.Systems.FruitingBush;

public class BEBehaviorBushHeredity : BlockEntityBehavior
{
    public PlantHeredityData Data { get; private set; } = new();
    private bool isInitialized;
    
    public BEBehaviorBushHeredity(BlockEntity blockEntity) : base(blockEntity) { }

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);

        if (api.Side == EnumAppSide.Server && !isInitialized)
        {
            var climate = api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.WorldGenValues);
            string species = Block.Variant.TryGetValue("type", out var t) ? t : Block.Code.Path;
            
            Data = PlantHeredityData.CreateWildEcotype(Pos, api.World.Seed, climate, species);
            isInitialized = true;
            Blockentity.MarkDirty();
        }
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
    {
        base.FromTreeAttributes(tree, worldAccessForResolve);
        isInitialized = Data.TryLoadFromTreeAttributes(tree);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        Data.ToTreeAttributes(tree);
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);
        if (!isInitialized) return;

        string label = Data.CultivarName ?? $"Wild Ecotype #{Data.LineageId & 0xFFFF:X4}";
        dsc.AppendLine($"Lineage: {label} (Gen {Data.Generation})");
        dsc.AppendLine($"Origin: {Data.OriginTemperature:0.#}°C, {Data.OriginRainfall * 100:0}% rain");
        dsc.AppendLine($"Plasticity: {Data.Plasticity * 100:0}");
        dsc.AppendLine($"Hardiness: {Data.ColdHardinessOffset:+0.#;-0.#;0}°C cold, {Data.HeatToleranceOffset:+0.#;-0.#;0}°C heat");

        if (Api is ICoreClientAPI capi && capi.Settings.Bool["extendedDebugInfo"])
        {
            dsc.AppendLine($"[LiB Debug] Hash: {Data.LineageId:X16}");
            dsc.AppendLine($"[LiB Debug] Yield: {Data.YieldMultiplier:0.##}x | Ripe: {Data.RipeDurationMultiplier:0.##}x | NPK: {Data.NutrientUseMultiplier:0.##}x");
        }
    }
}
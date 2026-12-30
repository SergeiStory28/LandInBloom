// SPDX-License-Identifier: MPL-2.0

using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace LandInBloom.Systems.Seeds;

public class BlockSeedling : Block
{
    public override ItemStack[] GetDrops(
        IWorldAccessor world,
        BlockPos pos,
        IPlayer byPlayer,
        float dropQuantityMultiplier = 1f)
    {
        var be = world.BlockAccessor.GetBlockEntity(pos) as BlockEntitySeedling;
        if (be == null) return [];

        if (Variant["stage"] == "seed")
        {
            var seedStack = be.CreateReturnSeedStack();
            return seedStack != null ? [seedStack] : [];
        }

        string debrisCode = be.PlantKind == "tree" ? "game:stick" : "game:plantdebris-leafy";
        var debris = world.GetItem(new AssetLocation(debrisCode));
        return debris != null ? [new ItemStack(debris, 1)] : [];
    }

    public override string GetPlacedBlockName(IWorldAccessor world, BlockPos pos)
    {
        var be = world.BlockAccessor.GetBlockEntity(pos) as BlockEntitySeedling;
        if (be == null || string.IsNullOrEmpty(be.Species))
            return base.GetPlacedBlockName(world, pos);

        string seedItemCode = be.PlantKind == "tree"
            ? $"landinbloom:item-treeseed-{be.Species}"
            : $"landinbloom:item-bushseed-{be.Species}";
        string seedName = Lang.Get(seedItemCode);

        return Variant["stage"] == "seed"
            ? $"Planted {seedName}"
            : $"{char.ToUpperInvariant(be.Species[0])}{be.Species[1..]} seedling";
    }
}
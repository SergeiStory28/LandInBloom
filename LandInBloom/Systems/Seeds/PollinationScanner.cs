// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.FruitingBush;
using LandInBloom.Systems.FruitTree;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.Seeds;

public static class PollinationScanner
{
    public static bool HasNearbyBees(IWorldAccessor world, BlockPos center, int radius = Pollination.BeeRadius)
    {
        bool found = false;
        var tmpPos = new BlockPos(center.dimension);
        var minPos = center.AddCopy(-radius, -6, -radius);
        var maxPos = center.AddCopy(radius, 6, radius);

        world.BlockAccessor.WalkBlocks(minPos, maxPos, (block, x, y, z) =>
        {
            if (found || block is not (BlockBeehive or BlockSkep)) return;

            tmpPos.Set(x, y, z);
            if (world.BlockAccessor.GetBlockEntity<BlockEntityBeehive>(tmpPos) != null)
            {
                found = true;
            }
        });

        return found;
    }

    public static PollinationRecord PollinateBushNaturally(
        IWorldAccessor world,
        BlockPos pos,
        string species,
        PlantHeredityData mother,
        bool requireFlowering = true)
    {
        bool hasBees = HasNearbyBees(world, pos);
        int radius = hasBees ? Pollination.BeeRadius : Pollination.AmbientRadius;

        var sameSpecies = new List<(string Species, PlantHeredityData Data)>();
        var relatedSpecies = new List<(string Species, PlantHeredityData Data)>();

        var tmpPos = new BlockPos(pos.dimension);
        var minPos = pos.AddCopy(-radius, -4, -radius);
        var maxPos = pos.AddCopy(radius, 4, radius);

        world.BlockAccessor.WalkBlocks(minPos, maxPos, (block, x, y, z) =>
        {
            if (x == pos.X && y == pos.Y && z == pos.Z) return;
            if (block.BlockMaterial != EnumBlockMaterial.Plant || !block.HasBehavior<BlockBehaviorFruitingBush>())
                return;

            tmpPos.Set(x, y, z);
            var otherBe = world.BlockAccessor.GetBlockEntity(tmpPos);
            var otherHeredity = otherBe?.GetBehavior<BEBehaviorBushHeredity>();
            if (otherHeredity == null || otherHeredity.Condition.IsDead) return;

            var otherBush = otherBe?.GetBehavior<BEBehaviorFruitingBush>();
            if (otherBush == null) return;
            bool donorReady = requireFlowering
                ? otherBush.BState.Growthstate == EnumFruitingBushGrowthState.Flowering
                : otherBush.BState.Growthstate is EnumFruitingBushGrowthState.Flowering
                    or EnumFruitingBushGrowthState.Ripening
                    or EnumFruitingBushGrowthState.Ripe;
            if (!donorReady) return;

            string otherSpecies = block.Variant.TryGetValue("type", out var t) ? t : "";
            if (!Pollination.AreCompatible("bush", species, otherSpecies)) return;

            if (otherSpecies.Equals(species, StringComparison.OrdinalIgnoreCase))
            {
                if (otherHeredity.Data.LineageId != mother.LineageId)
                    sameSpecies.Add((otherSpecies, otherHeredity.Data));
            }
            else if (hasBees)
            {
                relatedSpecies.Add((otherSpecies, otherHeredity.Data));
            }
        });

        return PickNaturalRecord(sameSpecies, relatedSpecies, hasBees, world.Rand);
    }

    public static PollinationRecord PollinateTreeNaturally(
        IWorldAccessor world,
        BlockPos rootPos,
        string treeType,
        PlantHeredityData mother,
        bool requireFlowering = true)
    {
        bool hasBees = HasNearbyBees(world, rootPos);
        int radius = hasBees ? Pollination.BeeRadius : Pollination.AmbientRadius;

        var sameSpecies = new List<(string Species, PlantHeredityData Data)>();
        var relatedSpecies = new List<(string Species, PlantHeredityData Data)>();

        var tmpPos = new BlockPos(rootPos.dimension);
        var minPos = rootPos.AddCopy(-radius, -6, -radius);
        var maxPos = rootPos.AddCopy(radius, 6, radius);

        world.BlockAccessor.WalkBlocks(minPos, maxPos, (block, x, y, z) =>
        {
            if (block is not BlockFruitTreeBranch) return;

            tmpPos.Set(x, y, z);
            var otherBe = world.BlockAccessor.GetBlockEntity(tmpPos);
            var otherHeredity = otherBe?.GetBehavior<BEBehaviorFruitTreeHeredity>();
            if (otherHeredity == null || !otherHeredity.IsRoot) return;

            var otherRootBh = otherBe?.GetBehavior<FruitTreeRootBH>();
            if (otherRootBh == null) return;

            foreach (var (otherKey, otherData) in otherHeredity.DataByType)
            {
                string otherType = BEBehaviorFruitTreeHeredity.GetSpeciesFromKey(otherKey);

                if (otherHeredity.ConditionByType.TryGetValue(otherKey, out var cond) && cond.IsDead)
                    continue;

                if (!otherRootBh.propsByType.TryGetValue(otherType, out var otherProps))
                    continue;

                bool donorReady = requireFlowering
                    ? otherProps.State == EnumFruitTreeState.Flowering
                    : otherProps.State is EnumFruitTreeState.Flowering
                        or EnumFruitTreeState.Fruiting
                        or EnumFruitTreeState.Ripe;
                if (!donorReady) continue;

                if (!Pollination.AreCompatible("tree", treeType, otherType)) continue;

                if (otherType.Equals(treeType, StringComparison.OrdinalIgnoreCase))
                {
                    if (otherData.LineageId != mother.LineageId)
                        sameSpecies.Add((otherType, otherData));
                }
                else if (hasBees)
                {
                    relatedSpecies.Add((otherType, otherData));
                }
            }
        });

        return PickNaturalRecord(sameSpecies, relatedSpecies, hasBees, world.Rand);
    }

    private static PollinationRecord PickNaturalRecord(
        List<(string Species, PlantHeredityData Data)> sameSpecies,
        List<(string Species, PlantHeredityData Data)> relatedSpecies,
        bool hasBees,
        Random rng)
    {
        var source = hasBees ? EnumPollinationSource.Bee : EnumPollinationSource.Ambient;

        if (hasBees && relatedSpecies.Count > 0 && (sameSpecies.Count == 0 || rng.NextDouble() < 0.20))
        {
            var pick = relatedSpecies[rng.Next(relatedSpecies.Count)];
            return new PollinationRecord
            {
                Source = source,
                FatherSpecies = pick.Species,
                Father = pick.Data.Clone(),
                BeeBoosted = true
            };
        }

        if (sameSpecies.Count > 0)
        {
            var pick = sameSpecies[rng.Next(sameSpecies.Count)];
            return new PollinationRecord
            {
                Source = source,
                FatherSpecies = pick.Species,
                Father = pick.Data.Clone(),
                BeeBoosted = hasBees
            };
        }

        return new PollinationRecord
        {
            Source = EnumPollinationSource.Self,
            BeeBoosted = hasBees
        };
    }
}
// SPDX-License-Identifier: MPL-2.0

using System.Linq;
using HarmonyLib;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.FruitingBush;
using LandInBloom.Systems.FruitTree;
using LandInBloom.Systems.Seeds;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace LandInBloom;

public class LandInBloomModSystem : ModSystem
{
    public const string BushHeredityBehaviorName = "LandInBloom.BushHeredity";
    public const string CuttingHeredityBehaviorName = "LandInBloom.CuttingHeredity";
    public const string ProduceQualityBehaviorName = "LandInBloom.ProduceQuality";
    public const string FruitTreeHeredityBehaviorName = "LandInBloom.FruitTreeHeredity";
    
    private Harmony? harmony;
    
    public override void Start(ICoreAPI api)
    {
        base.Start(api);
        
        api.RegisterBlockEntityBehaviorClass(BushHeredityBehaviorName, typeof(BEBehaviorBushHeredity));
        api.RegisterBlockEntityBehaviorClass(CuttingHeredityBehaviorName, typeof(BEBehaviorCuttingHeredity));
        api.RegisterCollectibleBehaviorClass(ProduceQualityBehaviorName, typeof(CollectibleBehaviorProduceQuality));
        api.RegisterBlockEntityBehaviorClass(FruitTreeHeredityBehaviorName, typeof(BEBehaviorFruitTreeHeredity));
        api.RegisterItemClass("LandInBloom.ItemPlantSeed", typeof(ItemPlantSeed));
        api.RegisterBlockClass("LandInBloom.BlockSeedling", typeof(BlockSeedling));
        api.RegisterBlockEntityClass("LandInBloom.BESeedling", typeof(BlockEntitySeedling));
        
        if (!Harmony.HasAnyPatches(Mod.Info.ModID))
        {
            harmony = new Harmony(Mod.Info.ModID);
            harmony.PatchAll();
        }
    }

    public override void AssetsFinalize(ICoreAPI api)
    {
        base.AssetsFinalize(api);

        foreach (var block in api.World.Blocks)
        {
            if (block?.Code == null) continue;

            if (block is BlockFruitTreePart)
            {
                AttachBehaviorDirectly(block, FruitTreeHeredityBehaviorName);
            }

            if (block.BlockEntityBehaviors == null) continue;
            TryAttachBehavior(block, targetBehavior: "FruitingBush", newBehavior: BushHeredityBehaviorName);
            TryAttachBehavior(block, targetBehavior: "FruitingBushCutting", newBehavior: CuttingHeredityBehaviorName);
        }

        foreach (var item in api.World.Items)
        {
            if (item?.Code == null || item.NutritionProps == null) continue;
            if (item.CollectibleBehaviors.Any(b => b is CollectibleBehaviorProduceQuality)) continue;

            item.CollectibleBehaviors =
            [
                .. item.CollectibleBehaviors,
                new CollectibleBehaviorProduceQuality(item)
            ];
        }
    }

    private static void TryAttachBehavior(Block block, string targetBehavior, string newBehavior)
    {
        bool hasTarget = block.BlockEntityBehaviors.Any(b => b.Name == targetBehavior);
        bool alreadyAttached = block.BlockEntityBehaviors.Any(b => b.Name == newBehavior);
        
        if (!hasTarget || alreadyAttached) return;

        block.BlockEntityBehaviors =
        [
            .. block.BlockEntityBehaviors,
            new BlockEntityBehaviorType { Name = newBehavior }
        ];
    }
    
    private static void AttachBehaviorDirectly(Block block, string newBehavior)
    {
        var existing = block.BlockEntityBehaviors ?? [];
        if (existing.Any(b => b.Name == newBehavior)) return;

        block.BlockEntityBehaviors =
        [
            .. existing,
            new BlockEntityBehaviorType { Name = newBehavior }
        ];
    }

    public override void Dispose()
    {
        BEBehaviorFruitTreeHeredity.ClearRemovedRootCache();
        harmony?.UnpatchAll(Mod.Info.ModID);
        harmony = null;
        base.Dispose();
    }
}
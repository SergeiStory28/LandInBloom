// SPDX-License-Identifier: MPL-2.0

using System.Linq;
using HarmonyLib;
using LandInBloom.Systems.FruitingBush;
using Vintagestory.API.Client;
using Vintagestory.API.Server;
using Vintagestory.API.Config;
using Vintagestory.API.Common;

namespace LandInBloom;

public class LandInBloomModSystem : ModSystem
{
    public const string BushHeredityBehaviorName = "LandInBloom.BushHeredity";
    public const string CuttingHeredityBehaviorName = "LandInBloom.CuttingHeredity";
    
    private Harmony? harmony;
    
    public override void Start(ICoreAPI api)
    {
        base.Start(api);
        
        api.RegisterBlockEntityBehaviorClass(BushHeredityBehaviorName, typeof(BEBehaviorBushHeredity));
        api.RegisterBlockEntityBehaviorClass(CuttingHeredityBehaviorName, typeof(BEBehaviorCuttingHeredity));
        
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
            if (block?.Code == null || block.BlockEntityBehaviors == null) continue;
            
            TryAttatchBehavior(block, targetBehavior: "FruitingBush", newBehavior: BushHeredityBehaviorName);
            TryAttatchBehavior(block, targetBehavior: "FruitingBushCutting", newBehavior: CuttingHeredityBehaviorName);
        }
    }

    private static void TryAttatchBehavior(Block block, string targetBehavior, string newBehavior)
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

    public override void Dispose()
    {
        harmony?.UnpatchAll(Mod.Info.ModID);
        harmony = null;
        base.Dispose();
    }
}
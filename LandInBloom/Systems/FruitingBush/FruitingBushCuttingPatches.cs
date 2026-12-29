// SPDX-License-Identifier: MPL-2.0

using System.Text;
using HarmonyLib;
using LandInBloom.Systems.Core;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.FruitingBush;

[HarmonyPatch(typeof(BEBehaviorFruitingBush), "SetHarvested")]
public static class BushSetHarvestedPatch
{
    public static bool Prefix(BEBehaviorFruitingBush __instance, IPlayer byPlayer)
    {
        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity == null) return true;

        var block = __instance.Api.World.GetBlock(
            AssetLocation.Create(__instance.Block.Attributes["cuttingBlockCode"].AsString(), __instance.Block.Code.Domain)
        );
        if (block == null) return false;

        var cuttingStack = new ItemStack(block);
        heredity.Data.CreateFromCutting().ToTreeAttributes(cuttingStack.Attributes);

        if (!byPlayer.InventoryManager.TryGiveItemstack(cuttingStack))
        {
            __instance.Api.World.SpawnItemEntity(cuttingStack, __instance.Pos.ToVec3d().Add(0.5, 0.5, 0.5));
        }

        __instance.BState.LastCuttingTakenTotalDays = __instance.Api.World.Calendar.TotalDays;
        __instance.Blockentity.MarkDirty(true);
        return false;
    }
}

[HarmonyPatch(typeof(BlockBehaviorFruitingBushCutting), nameof(BlockBehaviorFruitingBushCutting.GetHeldItemInfo))]
public static class CuttingHeldItemInfoPatch
{
    public static void Postfix(ItemSlot inSlot, StringBuilder dsc, bool withDebugInfo)
    {
        if (inSlot.Itemstack?.Attributes == null) return;

        var data = new PlantHeredityData();
        if (data.TryLoadFromTreeAttributes(inSlot.Itemstack.Attributes))
        {
            PlantHudFormatter.AppendPlantInfo(dsc, data, withDebugInfo);
        }
    }
}

[HarmonyPatch(typeof(BEBehaviorFruitingBushCutting), "GetCuttingItemStack")]
public static class CuttingDropPatch
{
    public static void Postfix(BEBehaviorFruitingBushCutting __instance, ItemStack __result)
    {
        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorCuttingHeredity>();
        if (heredity is { IsInitialized: true })
        {
            heredity.Data.ToTreeAttributes(__result.Attributes);
        }
    }
}

[HarmonyPatch(typeof(BEBehaviorFruitingBushCutting), "OnMatureTick")]
public static class CuttingMaturePatch
{
    public static void Prefix(BEBehaviorFruitingBushCutting __instance, out PlantHeredityData? __state)
    {
        __state = null;
        if (__instance.Api.World.Calendar.TotalDays < __instance.matureTotalDays) return;

        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorCuttingHeredity>();
        if (heredity is { IsInitialized: true })
        {
            __state = heredity.Data.Clone();
        }
    }

    public static void Postfix(BEBehaviorFruitingBushCutting __instance, PlantHeredityData? __state)
    {
        if (__state == null) return;

        var newBush = __instance.Api.World.BlockAccessor
            .GetBlockEntity(__instance.Pos)?
            .GetBehavior<BEBehaviorBushHeredity>();
        newBush?.SetHeredity(__state);
    }
}
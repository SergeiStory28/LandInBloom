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
    public static bool Prefix(BEBehaviorFruitingBush __instance, IPlayer? byPlayer)
    {
        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity == null) return true;
        if (__instance.Api.Side != EnumAppSide.Server) return false;

        var block = __instance.Api.World.GetBlock(
            AssetLocation.Create(__instance.Block.Attributes["cuttingBlockCode"].AsString(), __instance.Block.Code.Domain)
        );
        if (block == null) return false;

        int toolTier = byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible?.ToolTier ?? 2;
        ItemStack droppedStack;

        if (toolTier <= 1 && __instance.Api.World.Rand.NextDouble() < 0.30)
        {
            var debris = __instance.Api.World.GetItem(new AssetLocation("plantdebris-leafy"));
            droppedStack = debris != null ? new ItemStack(debris, 2) : new ItemStack(block);
        }
        else
        {
            droppedStack = new ItemStack(block);
            heredity.Data.CreateFromCutting().ToTreeAttributes(droppedStack.Attributes);
        }

        if (byPlayer == null || !byPlayer.InventoryManager.TryGiveItemstack(droppedStack))
        {
            __instance.Api.World.SpawnItemEntity(droppedStack, __instance.Pos.ToVec3d().Add(0.5, 0.5, 0.5));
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
        if (__instance.Api?.Side != EnumAppSide.Server) return;
        if (__instance.Api.World.Calendar.TotalDays < __instance.matureTotalDays) return;

        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorCuttingHeredity>();
        if (heredity is { IsInitialized: true })
        {
            __state = heredity.Data.Clone();
        }
    }

    public static void Postfix(BEBehaviorFruitingBushCutting __instance, PlantHeredityData? __state)
    {
        if (__instance.Api?.Side != EnumAppSide.Server) return;

        var newBe = __instance.Api.World.BlockAccessor.GetBlockEntity(__instance.Pos);
        if (newBe == null) return;

        var beBush = newBe.GetBehavior<BEBehaviorFruitingBush>();
        if (beBush != null && beBush.BState.Traits.Length > 0)
        {
            beBush.BState.Traits = [];
            newBe.MarkDirty();
        }

        if (__state != null)
        {
            newBe.GetBehavior<BEBehaviorBushHeredity>()?.SetHeredity(__state);
        }
    }
}

[HarmonyPatch(typeof(BEBehaviorFruitingBush))]
public static class BushCuttingCooldownPatches
{
    private static readonly AccessTools.FieldRef<BEBehaviorFruitingBush, double> YearsBetweenCuttingsRef =
        AccessTools.FieldRefAccess<BEBehaviorFruitingBush, double>("yearsBetweenCuttings");

    [HarmonyPrefix]
    [HarmonyPatch("IsHarvestable")]
    public static void UpdateCooldownForHarvest(BEBehaviorFruitingBush __instance)
        => SyncCooldown(__instance);

    [HarmonyPrefix]
    [HarmonyPatch("GetBlockInfo")]
    public static void UpdateCooldownForHud(BEBehaviorFruitingBush __instance)
        => SyncCooldown(__instance);

    private static void SyncCooldown(BEBehaviorFruitingBush bush)
    {
        YearsBetweenCuttingsRef(bush) = bush.GetHealthState() switch
        {
            EnumFruitingBushHealthState.Bountiful  => 2.0 / 12.0, // ~2 months
            EnumFruitingBushHealthState.Healthy    => 4.0 / 12.0, // ~4 months
            EnumFruitingBushHealthState.Struggling => 8.0 / 12.0, // ~8 months
            _                                      => 1.0         // 12 months
        };
    }
}
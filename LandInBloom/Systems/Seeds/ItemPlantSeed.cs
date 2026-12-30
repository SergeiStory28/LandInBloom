// SPDX-License-Identifier: MPL-2.0

using System;
using HarmonyLib;
using System.Text;
using LandInBloom.Systems.Core;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.Seeds;

public class ItemPlantSeed : Item
{
    public string PlantKind => Attributes?["plantKind"].AsString("bush") ?? "bush";
    public string Species => Variant.TryGetValue("species", out var s) ? s : Code.Path;
    public float RequiredStratificationHours => Attributes?["stratificationHours"].AsFloat(240f) ?? 240f;
    public float SproutMinTemp => Attributes?["sproutMinTemp"].AsFloat(8f) ?? 8f;

    public override void OnCreatedByCrafting(ItemSlot[] allInputslots, ItemSlot outputSlot, IRecipeBase byRecipe)
    {
        base.OnCreatedByCrafting(allInputslots, outputSlot, byRecipe);
        if (outputSlot.Itemstack == null) return;
        
        foreach (var slot in allInputslots)
        {
            if (slot?.Itemstack == null) continue;
            var q = ProduceQuality.GetQuality(slot.Itemstack);
            if (q != EnumProduceQuality.Ordinary)
            {
                outputSlot.Itemstack.Attributes.SetInt(SeedData.SourceQualityKey, (int)q);
                break;
            }
        }
    }

    public override TransitionState[]? UpdateAndGetTransitionStates(IWorldAccessor world, ItemSlot inslot)
    {
        TryAdvanceColdStorageStratification(world, inslot);
        return base.UpdateAndGetTransitionStates(world, inslot);
    }

    public override void OnHeldInteractStart(
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        bool firstEvent,
        ref EnumHandHandling handling)
    {
        if (blockSel == null || slot.Itemstack == null) return;

        var world = byEntity.World;
        var soilPos = blockSel.Position;
        var placePos = soilPos.AddCopy(blockSel.Face);

        var soilBlock = world.BlockAccessor.GetBlock(soilPos);
        if (blockSel.Face != BlockFacing.UP || soilBlock.Fertility <= 0) return;

        var targetBlock = world.BlockAccessor.GetBlock(placePos);
        if (!targetBlock.IsReplacableBy(world.GetBlock(new AssetLocation("landinbloom:seedling-seed")))) return;

        var seedlingBlock = world.GetBlock(new AssetLocation("landinbloom:seedling-seed"));
        if (seedlingBlock == null) return;

        handling = EnumHandHandling.PreventDefault;

        if (world.Side == EnumAppSide.Server)
        {
            world.BlockAccessor.SetBlock(seedlingBlock.BlockId, placePos);
            if (world.BlockAccessor.GetBlockEntity(placePos) is BlockEntitySeedling be)
            {
                be.InitFromSeed(slot.Itemstack, this);
            }

            world.PlaySoundAt(new AssetLocation("game:sounds/block/dirt"), placePos, 0, null);

            if ((byEntity as EntityPlayer)?.Player?.WorldData.CurrentGameMode != EnumGameMode.Creative)
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }
        }
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
        if (inSlot.Itemstack == null) return;

        TryAdvanceColdStorageStratification(world, inSlot);

        var pedigree = SeedCrossPedigree.TryLoadFromTreeAttributes(inSlot.Itemstack.Attributes);
        var data = new PlantHeredityData();
        if (pedigree != null)
        {
            pedigree.AppendInfo(dsc, Species, withDebugInfo);
        }
        else if (data.TryLoadFromTreeAttributes(inSlot.Itemstack.Attributes))
        {
            PlantHudFormatter.AppendPlantInfo(dsc, data, withDebugInfo);
        }
        else
        {
            var srcQ = (EnumProduceQuality)inSlot.Itemstack.Attributes.GetAsInt(
                SeedData.SourceQualityKey, (int)EnumProduceQuality.Ordinary);
            string originNote = srcQ == EnumProduceQuality.Ordinary
                ? "Unpedigreed seed (Gen 1 on sprout)"
                : $"Unpedigreed seed from {srcQ} fruit (Gen 1 on sprout)";
            dsc.AppendLine($"<font color=\"#aaaaaa\">{originNote}</font>");
        }

        if (RequiredStratificationHours > 0f)
        {
            if (SeedData.IsStratified(inSlot.Itemstack, RequiredStratificationHours))
            {
                dsc.AppendLine("<font color=\"#84ff84\">Stratified (ready to sprout in spring)</font>");
            }
            else
            {
                float hoursPerDay = MathF.Max(1f, world.Calendar.HoursPerDay);
                int reqDays = Math.Max(1, (int)MathF.Ceiling(RequiredStratificationHours / hoursPerDay));
                int doneDays = SeedData.GetStratDays(inSlot.Itemstack);
                int pct = Math.Clamp((int)MathF.Round((doneDays / (float)reqDays) * 100f), 0, 99);
                dsc.AppendLine(
                    $"<font color=\"#7ec8ff\">Dormant seed: {pct}% stratified (plant in autumn or store cold at 6°C or below)</font>");
            }
        }
        else
        {
            dsc.AppendLine($"<font color=\"#ffd97d\">Tropical seed (sprouts at {SproutMinTemp:0}°C or warmer)</font>");
        }
    }

    internal void TryAdvanceColdStorageStratification(IWorldAccessor world, ItemSlot inSlot)
    {
        if (world.Side != EnumAppSide.Server || inSlot.Itemstack == null) return;
        if (RequiredStratificationHours <= 0f || SeedData.IsStratified(inSlot.Itemstack, RequiredStratificationHours))
            return;

        var containerPos = inSlot.Inventory?.Pos;
        if (containerPos == null)
        {
            if (SeedData.ClearContainerTracking(inSlot.Itemstack))
            {
                inSlot.MarkDirty();
            }
            return;
        }

        int currentDay = (int)world.Calendar.TotalDays;
        string currentContainer = $"{containerPos.X},{containerPos.Y},{containerPos.Z},{containerPos.dimension}";
        string? savedContainer = inSlot.Itemstack.Attributes.GetString(SeedData.StratContainerKey);
        int lastDay = inSlot.Itemstack.Attributes.GetAsInt(SeedData.StratLastDayKey, -1);

        if (lastDay < 0 || savedContainer != currentContainer || currentDay < lastDay)
        {
            inSlot.Itemstack.Attributes.SetInt(SeedData.StratLastDayKey, currentDay);
            inSlot.Itemstack.Attributes.SetString(SeedData.StratContainerKey, currentContainer);
            inSlot.MarkDirty();
            return;
        }

        int elapsedDays = currentDay - lastDay;
        if (elapsedDays <= 0) return;

        int maxSimDays = Math.Max(1, world.Calendar.DaysPerYear);
        int startDay = elapsedDays > maxSimDays ? currentDay - maxSimDays : lastDay;

        var baseClimate = world.BlockAccessor.GetClimateAt(containerPos, EnumGetClimateMode.WorldGenValues);
        if (baseClimate == null) return;

        var room = world.Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(containerPos);
        float cellarCoolingFactor = 0f;
        if (room != null &&
            room.IsSmallRoom &&
            room.ExitCount == 0 &&
            room.SkylightCount < room.NonSkylightCount)
        {
            int totalWalls = room.CoolingWallCount + room.NonCoolingWallCount;
            if (totalWalls > 0)
            {
                float wallRatio = (float)room.CoolingWallCount / totalWalls;
                cellarCoolingFactor = Math.Clamp(wallRatio / 0.75f, 0f, 1f);
            }
        }

        int stratDays = SeedData.GetStratDays(inSlot.Itemstack);
        for (int day = startDay; day < currentDay; day++)
        {
            var dayClimate = world.BlockAccessor.GetClimateAt(
                containerPos, baseClimate, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, day + 0.5);
            float ambientTemp = dayClimate?.Temperature ?? baseClimate.Temperature;
            float effectiveTemp = ambientTemp > 5f
                ? ambientTemp - (ambientTemp - 5f) * cellarCoolingFactor
                : ambientTemp;

            if (effectiveTemp <= 6f)
            {
                stratDays++;
            }
        }

        inSlot.Itemstack.Attributes.SetString(SeedData.StratContainerKey, currentContainer);
        SeedData.SetStratProgress(
            inSlot.Itemstack, stratDays, currentDay, RequiredStratificationHours, world.Calendar.HoursPerDay);
        inSlot.MarkDirty();
    }
}

[HarmonyPatch(typeof(BlockEntityContainer), "OnTick")]
public static class CellarSeedStratificationPatch
{
    public static void Postfix(BlockEntityContainer __instance)
    {
        if (__instance.Api?.Side != EnumAppSide.Server || __instance.Inventory == null) return;

        foreach (var slot in __instance.Inventory)
        {
            if (slot?.Itemstack?.Collectible is ItemPlantSeed seed)
            {
                seed.TryAdvanceColdStorageStratification(__instance.Api.World, slot);
            }
        }
    }
}

[HarmonyPatch(typeof(ItemSlot), nameof(ItemSlot.OnItemSlotModified))]
public static class SeedSlotTrackingCleanupPatch
{
    public static void Postfix(ItemSlot __instance)
    {
        if (__instance.Itemstack?.Collectible is not ItemPlantSeed) return;
        if (__instance.Inventory?.Pos == null)
        {
            SeedData.ClearContainerTracking(__instance.Itemstack);
        }
    }
}
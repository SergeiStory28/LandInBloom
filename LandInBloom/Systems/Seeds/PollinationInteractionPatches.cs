// SPDX-License-Identifier: MPL-2.0

using System.Text;
using HarmonyLib;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.FruitingBush;
using LandInBloom.Systems.FruitTree;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.Seeds;

public static class PollenFeatherHelper
{
    public const string PollenKey = "landinbloom:pollen";

    public static bool IsFeather(ItemStack? stack)
        => stack?.Collectible?.Code?.Path == "feather";

    public static bool HasPollen(ItemStack? stack)
        => IsFeather(stack) && stack!.Attributes.HasAttribute(PollenKey);

    public static bool TryCollectPollen(
        IWorldAccessor world,
        IPlayer byPlayer,
        ItemSlot slot,
        BlockPos pos,
        string plantKind,
        string species,
        PlantHeredityData data)
    {
        if (world.Side == EnumAppSide.Server)
        {
            if (slot.StackSize > 1)
            {
                var targetFeather = slot.TakeOut(1);
                slot.MarkDirty();
                StampPollen(targetFeather, plantKind, species, data);
                if (!byPlayer.InventoryManager.TryGiveItemstack(targetFeather, true))
                {
                    world.SpawnItemEntity(targetFeather, byPlayer.Entity.Pos.XYZ.Add(0, 0.5, 0));
                }
            }
            else if (slot.Itemstack != null)
            {
                StampPollen(slot.Itemstack, plantKind, species, data);
                slot.MarkDirty();
            }

            SpawnPollenEffects(world, pos);
        }

        return true;
    }

    public static bool TryApplyPollen(
        IWorldAccessor world,
        IPlayer byPlayer,
        ItemSlot slot,
        BlockPos pos,
        string targetKind,
        string targetSpecies,
        bool existingBeeBoost,
        out PollinationRecord? newRecord)
    {
        newRecord = null;
        var sub = slot.Itemstack?.Attributes.GetTreeAttribute(PollenKey);
        if (sub == null) return false;

        string pollenKind = sub.GetString("kind", "");
        string pollenSpecies = sub.GetString("species", "");
        var father = new PlantHeredityData();
        if (!father.TryLoadFromTreeAttributes(sub)) return false;

        if (pollenKind != targetKind || !Pollination.AreCompatible(targetKind, pollenSpecies, targetSpecies))
        {
            if (world.Side == EnumAppSide.Server)
            {
                (byPlayer as IServerPlayer)?.SendIngameError(
                    "incompatiblepollen",
                    $"Incompatible pollen ({pollenSpecies} cannot cross with {targetSpecies}).");
            }
            return true;
        }

        if (world.Side == EnumAppSide.Server)
        {
            bool beeBoosted = existingBeeBoost || PollinationScanner.HasNearbyBees(world, pos);
            newRecord = new PollinationRecord
            {
                Source = EnumPollinationSource.Hand,
                FatherSpecies = pollenSpecies,
                Father = father,
                BeeBoosted = beeBoosted
            };

            if (slot.StackSize > 1)
            {
                var usedFeather = slot.TakeOut(1);
                slot.MarkDirty();
                usedFeather.Attributes.RemoveAttribute(PollenKey);
                if (!byPlayer.InventoryManager.TryGiveItemstack(usedFeather, true))
                {
                    world.SpawnItemEntity(usedFeather, byPlayer.Entity.Pos.XYZ.Add(0, 0.5, 0));
                }
            }
            else if (slot.Itemstack != null)
            {
                slot.Itemstack.Attributes.RemoveAttribute(PollenKey);
                slot.MarkDirty();
            }

            SpawnPollenEffects(world, pos);
        }

        return true;
    }

    public static void GivePedigreedSeeds(
        IWorldAccessor world,
        IPlayer byPlayer,
        ItemSlot knifeSlot,
        BlockPos pos,
        string plantKind,
        string species,
        PlantHeredityData mother,
        PollinationRecord? pollination)
    {
        string code = plantKind == "tree"
            ? $"landinbloom:treeseed-{species}"
            : $"landinbloom:bushseed-{species}";
        var seedItem = world.GetItem(new AssetLocation(code));
        if (seedItem == null) return;

        var pedigree = SeedCrossPedigree.FromHarvest(mother, species, pollination);
        var seedStack = new ItemStack(seedItem, 2);
        pedigree.ToTreeAttributes(seedStack.Attributes);

        if (!byPlayer.InventoryManager.TryGiveItemstack(seedStack, true))
        {
            world.SpawnItemEntity(seedStack, pos.ToVec3d().Add(0.5, 0.5, 0.5));
        }

        if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative)
        {
            knifeSlot.Itemstack?.Collectible?.DamageItem(world, byPlayer.Entity, knifeSlot, 1);
            knifeSlot.MarkDirty();
        }

        world.PlaySoundAt(new AssetLocation("game:sounds/block/plant"), pos, 0, null);
    }

    private static void StampPollen(ItemStack feather, string kind, string species, PlantHeredityData data)
    {
        var sub = feather.Attributes.GetOrAddTreeAttribute(PollenKey);
        sub.SetString("kind", kind);
        sub.SetString("species", species);
        data.ToTreeAttributes(sub);
    }

    private static void SpawnPollenEffects(IWorldAccessor world, BlockPos pos)
    {
        world.PlaySoundAt(new AssetLocation("game:sounds/block/plant"), pos, 0, null);
        world.SpawnParticles(new SimpleParticleProperties
        {
            MinPos = pos.ToVec3d().Add(0.2, 0.3, 0.2),
            AddPos = new Vec3d(0.6, 0.5, 0.6),
            MinVelocity = new Vec3f(-0.3f, 0.15f, -0.3f),
            AddVelocity = new Vec3f(0.6f, 0.4f, 0.6f),
            MinQuantity = 8,
            AddQuantity = 6,
            Color = ColorUtil.ToRgba(230, 80, 225, 255),
            MinSize = 0.12f,
            MaxSize = 0.25f,
            LifeLength = 0.7f,
            GravityEffect = 0.15f,
            ParticleModel = EnumParticleModel.Cube
        });
    }
}

[HarmonyPatch(typeof(CollectibleObject))]
public static class FeatherPollenTooltipPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(CollectibleObject.GetHeldItemName))]
    public static void PrefixPollenFeatherName(ItemStack itemStack, ref string __result)
    {
        if (PollenFeatherHelper.HasPollen(itemStack))
        {
            __result = "Pollen-dusted " + __result;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(CollectibleObject.GetHeldItemInfo))]
    public static void AppendPollenFeatherInfo(ItemSlot inSlot, StringBuilder dsc)
    {
        if (!PollenFeatherHelper.HasPollen(inSlot.Itemstack)) return;

        var sub = inSlot.Itemstack!.Attributes.GetTreeAttribute(PollenFeatherHelper.PollenKey);
        if (sub == null) return;

        string species = sub.GetString("species", "unknown");
        var data = new PlantHeredityData();
        if (data.TryLoadFromTreeAttributes(sub))
        {
            string label = data.CultivarName
                ?? (data.Generation == 0
                    ? $"Wild Ecotype #{data.LineageId & 0xFFFF:X4}"
                    : $"Cultivar #{data.LineageId & 0xFFFF:X4}");
            dsc.AppendLine($"<font color=\"#ffd97d\">Pollen: {species} ({label}, Gen {data.Generation})</font>");
            dsc.AppendLine("<font color=\"#aaaaaa\">Right-click a flowering compatible plant to pollinate</font>");
        }
    }
}

[HarmonyPatch(typeof(BEBehaviorFruitingBush), nameof(BEBehaviorFruitingBush.OnBlockInteractStart))]
public static class BushPollinationInteractPatch
{
    public static bool Prefix(
        BEBehaviorFruitingBush __instance,
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel,
        ref EnumHandling handling,
        ref bool __result)
    {
        var heredity = __instance.Blockentity.GetBehavior<BEBehaviorBushHeredity>();
        if (heredity == null || heredity.Condition.IsDead) return true;

        var slot = byPlayer?.InventoryManager?.ActiveHotbarSlot;
        var held = slot?.Itemstack;
        if (held == null || slot == null) return true;

        string species = __instance.Block.Variant.TryGetValue("type", out var t) ? t : "";
        if (string.IsNullOrEmpty(species)) return true;

        if (PollenFeatherHelper.IsFeather(held) &&
            __instance.BState.Growthstate == EnumFruitingBushGrowthState.Flowering)
        {
            if (PollenFeatherHelper.HasPollen(held))
            {
                bool hadBee = heredity.CurrentPollination?.BeeBoosted == true;
                PollenFeatherHelper.TryApplyPollen(
                    world, byPlayer!, slot, blockSel.Position, "bush", species, hadBee, out var rec);
                if (rec != null)
                {
                    heredity.CurrentPollination = rec;
                    __instance.Blockentity.MarkDirty(true);
                }
            }
            else
            {
                PollenFeatherHelper.TryCollectPollen(
                    world, byPlayer!, slot, blockSel.Position, "bush", species, heredity.Data);
            }

            handling = EnumHandling.PreventDefault;
            __result = true;
            return false;
        }

        if (byPlayer!.Entity.Controls.Sneak &&
            held.Collectible?.Tool == EnumTool.Knife &&
            __instance.BState.Growthstate == EnumFruitingBushGrowthState.Ripe)
        {
            if (world.Side == EnumAppSide.Server)
            {
                PollenFeatherHelper.GivePedigreedSeeds(
                    world, byPlayer, slot, blockSel.Position, "bush", species, heredity.Data, heredity.CurrentPollination);

                __instance.BState.Growthstate = EnumFruitingBushGrowthState.Mature;
                __instance.BState.TransitionHoursLeft = __instance.GetHoursForNextStage();
                heredity.CurrentPollination = null;
                __instance.Blockentity.MarkDirty(true);
            }

            handling = EnumHandling.PreventDefault;
            __result = true;
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(BlockFruitTreePart), nameof(BlockFruitTreePart.OnBlockInteractStart))]
public static class TreePollinationInteractPatch
{
    private static readonly AccessTools.FieldRef<BlockEntityFruitTreePart, bool> HarvestedRef =
        AccessTools.FieldRefAccess<BlockEntityFruitTreePart, bool>("harvested");

    public static bool Prefix(
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel,
        ref bool __result)
    {
        var slot = byPlayer?.InventoryManager?.ActiveHotbarSlot;
        var held = slot?.Itemstack;
        if (held == null || slot == null) return true;

        bool isFeather = PollenFeatherHelper.IsFeather(held);
        bool isSneakKnife = byPlayer!.Entity.Controls.Sneak && held.Collectible?.Tool == EnumTool.Knife;
        if (!isFeather && !isSneakKnife) return true;

        if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is not BlockEntityFruitTreePart part)
            return true;
        if (string.IsNullOrEmpty(part.TreeType) || part.FoliageState == EnumFoliageState.Dead)
            return true;

        var partHeredity = part.GetBehavior<BEBehaviorFruitTreeHeredity>();
        var root = partHeredity?.GetRootBehavior();
        if (root == null || !root.TryGetHeredity(partHeredity, out var data))
            return true;
        if (root.TryGetCondition(partHeredity, out var cond) && cond.IsDead)
            return true;

        if (isFeather && part.FruitTreeState == EnumFruitTreeState.Flowering)
        {
            if (PollenFeatherHelper.HasPollen(held))
            {
                bool hadBee = root.TryGetPollination(partHeredity, out var existing) && existing.BeeBoosted;
                PollenFeatherHelper.TryApplyPollen(
                    world, byPlayer, slot, blockSel.Position, "tree", part.TreeType, hadBee, out var rec);
                if (rec != null)
                {
                    root.SetPollination(partHeredity, rec);
                    root.Blockentity.MarkDirty(true);
                }
            }
            else
            {
                PollenFeatherHelper.TryCollectPollen(
                    world, byPlayer, slot, blockSel.Position, "tree", part.TreeType, data);
            }

            __result = true;
            return false;
        }

        if (isSneakKnife && part.FoliageState == EnumFoliageState.Ripe && part.PartType != EnumTreePartType.Stem)
        {
            if (world.Side == EnumAppSide.Server)
            {
                root.TryGetPollination(partHeredity, out var poll);
                PollenFeatherHelper.GivePedigreedSeeds(
                    world, byPlayer, slot, blockSel.Position, "tree", part.TreeType, data, poll);

                part.FoliageState = EnumFoliageState.Plain;
                HarvestedRef(part) = true;
                part.MarkDirty(true);
            }

            __result = true;
            return false;
        }

        return true;
    }
}
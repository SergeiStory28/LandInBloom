// SPDX-License-Identifier: MPL-2.0

using System;
using System.Text;
using HarmonyLib;
using LandInBloom.Systems.Core;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.FruitTree;

[HarmonyPatch(typeof(BlockFruitTreeBranch))]
public static class FruitTreeCuttingItemPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(BlockFruitTreeBranch.GetDrops))]
    public static void StampDroppedCuttings(IWorldAccessor world, BlockPos pos, IPlayer? byPlayer, ItemStack[]? __result)
    {
        if (__result == null || world.Side != EnumAppSide.Server) return;

        var be = world.BlockAccessor.GetBlockEntity(pos) as BlockEntityFruitTreeBranch;
        if (be == null || string.IsNullOrEmpty(be.TreeType)) return;

        var heredity = be.GetBehavior<BEBehaviorFruitTreeHeredity>();
        var root = heredity?.GetRootBehavior();
        if (root == null || !root.DataByType.TryGetValue(be.TreeType, out var data)) return;

        bool choppingLiveBranch = be.PartType != EnumTreePartType.Cutting;
        int toolTier = byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible?.ToolTier ?? 2;
        var cutQuality = choppingLiveBranch
            ? FruitTreeGrafting.GetCutQualityFromToolTier(toolTier)
            : heredity?.CuttingQuality ?? EnumCutQuality.Standard;
        var woodMaturity = choppingLiveBranch && root.ConditionByType.TryGetValue(be.TreeType, out var cond)
            ? FruitTreeGrafting.GetWoodMaturityFromHardening(cond.WoodHardening)
            : heredity?.CuttingWood ?? EnumWoodMaturity.SemiHardwood;

        for (int i = 0; i < __result.Length; i++)
        {
            var stack = __result[i];
            if (stack?.Collectible is BlockFruitTreeBranch && stack.Collectible.Variant["type"] == "cutting")
            {
                if (choppingLiveBranch && cutQuality == EnumCutQuality.Bruised && world.Rand.NextDouble() < 0.25)
                {
                    var stick = world.GetItem(new AssetLocation("stick"));
                    if (stick != null)
                    {
                        __result[i] = new ItemStack(stick, 1);
                        continue;
                    }
                }

                data.CreateFromCutting(BEBehaviorFruitTreeHeredity.WildTreePlasticity)
                    .ToTreeAttributes(stack.Attributes);
                FruitTreeGrafting.SetCutQuality(stack, cutQuality);
                FruitTreeGrafting.SetWoodMaturity(stack, woodMaturity);
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(BlockFruitTreeBranch.GetHeldItemInfo))]
    public static void AppendCuttingInventoryInfo(ItemSlot inSlot, StringBuilder dsc, bool withDebugInfo)
    {
        if (inSlot.Itemstack?.Attributes == null) return;

        var data = new PlantHeredityData();
        if (data.TryLoadFromTreeAttributes(inSlot.Itemstack.Attributes))
        {
            PlantHudFormatter.AppendPlantInfo(dsc, data, withDebugInfo);
            
            var cutQuality = FruitTreeGrafting.GetCutQuality(inSlot.Itemstack);
            if (cutQuality == EnumCutQuality.Bruised)
                dsc.AppendLine("<font color=\"#ff8484\">Cut: Bruised</font>");
            else if (cutQuality == EnumCutQuality.Clean)
                dsc.AppendLine("<font color=\"#84ff84\">Cut: Clean</font>");
            
            var wood = FruitTreeGrafting.GetWoodMaturity(inSlot.Itemstack);
            if (wood == EnumWoodMaturity.Hardwood)
                dsc.AppendLine("<font color=\"#84ff84\">Wood: Hardwood</font>");
            else if (wood == EnumWoodMaturity.Softwood)
                dsc.AppendLine("<font color=\"#ffd97d\">Wood: Softwood</font>");
        }
    }
    
    [HarmonyPostfix]
    [HarmonyPatch(nameof(BlockFruitTreeBranch.GetHeldItemName))]
    public static void PrefixCuttingWoodName(ItemStack itemStack, ref string __result)
    {
        var wood = FruitTreeGrafting.GetWoodMaturity(itemStack);
        if (wood == EnumWoodMaturity.Hardwood) __result = "Hardwood " + __result;
        else if (wood == EnumWoodMaturity.Softwood) __result = "Softwood " + __result;
    }
}

[HarmonyPatch(typeof(BlockEntityFruitTreeBranch))]
public static class FruitTreeInitRootPatches
{
    [ThreadStatic]
    internal static PlantHeredityData? PendingCuttingHeredity;

    [ThreadStatic]
    internal static EnumCutQuality PendingCutQuality;

    [ThreadStatic]
    internal static EnumWoodMaturity PendingWoodMaturity;

    [HarmonyPrefix]
    [HarmonyPatch(nameof(BlockEntityFruitTreeBranch.InitTreeRoot))]
    public static void CaptureCuttingHeredity(ItemStack? parentPlantStack)
    {
        PendingCuttingHeredity = null;
        PendingCutQuality = FruitTreeGrafting.GetCutQuality(parentPlantStack);
        PendingWoodMaturity = FruitTreeGrafting.GetWoodMaturity(parentPlantStack);
        if (parentPlantStack?.Attributes == null) return;

        var data = new PlantHeredityData();
        if (data.TryLoadFromTreeAttributes(parentPlantStack.Attributes))
        {
            PendingCuttingHeredity = data;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(BlockEntityFruitTreeBranch.InitTreeRoot))]
    public static void ApplyCuttingQuality(BlockEntityFruitTreeBranch __instance)
    {
        if (__instance.PartType != EnumTreePartType.Cutting) return;
        if (PendingCutQuality == EnumCutQuality.Standard && PendingWoodMaturity == EnumWoodMaturity.SemiHardwood)
            return;

        var heredity = __instance.GetBehavior<BEBehaviorFruitTreeHeredity>();
        if (heredity != null)
        {
            heredity.CuttingQuality = PendingCutQuality;
            heredity.CuttingWood = PendingWoodMaturity;
            __instance.MarkDirty(true);
        }
    }

    [HarmonyFinalizer]
    [HarmonyPatch(nameof(BlockEntityFruitTreeBranch.InitTreeRoot))]
    public static void ClearCuttingHeredity()
    {
        PendingCuttingHeredity = null;
        PendingCutQuality = EnumCutQuality.Standard;
        PendingWoodMaturity = EnumWoodMaturity.SemiHardwood;
    }
}

[HarmonyPatch(typeof(BlockFruitTreePart), nameof(BlockFruitTreePart.OnBlockInteractStart))]
public static class FruitTreeSealantPatch
{
    public static bool Prefix(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, ref bool __result)
    {
        var slot = byPlayer?.InventoryManager?.ActiveHotbarSlot;
        string? itemPath = slot?.Itemstack?.Collectible?.Code?.Path;
        if (itemPath is not ("beeswax" or "resin")) return true;

        var be = world.BlockAccessor.GetBlockEntity(blockSel.Position) as BlockEntityFruitTreeBranch;
        if (be == null || be.PartType != EnumTreePartType.Cutting || be.FoliageState == EnumFoliageState.Dead)
            return true;

        var heredity = be.GetBehavior<BEBehaviorFruitTreeHeredity>();
        if (heredity == null || heredity.IsSealed) return true;

        if (world.Side == EnumAppSide.Server)
        {
            heredity.GraftSealant = itemPath;
            if (byPlayer!.WorldData.CurrentGameMode != EnumGameMode.Creative)
            {
                slot!.TakeOut(1);
                slot.MarkDirty();
            }
            world.PlaySoundAt(new AssetLocation("sounds/player/clayform"), blockSel.Position, 0, null);

            int color = itemPath == "beeswax"
                ? ColorUtil.ToRgba(220, 75, 200, 235)
                : ColorUtil.ToRgba(220, 35, 120, 215);

            world.SpawnParticles(new SimpleParticleProperties
            {
                MinPos = blockSel.Position.ToVec3d().Add(0.25, 0.25, 0.25),
                AddPos = new Vec3d(0.5, 0.5, 0.5),
                MinVelocity = new Vec3f(-0.4f, 0.1f, -0.4f),
                AddVelocity = new Vec3f(0.8f, 0.6f, 0.8f),
                MinQuantity = 8,
                AddQuantity = 6,
                Color = color,
                MinSize = 0.15f,
                MaxSize = 0.35f,
                LifeLength = 0.6f,
                GravityEffect = 0.35f,
                ParticleModel = EnumParticleModel.Cube
            });
            be.MarkDirty(true);
        }

        __result = true;
        return false;
    }
}

[HarmonyPatch(typeof(FruitTreeGrowingBranchBH))]
public static class FruitTreeSurvivalChancePatches
{
    public readonly record struct SavedChance(FruitTreeTypeProperties Props, bool IsVertical, float Original);

    [HarmonyPrefix]
    [HarmonyPatch("TryGrow")]
    public static void OverrideTryGrowChance(FruitTreeGrowingBranchBH __instance, out SavedChance? __state)
    {
        __state = null;
        if (__instance.Blockentity is not BlockEntityFruitTreeBranch ownBe) return;
        if (ownBe.PartType != EnumTreePartType.Cutting || string.IsNullOrEmpty(ownBe.TreeType)) return;

        var branchBlock = __instance.Api.World.GetBlock(ownBe.Block.CodeWithVariant("type", "branch")) as BlockFruitTreeBranch
                          ?? ownBe.blockBranch;
        if (branchBlock?.TypeProps == null || !branchBlock.TypeProps.TryGetValue(ownBe.TreeType, out var typeProps))
            return;

        bool isVertical = ownBe.GrowthDir.IsVertical;
        float original = isVertical ? typeProps.CuttingRootingChance : typeProps.CuttingGraftChance;
        float dynamicChance = ComputeCuttingChance(__instance, ownBe);

        if (isVertical) typeProps.CuttingRootingChance = dynamicChance;
        else typeProps.CuttingGraftChance = dynamicChance;

        __state = new SavedChance(typeProps, isVertical, original);
    }

    [HarmonyFinalizer]
    [HarmonyPatch("TryGrow")]
    public static void RestoreTryGrowChance(SavedChance? __state)
    {
        if (__state is not { } s) return;
        if (s.IsVertical) s.Props.CuttingRootingChance = s.Original;
        else s.Props.CuttingGraftChance = s.Original;
    }

    [HarmonyPrefix]
    [HarmonyPatch(nameof(FruitTreeGrowingBranchBH.GetBlockInfo))]
    public static bool RenderCuttingSurvivalHud(FruitTreeGrowingBranchBH __instance, StringBuilder dsc)
    {
        if (__instance.Blockentity is not BlockEntityFruitTreeBranch ownBe) return true;
        if (ownBe.PartType != EnumTreePartType.Cutting) return true;

        if (ownBe.FoliageState == EnumFoliageState.Dead)
        {
            dsc.AppendLine("<font color=\"#ff8080\">Dead tree cutting</font>");
            return false;
        }

        dsc.AppendLine("Establishing tree cutting");
        if (!string.IsNullOrEmpty(ownBe.TreeType))
        {
            float chance = ComputeCuttingChance(__instance, ownBe);
            dsc.AppendLine($"{MathF.Round(chance * 100f):0}% survival chance");
        }
        return false;
    }

    private static float ComputeCuttingChance(FruitTreeGrowingBranchBH bh, BlockEntityFruitTreeBranch ownBe)
    {
        var api = bh.Api ?? ownBe.Api;
        var cuttingHeredity = ownBe.GetBehavior<BEBehaviorFruitTreeHeredity>();
        var rootHeredity = cuttingHeredity?.GetRootBehavior();
        var rootBranch = rootHeredity?.Blockentity as BlockEntityFruitTreeBranch;

        float climateFactor = 1f;
        if (rootHeredity != null && rootHeredity.DataByType.TryGetValue(ownBe.TreeType, out var data))
        {
            var climate = api.World.BlockAccessor.GetClimateAt(ownBe.Pos, EnumGetClimateMode.WorldGenValues);
            if (climate != null)
            {
                climateFactor = Plasticity.GetClimateYieldFactor(data, climate.WorldGenTemperature, climate.WorldgenRainfall);
            }
        }

        int soilFertility = api.World.BlockAccessor.GetBlock(ownBe.Pos.DownCopy()).Fertility;
        bool isRootingInSoil = ownBe.GrowthDir.IsVertical && soilFertility > 0;

        float dynamicChance = FruitTreeGrafting.ComputeSurvivalChance(
            isRootingInSoil,
            ownBe.TreeType,
            rootBranch?.TreeType,
            soilFertility,
            climateFactor,
            cuttingHeredity?.CuttingQuality ?? EnumCutQuality.Standard,
            cuttingHeredity?.IsSealed ?? false,
            cuttingHeredity?.CuttingWood ?? EnumWoodMaturity.SemiHardwood);

        return MathF.Round(dynamicChance * 100f) / 100f;
    }
}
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
        if (root == null || !root.TryGetHeredity(heredity, out var data)) return;

        bool choppingLiveBranch = be.PartType != EnumTreePartType.Cutting;
        int toolTier = byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible?.ToolTier ?? 2;
        var cutQuality = choppingLiveBranch
            ? FruitTreeGrafting.GetCutQualityFromToolTier(toolTier)
            : heredity?.CuttingQuality ?? EnumCutQuality.Standard;
        bool hasCond = root.TryGetCondition(heredity, out var cond);
        var woodMaturity = choppingLiveBranch && hasCond
            ? FruitTreeGrafting.GetWoodMaturityFromHardening(cond.WoodHardening)
            : heredity?.CuttingWood ?? EnumWoodMaturity.SemiHardwood;

        for (int i = 0; i < __result.Length; i++)
        {
            var stack = __result[i];
            if (stack?.Collectible is BlockFruitTreeBranch && stack.Collectible.Variant["type"] == "cutting")
            {
                if (hasCond && cond.IsDead)
                {
                    var firewood = world.GetItem(new AssetLocation("firewood"));
                    if (firewood != null)
                    {
                        __result[i] = new ItemStack(firewood, 2);
                        continue;
                    }
                }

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

    [ThreadStatic]
    internal static BlockEntityFruitTreeBranch? PendingInitBranch;

    [ThreadStatic]
    internal static string? PendingResolvedKey;

    [HarmonyPrefix]
    [HarmonyPatch(nameof(BlockEntityFruitTreeBranch.InitTreeRoot))]
    public static void CaptureCuttingHeredity(BlockEntityFruitTreeBranch __instance, ItemStack? parentPlantStack)
    {
        PendingCuttingHeredity = null;
        PendingInitBranch = __instance;
        PendingResolvedKey = null;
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
        var heredity = __instance.GetBehavior<BEBehaviorFruitTreeHeredity>();
        if (heredity == null) return;

        bool dirty = false;

        if (!string.IsNullOrEmpty(PendingResolvedKey) && PendingResolvedKey != __instance.TreeType)
        {
            heredity.PartHeredityKey = PendingResolvedKey;
            dirty = true;
        }

        if (__instance.PartType == EnumTreePartType.Cutting &&
            (PendingCutQuality != EnumCutQuality.Standard || PendingWoodMaturity != EnumWoodMaturity.SemiHardwood))
        {
            heredity.CuttingQuality = PendingCutQuality;
            heredity.CuttingWood = PendingWoodMaturity;
            dirty = true;
        }

        if (dirty) __instance.MarkDirty(true);
    }

    [HarmonyFinalizer]
    [HarmonyPatch(nameof(BlockEntityFruitTreeBranch.InitTreeRoot))]
    public static void ClearCuttingHeredity()
    {
        PendingCuttingHeredity = null;
        PendingInitBranch = null;
        PendingResolvedKey = null;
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
    private static readonly AccessTools.FieldRef<FruitTreeProperties, FruitingStateChangeDelegate?> StateChangeHandlersRef =
        AccessTools.FieldRefAccess<FruitTreeProperties, FruitingStateChangeDelegate?>("OnFruitingStateChange");

    private static readonly AccessTools.FieldRef<FruitTreeProperties, EnumFruitTreeState> StateFieldRef =
        AccessTools.FieldRefAccess<FruitTreeProperties, EnumFruitTreeState>("state");

    public readonly record struct SavedChance(
        FruitTreeTypeProperties Props,
        bool IsVertical,
        float Original,
        FruitTreeProperties? ProtectedTreeProps,
        EnumFruitTreeState SavedState,
        FruitingStateChangeDelegate? SavedHandlers,
        BEBehaviorFruitTreeHeredity? RootHeredity,
        string? SecondaryKey);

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

        FruitTreeProperties? protectedProps = null;
        EnumFruitTreeState savedState = EnumFruitTreeState.Young;
        FruitingStateChangeDelegate? savedHandlers = null;
        BEBehaviorFruitTreeHeredity? rootHeredity = null;
        string? secondaryKey = null;

        var cuttingHeredity = ownBe.GetBehavior<BEBehaviorFruitTreeHeredity>();
        if (!string.IsNullOrEmpty(cuttingHeredity?.PartHeredityKey))
        {
            rootHeredity = cuttingHeredity.GetRootBehavior();
            var rootBh = rootHeredity?.Blockentity.GetBehavior<FruitTreeRootBH>();
            if (rootBh != null &&
                rootBh.propsByType.TryGetValue(ownBe.TreeType, out var existingProps) &&
                existingProps.State != EnumFruitTreeState.Dead)
            {
                protectedProps = existingProps;
                savedState = StateFieldRef(existingProps);
                savedHandlers = StateChangeHandlersRef(existingProps);
                StateChangeHandlersRef(existingProps) = null;
                secondaryKey = cuttingHeredity.PartHeredityKey;
            }
        }

        __state = new SavedChance(
            typeProps, isVertical, original,
            protectedProps, savedState, savedHandlers,
            rootHeredity, secondaryKey);
    }

    [HarmonyFinalizer]
    [HarmonyPatch("TryGrow")]
    public static void RestoreTryGrowChance(FruitTreeGrowingBranchBH __instance, SavedChance? __state)
    {
        if (__state is not { } s) return;
        if (s.IsVertical) s.Props.CuttingRootingChance = s.Original;
        else s.Props.CuttingGraftChance = s.Original;

        if (s.ProtectedTreeProps != null)
        {
            var newlyAddedHandlers = StateChangeHandlersRef(s.ProtectedTreeProps);
            StateFieldRef(s.ProtectedTreeProps) = s.SavedState;
            StateChangeHandlersRef(s.ProtectedTreeProps) =
                (FruitingStateChangeDelegate?)Delegate.Combine(s.SavedHandlers, newlyAddedHandlers);
            newlyAddedHandlers?.Invoke(s.SavedState);

            if (__instance.Blockentity is BlockEntityFruitTreeBranch ownBe &&
                ownBe.FoliageState == EnumFoliageState.Dead &&
                s.RootHeredity != null &&
                !string.IsNullOrEmpty(s.SecondaryKey))
            {
                s.RootHeredity.DataByType.Remove(s.SecondaryKey);
                s.RootHeredity.ConditionByType.Remove(s.SecondaryKey);
                s.RootHeredity.PollinationByType.Remove(s.SecondaryKey);
                s.RootHeredity.Blockentity.MarkDirty(true);
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch("TryGrowTo")]
    public static void PropagatePartHeredityKey(
        FruitTreeGrowingBranchBH __instance,
        BlockFacing facing,
        int len,
        bool __result)
    {
        if (!__result || __instance.Api?.Side != EnumAppSide.Server) return;

        var parentHeredity = __instance.Blockentity.GetBehavior<BEBehaviorFruitTreeHeredity>();
        if (string.IsNullOrEmpty(parentHeredity?.PartHeredityKey)) return;

        var childPos = __instance.Blockentity.Pos.AddCopy(facing, len);
        var childHeredity = __instance.Api.World.BlockAccessor
            .GetBlockEntity(childPos)?
            .GetBehavior<BEBehaviorFruitTreeHeredity>();
        if (childHeredity != null)
        {
            childHeredity.PartHeredityKey = parentHeredity.PartHeredityKey;
            childHeredity.Blockentity.MarkDirty(true);
        }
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
        if (rootHeredity != null && rootHeredity.TryGetHeredity(cuttingHeredity, out var data))
        {
            var climate = api.World.BlockAccessor.GetClimateAt(ownBe.Pos, EnumGetClimateMode.WorldGenValues);
            if (climate != null)
            {
                climateFactor = Plasticity.GetClimateYieldFactor(data, climate.WorldGenTemperature, climate.WorldgenRainfall);
            }
        }

        int soilFertility = api.World.BlockAccessor.GetBlock(ownBe.Pos.DownCopy()).Fertility;
        bool isRootingInSoil = ownBe.GrowthDir.IsVertical && soilFertility > 0;
        string? stockType = rootBranch?.TreeType;
        if (!isRootingInSoil && ownBe.GrowthDir.IsVertical)
        {
            var belowBranch = api.World.BlockAccessor.GetBlockEntity(ownBe.Pos.DownCopy()) as BlockEntityFruitTreeBranch;
            stockType = belowBranch?.TreeType ?? stockType;
        }

        float dynamicChance = FruitTreeGrafting.ComputeSurvivalChance(
            isRootingInSoil,
            ownBe.TreeType,
            stockType,
            soilFertility,
            climateFactor,
            cuttingHeredity?.CuttingQuality ?? EnumCutQuality.Standard,
            cuttingHeredity?.IsSealed ?? false,
            cuttingHeredity?.CuttingWood ?? EnumWoodMaturity.SemiHardwood);

        return MathF.Round(dynamicChance * 100f) / 100f;
    }
}
// SPDX-License-Identifier: MPL-2.0

using System;
using System.Text;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.FruitingBush;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.Seeds;

public class BlockEntitySeedling : BlockEntity
{
    public string PlantKind { get; private set; } = "bush";
    public string Species { get; private set; } = "";
    public PlantHeredityData Data { get; private set; } = new();
    public PlantConditionState Condition { get; private set; } = new();

    public float StratificationHours { get; private set; }
    public float RequiredStratificationHours { get; private set; } = 240f;
    public float SproutMinTemp { get; private set; } = 8f;

    public bool IsSprouted { get; private set; }
    public float GrowthDays { get; private set; }
    public float RequiredSproutDays => PlantKind == "tree" ? 14f : 10f;

    private double lastTickTotalDays;
    private bool isInitialized;
    private bool hasHeredity;
    private EnumProduceQuality sourceQuality = EnumProduceQuality.Ordinary;
    private SeedCrossPedigree? pendingPedigree;

    public bool IsStratified => RequiredStratificationHours <= 0f || StratificationHours >= RequiredStratificationHours;

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);

        if (api.Side == EnumAppSide.Server)
        {
            if (lastTickTotalDays <= 0) lastTickTotalDays = api.World.Calendar.TotalDays;
            RegisterGameTickListener(OnServerTick, 5000, api.World.Rand.Next(5000));
        }
    }

    public void InitFromSeed(ItemStack seedStack, ItemPlantSeed seedItem)
    {
        PlantKind = seedItem.PlantKind;
        Species = seedItem.Species;
        RequiredStratificationHours = seedItem.RequiredStratificationHours;
        SproutMinTemp = seedItem.SproutMinTemp;
        IsSprouted = false;
        GrowthDays = 0f;
        lastTickTotalDays = Api.World.Calendar.TotalDays;

        if (SeedData.IsStratified(seedStack, RequiredStratificationHours))
        {
            StratificationHours = RequiredStratificationHours;
        }
        else
        {
            StratificationHours = SeedData.GetStratDays(seedStack) * Api.World.Calendar.HoursPerDay;
        }

        var loadedPedigree = SeedCrossPedigree.TryLoadFromTreeAttributes(seedStack.Attributes);
        var loaded = new PlantHeredityData();
        if (loadedPedigree != null)
        {
            pendingPedigree = loadedPedigree;
            Data = new PlantHeredityData();
            hasHeredity = false;
            sourceQuality = EnumProduceQuality.Ordinary;
        }
        else if (loaded.TryLoadFromTreeAttributes(seedStack.Attributes))
        {
            pendingPedigree = null;
            Data = loaded;
            hasHeredity = true;
            sourceQuality = EnumProduceQuality.Ordinary;
        }
        else
        {
            pendingPedigree = null;
            Data = new PlantHeredityData();
            hasHeredity = false;
            sourceQuality = (EnumProduceQuality)seedStack.Attributes.GetAsInt(
                SeedData.SourceQualityKey, (int)EnumProduceQuality.Ordinary);
        }

        Condition = new PlantConditionState { WoodHardening = 0.05f };
        isInitialized = true;
        MarkDirty(true);
    }

    public ItemStack? CreateReturnSeedStack()
    {
        string code = PlantKind == "tree"
            ? $"landinbloom:treeseed-{Species}"
            : $"landinbloom:bushseed-{Species}";
        var item = Api.World.GetItem(new AssetLocation(code));
        if (item == null) return null;

        var stack = new ItemStack(item);
        if (hasHeredity)
        {
            Data.ToTreeAttributes(stack.Attributes);
        }
        else if (pendingPedigree != null)
        {
            pendingPedigree.ToTreeAttributes(stack.Attributes);
        }
        else if (sourceQuality != EnumProduceQuality.Ordinary)
        {
            stack.Attributes.SetInt(SeedData.SourceQualityKey, (int)sourceQuality);
        }

        if (IsStratified && RequiredStratificationHours > 0f)
        {
            SeedData.SetStratified(stack);
        }
        else if (StratificationHours > 0f)
        {
            int days = (int)MathF.Floor(StratificationHours / MathF.Max(1f, Api.World.Calendar.HoursPerDay));
            SeedData.SetStratProgress(
                stack, days, (int)Api.World.Calendar.TotalDays,
                RequiredStratificationHours, Api.World.Calendar.HoursPerDay);
            SeedData.ClearContainerTracking(stack);
        }

        return stack;
    }

    private void OnServerTick(float dt)
    {
        if (!isInitialized) return;

        var world = Api.World;
        double totalDays = world.Calendar.TotalDays;
        double elapsedDays = totalDays - lastTickTotalDays;
        if (elapsedDays < 0)
        {
            lastTickTotalDays = totalDays;
            MarkDirty();
            return;
        }
        if (elapsedDays < 1.0 / 3.0) return;

        double maxBackfillDays = Math.Max(1.0, world.Calendar.DaysPerYear);
        if (elapsedDays > maxBackfillDays)
        {
            lastTickTotalDays = totalDays - maxBackfillDays;
            elapsedDays = maxBackfillDays;
        }

        var baseClimate = world.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.WorldGenValues);
        if (baseClimate == null) return;

        float hoursPerDay = world.Calendar.HoursPerDay;
        int soilFertility = world.BlockAccessor.GetBlock(Pos.DownCopy()).Fertility;
        float soilSpeed = soilFertility switch
        {
            >= 300 => 1.30f,
            >= 250 => 1.15f,
            >= 200 => 1.00f,
            _      => 0.80f
        };
        float sproutColdOffset = hasHeredity
            ? Data.ColdHardinessOffset
            : (pendingPedigree?.GetExpectedColdHardiness(Species) ?? 0f);
        float effectiveSproutTemp = (hasHeredity || pendingPedigree != null)
            ? MathF.Max(3f, SproutMinTemp - MathF.Max(0f, sproutColdOffset) * 0.4f)
            : SproutMinTemp;
        float greenhouseBonus = ClimateHelper.GetGreenhouseTempBonus(world, Pos);

        double stepDays = elapsedDays > 10.0 ? 0.5 : 1.0 / 3.0;
        bool dirty = false;

        for (double day = lastTickTotalDays; day < totalDays; day += stepDays)
        {
            double dtDays = Math.Min(stepDays, totalDays - day);
            float dtHours = (float)(dtDays * hoursPerDay);

            double dayFloor = Math.Floor(day);
            double sampleDay = stepDays >= 0.5
                ? dayFloor + ((day - dayFloor) < 0.5 ? 0.17 : 0.58)
                : day + dtDays * 0.5;
            bool isLiveStep = totalDays - (day + dtDays) < 0.05 && dtDays <= 0.5;
            var dayClimate = isLiveStep
                ? world.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.NowValues)
                : world.BlockAccessor.GetClimateAt(
                    Pos, baseClimate, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, sampleDay);
            float tempC = (dayClimate?.Temperature ?? baseClimate.Temperature) + greenhouseBonus;

            if (!IsSprouted)
            {
                if (!IsStratified && tempC <= 6f)
                {
                    StratificationHours = MathF.Min(RequiredStratificationHours, StratificationHours + dtHours);
                    dirty = true;
                }

                if (IsStratified && tempC >= effectiveSproutTemp)
                {
                    if (!hasHeredity)
                    {
                        if (pendingPedigree != null)
                        {
                            Data = Pollination.CreateCrossedSeedHeredity(
                                pendingPedigree.Mother,
                                pendingPedigree.Father,
                                Species,
                                pendingPedigree.FatherSpecies,
                                Pos,
                                world.Seed,
                                world.Rand);
                            pendingPedigree = null;
                        }
                        else
                        {
                            Data = SeedData.CreateExtractedSeedlingHeredity(
                                world, Pos, baseClimate, PlantKind, Species, sourceQuality, world.Rand);
                        }

                        hasHeredity = true;
                        effectiveSproutTemp = MathF.Max(3f, SproutMinTemp - MathF.Max(0f, Data.ColdHardinessOffset) * 0.4f);
                    }

                    IsSprouted = true;
                    var sproutBlock = world.GetBlock(new AssetLocation("landinbloom:seedling-sprout"));
                    if (sproutBlock != null)
                    {
                        world.BlockAccessor.ExchangeBlock(sproutBlock.BlockId, Pos);
                    }
                    dirty = true;
                }
            }
            else
            {
                float fragility = 1f + Math.Min(Data.InbreedingDepth, 5) * 0.12f;
                float sproutFrostLim = -3f - MathF.Max(0f, Data.ColdHardinessOffset) * 0.25f;
                if (tempC < sproutFrostLim)
                {
                    Condition.FrostDamage = MathF.Min(1f, Condition.FrostDamage + (sproutFrostLim - tempC) * dtHours * 0.02f * fragility);
                    dirty = true;
                }
                else if (tempC > 40f + Data.HeatToleranceOffset)
                {
                    float heatLim = 40f + Data.HeatToleranceOffset;
                    Condition.HeatDamage = MathF.Min(1f, Condition.HeatDamage + (tempC - heatLim) * dtHours * 0.02f * fragility);
                    dirty = true;
                }
                else if (tempC >= effectiveSproutTemp)
                {
                    float vigorSpeed = MathF.Max(0.55f, 1f - Data.InbreedingDepth * 0.12f);
                    GrowthDays += (float)dtDays * soilSpeed * vigorSpeed;
                    float heal = (dtHours * 0.003f) / fragility;
                    Condition.FrostDamage = MathF.Max(0f, Condition.FrostDamage - heal);
                    Condition.HeatDamage = MathF.Max(0f, Condition.HeatDamage - heal);
                    dirty = true;
                }

                if (Condition.IsDead)
                {
                    world.BlockAccessor.SetBlock(0, Pos);
                    return;
                }

                if (GrowthDays >= RequiredSproutDays)
                {
                    GraduateSeedling();
                    return;
                }
            }
        }

        lastTickTotalDays = totalDays;
        if (dirty) MarkDirty(true);
    }

    private void GraduateSeedling()
    {
        if (PlantKind == "tree")
        {
            GraduateToTree();
        }
        else
        {
            GraduateToBush();
        }
    }

    private void GraduateToBush()
    {
        var bushBlock = Api.World.GetBlock(new AssetLocation($"game:fruitingbush-grown-{Species}-free"));
        if (bushBlock == null) return;

        var inherited = Data.Clone();
        Api.World.BlockAccessor.SetBlock(bushBlock.BlockId, Pos);

        var newBe = Api.World.BlockAccessor.GetBlockEntity(Pos);
        newBe?.GetBehavior<BEBehaviorFruitingBush>()?.OnGrownFromCutting(null);

        var bushHeredity = newBe?.GetBehavior<BEBehaviorBushHeredity>();
        if (bushHeredity != null)
        {
            bushHeredity.SetHeredity(inherited);
            bushHeredity.Condition.WoodHardening = 0.10f;
            bushHeredity.Blockentity.MarkDirty(true);
        }
    }

    private void GraduateToTree()
    {
        var branchBlock = Api.World.GetBlock(new AssetLocation("game:fruittree-branch"));
        if (branchBlock == null) return;

        var branchStack = new ItemStack(branchBlock);
        branchStack.Attributes.SetString("type", Species);
        Data.ToTreeAttributes(branchStack.Attributes);

        Api.World.BlockAccessor.SetBlock(branchBlock.BlockId, Pos, branchStack);

        if (Api.World.BlockAccessor.GetBlockEntity(Pos) is BlockEntityFruitTreeBranch beBranch)
        {
            beBranch.MarkDirty(true);
        }
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
    {
        base.FromTreeAttributes(tree, worldAccessForResolve);
        PlantKind = tree.GetString("plantKind", "bush");
        Species = tree.GetString("species", "");
        StratificationHours = tree.GetFloat("stratHours");
        RequiredStratificationHours = tree.GetFloat("reqStratHours", 240f);
        SproutMinTemp = tree.GetFloat("sproutMinTemp", 8f);
        IsSprouted = tree.GetBool("isSprouted");
        GrowthDays = tree.GetFloat("growthDays");
        lastTickTotalDays = tree.GetDouble("lastTickTotalDays");
        hasHeredity = Data.TryLoadFromTreeAttributes(tree);
        pendingPedigree = SeedCrossPedigree.TryLoadFromTreeAttributes(tree);
        sourceQuality = (EnumProduceQuality)tree.GetAsInt("sourceQuality", (int)EnumProduceQuality.Ordinary);
        isInitialized = tree.GetBool("isInitialized", hasHeredity || pendingPedigree != null);
        Condition.TryLoadFromTreeAttributes(tree);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree.SetString("plantKind", PlantKind);
        tree.SetString("species", Species);
        tree.SetFloat("stratHours", StratificationHours);
        tree.SetFloat("reqStratHours", RequiredStratificationHours);
        tree.SetFloat("sproutMinTemp", SproutMinTemp);
        tree.SetBool("isSprouted", IsSprouted);
        tree.SetFloat("growthDays", GrowthDays);
        tree.SetDouble("lastTickTotalDays", lastTickTotalDays);
        tree.SetBool("isInitialized", isInitialized);
        if (sourceQuality != EnumProduceQuality.Ordinary) tree.SetInt("sourceQuality", (int)sourceQuality);
        if (hasHeredity) Data.ToTreeAttributes(tree);
        if (pendingPedigree != null) pendingPedigree.ToTreeAttributes(tree);
        Condition.ToTreeAttributes(tree);
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);
        if (!isInitialized) return;

        bool showDebug = Api is ICoreClientAPI capi && capi.Settings.Bool["extendedDebugInfo"];
        if (hasHeredity)
        {
            PlantHudFormatter.AppendPlantInfo(dsc, Data, showDebug, IsSprouted ? Condition : null);
        }
        else if (pendingPedigree != null)
        {
            pendingPedigree.AppendInfo(dsc, Species, showDebug);
        }
        else
        {
            string originNote = sourceQuality == EnumProduceQuality.Ordinary
                ? "Unpedigreed seed (Gen 1 on sprout)"
                : $"Unpedigreed seed from {sourceQuality} fruit (Gen 1 on sprout)";
            dsc.AppendLine($"<font color=\"#aaaaaa\">{originNote}</font>");
        }

        if (!IsSprouted)
        {
            if (!IsStratified)
            {
                int pct = Math.Clamp((int)MathF.Round((StratificationHours / RequiredStratificationHours) * 100f), 0, 99);
                dsc.AppendLine($"<font color=\"#7ec8ff\">Stratifying: {pct}% (needs 6°C or colder)</font>");
            }
            else
            {
                float coldOffset = hasHeredity
                    ? Data.ColdHardinessOffset
                    : (pendingPedigree?.GetExpectedColdHardiness(Species) ?? 0f);
                float wakeTemp = (hasHeredity || pendingPedigree != null)
                    ? MathF.Max(3f, SproutMinTemp - MathF.Max(0f, coldOffset) * 0.4f)
                    : SproutMinTemp;
                dsc.AppendLine($"<font color=\"#84ff84\">Stratified, sprouts at {wakeTemp:0.#}°C or warmer</font>");
            }
        }
        else
        {
            int pct = Math.Clamp((int)MathF.Round((GrowthDays / RequiredSproutDays) * 100f), 0, 100);
            dsc.AppendLine($"<font color=\"#84ff84\">Seedling growth: {pct}%</font>");
        }
    }
}
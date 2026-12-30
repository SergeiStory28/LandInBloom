// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using LandInBloom.Systems.Core;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.Seeds;

public static class SeedData
{
    public const string StratifiedKey = "landinbloom:stratified";
    public const string StratDaysKey = "landinbloom:stratDays";
    public const string StratLastDayKey = "landinbloom:stratLastDay";
    public const string StratContainerKey = "landinbloom:stratContainer";
    public const string SourceQualityKey = "landinbloom:sourceQuality";

    public const float ExtractedSeedPlasticity = 0.32f;

    public static bool IsStratified(ItemStack stack, float requiredHours)
    {
        if (requiredHours <= 0f) return true;
        return stack.Attributes.GetBool(StratifiedKey, false);
    }

    public static int GetStratDays(ItemStack stack)
        => stack.Attributes.GetAsInt(StratDaysKey, 0);

    public static void SetStratified(ItemStack stack)
    {
        stack.Attributes.SetBool(StratifiedKey, true);
        stack.Attributes.RemoveAttribute(StratDaysKey);
        stack.Attributes.RemoveAttribute(StratLastDayKey);
        stack.Attributes.RemoveAttribute(StratContainerKey);
    }

    public static bool ClearContainerTracking(ItemStack stack)
    {
        bool hadAny = stack.Attributes.HasAttribute(StratLastDayKey) ||
                      stack.Attributes.HasAttribute(StratContainerKey);
        if (!hadAny) return false;

        stack.Attributes.RemoveAttribute(StratLastDayKey);
        stack.Attributes.RemoveAttribute(StratContainerKey);
        return true;
    }

    public static void SetStratProgress(ItemStack stack, int stratDays, int currentDay, float requiredHours, float hoursPerDay)
    {
        int requiredDays = Math.Max(1, (int)MathF.Ceiling(requiredHours / MathF.Max(1f, hoursPerDay)));
        if (stratDays >= requiredDays)
        {
            SetStratified(stack);
            return;
        }

        if (stratDays > 0) stack.Attributes.SetInt(StratDaysKey, stratDays);
        stack.Attributes.SetInt(StratLastDayKey, currentDay);
    }
    
    private static readonly Dictionary<string, (float MinTemp, float MaxTemp, float MinRain, float MaxRain)> BushWorldGenRanges =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["blackcurrant"] = (-2f, 23f, 0.30f, 0.70f),
            ["redcurrant"]   = (-3f, 22f, 0.30f, 0.70f),
            ["whitecurrant"] = (0f, 24f, 0.30f, 0.70f),
            ["blueberry"]    = (-2f, 18f, 0.30f, 0.70f),
            ["cranberry"]    = (-2f, 18f, 0.45f, 1.00f),
            ["strawberry"]   = (-2f, 18f, 0.45f, 1.00f),
            ["beautyberry"]  = (10f, 22f, 0.45f, 1.00f),
            ["cloudberry"]   = (-20f, -3f, 0.50f, 1.00f),
            ["blackberry"]   = (-2f, 23f, 0.35f, 1.00f),
            ["raspberry"]    = (-15f, 10f, 0.30f, 1.00f)
        };

    public static PlantHeredityData CreateExtractedSeedlingHeredity(
        IWorldAccessor world,
        BlockPos pos,
        ClimateCondition? climate,
        string plantKind,
        string species,
        EnumProduceQuality sourceQuality,
        Random rand)
    {
        var clampedClimate = ClampClimateToWorldGenRange(world, climate, plantKind, species);
        var data = PlantHeredityData.CreateWildEcotype(pos, world.Seed, clampedClimate, species, ExtractedSeedPlasticity);
        data.Generation = 1;
        data.LineageId = ComputeUniqueSeedlingId(world.Seed, pos, species, rand.Next());
        
        float qualityNudge = sourceQuality switch
        {
            EnumProduceQuality.Meager => -0.05f,
            EnumProduceQuality.Plump  =>  0.05f,
            EnumProduceQuality.Prize  =>  0.10f,
            _                         =>  0f
        };
        float variance = (rand.NextSingle() - 0.5f) * 0.10f;
        data.YieldMultiplier = Math.Clamp(1f + qualityNudge + variance, 0.75f, 1.25f);

        return data;
    }

    private static ClimateCondition? ClampClimateToWorldGenRange(
        IWorldAccessor world,
        ClimateCondition? climate,
        string plantKind,
        string species)
    {
        float rawTemp = climate?.WorldGenTemperature ?? 10f;
        float rawRain = climate?.WorldgenRainfall ?? 0.5f;

        if (plantKind == "tree")
        {
            if (world.GetBlock(new AssetLocation("game:fruittree-branch")) is BlockFruitTreeBranch branchBlock &&
                branchBlock.WorldGenConds != null)
            {
                foreach (var cond in branchBlock.WorldGenConds)
                {
                    if (string.Equals(cond.Type, species, StringComparison.OrdinalIgnoreCase))
                    {
                        return new ClimateCondition
                        {
                            WorldGenTemperature = Math.Clamp(rawTemp, cond.MinTemp, cond.MaxTemp),
                            WorldgenRainfall = Math.Clamp(rawRain, cond.MinRain, cond.MaxRain)
                        };
                    }
                }
            }
        }
        else if (BushWorldGenRanges.TryGetValue(species, out var range))
        {
            return new ClimateCondition
            {
                WorldGenTemperature = Math.Clamp(rawTemp, range.MinTemp, range.MaxTemp),
                WorldgenRainfall = Math.Clamp(rawRain, range.MinRain, range.MaxRain)
            };
        }

        return climate;
    }

    private static long ComputeUniqueSeedlingId(int worldSeed, BlockPos pos, string species, int salt)
    {
        byte[] hash = SHA256.HashData(
            Encoding.UTF8.GetBytes($"{worldSeed}:{pos.X}:{pos.Y}:{pos.Z}:{species}:{salt}"));
        long id = BitConverter.ToInt64(hash, 0) & long.MaxValue;
        return id == 0 ? 1 : id;
    }
}
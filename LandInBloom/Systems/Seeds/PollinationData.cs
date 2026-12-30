// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using LandInBloom.Systems.Core;
using LandInBloom.Systems.FruitTree;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace LandInBloom.Systems.Seeds;

public enum EnumPollinationSource
{
    None = 0,
    Self = 1,
    Ambient = 2,
    Bee = 3,
    Hand = 4
}

public enum EnumCrossRelationship
{
    Outcross = 0,
    InterSpecies = 1,
    CloseKin = 2,
    Self = 3
}

public class PollinationRecord
{
    public EnumPollinationSource Source { get; set; } = EnumPollinationSource.None;
    public string FatherSpecies { get; set; } = "";
    public PlantHeredityData? Father { get; set; }
    public bool BeeBoosted { get; set; }

    public bool IsPollinated => Source != EnumPollinationSource.None;

    public void ToTreeAttributes(ITreeAttribute tree, string key = "landinbloom:pollination")
    {
        if (!IsPollinated)
        {
            tree.RemoveAttribute(key);
            return;
        }

        var sub = tree.GetOrAddTreeAttribute(key);
        sub.SetInt("source", (int)Source);
        sub.SetString("fatherSpecies", FatherSpecies);
        sub.SetBool("beeBoosted", BeeBoosted);
        if (Father != null)
        {
            Father.ToTreeAttributes(sub);
        }
    }

    public static PollinationRecord? FromTreeAttributes(ITreeAttribute tree, string key = "landinbloom:pollination")
    {
        var sub = tree.GetTreeAttribute(key);
        if (sub == null) return null;

        var src = (EnumPollinationSource)sub.GetAsInt("source", 0);
        if (src == EnumPollinationSource.None) return null;

        var rec = new PollinationRecord
        {
            Source = src,
            FatherSpecies = sub.GetString("fatherSpecies", ""),
            BeeBoosted = sub.GetBool("beeBoosted")
        };

        var father = new PlantHeredityData();
        if (father.TryLoadFromTreeAttributes(sub))
        {
            rec.Father = father;
        }

        return rec;
    }
}

public class SeedCrossPedigree
{
    public const string TreeKey = "landinbloom:pedigree";

    public PlantHeredityData Mother { get; set; } = new();
    public PlantHeredityData? Father { get; set; }
    public string FatherSpecies { get; set; } = "";

    public int ExpectedGeneration => Math.Max(Mother.Generation, (Father ?? Mother).Generation) + 1;

    public float GetExpectedColdHardiness(string motherSpecies)
    {
        var (_, nextDepth) = Pollination.EvaluateCross(Mother, Father, motherSpecies, FatherSpecies);
        return Mother.ColdHardinessOffset * 0.55f + (Father ?? Mother).ColdHardinessOffset * 0.45f
               - Pollination.GetInbreedingHardinessLoss(nextDepth);
    }

    public float GetExpectedHeatTolerance(string motherSpecies)
    {
        var (_, nextDepth) = Pollination.EvaluateCross(Mother, Father, motherSpecies, FatherSpecies);
        return Mother.HeatToleranceOffset * 0.55f + (Father ?? Mother).HeatToleranceOffset * 0.45f
               - Pollination.GetInbreedingHardinessLoss(nextDepth);
    }

    public static SeedCrossPedigree FromHarvest(
        PlantHeredityData mother,
        string motherSpecies,
        PollinationRecord? pollination)
    {
        bool hasDistinctFather = pollination?.Father != null &&
                                 (pollination.Father.LineageId != mother.LineageId ||
                                  !string.Equals(pollination.FatherSpecies, motherSpecies, StringComparison.OrdinalIgnoreCase));

        return new SeedCrossPedigree
        {
            Mother = QuantizeForStacking(mother),
            Father = hasDistinctFather ? QuantizeForStacking(pollination!.Father!) : null,
            FatherSpecies = hasDistinctFather ? (pollination!.FatherSpecies ?? "") : ""
        };
    }

    private static PlantHeredityData QuantizeForStacking(PlantHeredityData src)
    {
        var copy = src.Clone();
        copy.Plasticity = MathF.Round(copy.Plasticity, 2);
        copy.OriginTemperature = MathF.Round(copy.OriginTemperature, 1);
        copy.OriginRainfall = MathF.Round(copy.OriginRainfall, 2);
        copy.YieldMultiplier = MathF.Round(copy.YieldMultiplier, 2);
        copy.RipeDurationMultiplier = MathF.Round(copy.RipeDurationMultiplier, 2);
        copy.NutrientUseMultiplier = MathF.Round(copy.NutrientUseMultiplier, 2);
        copy.ColdHardinessOffset = MathF.Round(copy.ColdHardinessOffset, 1);
        copy.HeatToleranceOffset = MathF.Round(copy.HeatToleranceOffset, 1);
        return copy;
    }

    public void ToTreeAttributes(ITreeAttribute tree, string key = TreeKey)
    {
        var sub = tree.GetOrAddTreeAttribute(key);
        Mother.ToTreeAttributes(sub.GetOrAddTreeAttribute("mother"));

        if (Father != null)
        {
            Father.ToTreeAttributes(sub.GetOrAddTreeAttribute("father"));
            sub.SetString("fatherSpecies", FatherSpecies);
        }
        else
        {
            sub.RemoveAttribute("father");
            sub.RemoveAttribute("fatherSpecies");
        }
    }

    public static SeedCrossPedigree? TryLoadFromTreeAttributes(ITreeAttribute tree, string key = TreeKey)
    {
        var sub = tree.GetTreeAttribute(key);
        if (sub == null) return null;

        var motherSub = sub.GetTreeAttribute("mother");
        if (motherSub == null) return null;

        var mother = new PlantHeredityData();
        if (!mother.TryLoadFromTreeAttributes(motherSub)) return null;

        PlantHeredityData? father = null;
        var fatherSub = sub.GetTreeAttribute("father");
        if (fatherSub != null)
        {
            var loadedFather = new PlantHeredityData();
            if (loadedFather.TryLoadFromTreeAttributes(fatherSub))
            {
                father = loadedFather;
            }
        }

        return new SeedCrossPedigree
        {
            Mother = mother,
            Father = father,
            FatherSpecies = father != null ? sub.GetString("fatherSpecies", "") : ""
        };
    }

        public void AppendInfo(StringBuilder dsc, string motherSpecies, bool withDebugInfo)
    {
        bool isInterSpecies = Father != null &&
                              !string.IsNullOrEmpty(FatherSpecies) &&
                              !string.Equals(FatherSpecies, motherSpecies, StringComparison.OrdinalIgnoreCase);

        string motherLabel = FormatParentLabel(Mother);
        string fatherLabel = Father == null
            ? "Self"
            : (isInterSpecies ? $"{FatherSpecies} {FormatParentLabel(Father)}" : FormatParentLabel(Father));

        string header = isInterSpecies ? "Hybrid" : "Cross";
        string color = isInterSpecies ? "#ffd97d" : "#c8e6c9";
        dsc.AppendLine($"<font color=\"{color}\">{header}: {motherLabel} x {fatherLabel} (Gen {ExpectedGeneration})</font>");

        float expectedPlasticity = Pollination.ComputeCrossPlasticity(Mother, Father, motherSpecies, FatherSpecies);
        dsc.AppendLine($"Plasticity: {expectedPlasticity * 100f:0}%");

        float expCold = GetExpectedColdHardiness(motherSpecies);
        float expHeat = GetExpectedHeatTolerance(motherSpecies);
        if (MathF.Abs(expCold) >= 0.1f || MathF.Abs(expHeat) >= 0.1f)
        {
            string coldPart = $"<font color=\"#7ec8ff\">{expCold:+0.#;-0.#;0}°C cold</font>";
            string heatPart = $"<font color=\"#ff9e64\">{expHeat:+0.#;-0.#;0}°C heat</font>";
            dsc.AppendLine($"Tolerance: {coldPart}, {heatPart}");
        }

        var (relation, nextDepth) = Pollination.EvaluateCross(Mother, Father, motherSpecies, FatherSpecies);
        if (nextDepth >= 4)
            dsc.AppendLine($"<font color=\"#ff5c5c\">Vigor: Degenerated ({nextDepth}x inbred)</font>");
        else if (nextDepth == 3)
            dsc.AppendLine("<font color=\"#ff5c5c\">Vigor: Severely inbred (3x inbred)</font>");
        else if (nextDepth == 2)
            dsc.AppendLine("<font color=\"#ff8484\">Vigor: Weakened (2x inbred)</font>");
        else if (nextDepth == 1)
        {
            string kindNote = relation == EnumCrossRelationship.CloseKin ? "close kin" : "self-pollinated";
            dsc.AppendLine($"<font color=\"#ffd97d\">Vigor: Mildly inbred (1x, {kindNote})</font>");
        }
        else if (Mother.InbreedingDepth > 0 || (Father?.InbreedingDepth ?? 0) > 0)
        {
            dsc.AppendLine("<font color=\"#84ff84\">Vigor: Restored (outcross)</font>");
        }

        if (withDebugInfo)
        {
            string fId = Father != null ? $"#{Father.LineageId & 0xFFFF:X4} (Gen {Father.Generation})" : "Self";
            dsc.AppendLine($"<font color=\"#999999\">[LiB Debug] Mother: #{Mother.LineageId & 0xFFFF:X4} (Gen {Mother.Generation}) | Father: {fId}</font>");
        }
    }

    private static string FormatParentLabel(PlantHeredityData data)
    {
        if (!string.IsNullOrEmpty(data.CultivarName)) return data.CultivarName;
        return data.Generation == 0
            ? $"Wild #{data.LineageId & 0xFFFF:X4}"
            : $"Cultivar #{data.LineageId & 0xFFFF:X4}";
    }
}

public static class Pollination
{
    public const int AmbientRadius = 4;
    public const int BeeRadius = 16;
    public const float BeeYieldBonus = 1.15f;

    private static readonly Dictionary<string, string> BushFamilyBySpecies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["blackcurrant"] = "grossulariaceae",
        ["redcurrant"]   = "grossulariaceae",
        ["whitecurrant"] = "grossulariaceae",
        ["blueberry"]    = "ericaceae",
        ["cranberry"]    = "ericaceae",
        ["blackberry"]   = "rubus",
        ["raspberry"]    = "rubus",
        ["cloudberry"]   = "rubus",
        ["strawberry"]   = "fragaria",
        ["beautyberry"]  = "lamiaceae"
    };

    public static bool AreCompatible(string plantKind, string speciesA, string speciesB)
    {
        if (string.IsNullOrEmpty(speciesA) || string.IsNullOrEmpty(speciesB)) return false;
        if (speciesA.Equals(speciesB, StringComparison.OrdinalIgnoreCase)) return true;

        if (plantKind == "tree")
        {
            return FruitTreeGrafting.GetRelatednessBonus(speciesA, speciesB) > 0f;
        }

        if (BushFamilyBySpecies.TryGetValue(speciesA, out var famA) &&
            BushFamilyBySpecies.TryGetValue(speciesB, out var famB))
        {
            return famA == famB;
        }

        return false;
    }
    
    public static float GetInbreedingHardinessLoss(int nextDepth) => nextDepth switch
    {
        <= 1 => 0f,
        2    => 0.8f,
        3    => 1.5f,
        _    => 2.2f
    };

    public static (EnumCrossRelationship Relation, int NextInbreedingDepth) EvaluateCross(
        PlantHeredityData mother,
        PlantHeredityData? father,
        string motherSpecies,
        string? fatherSpecies)
    {
        if (father == null || father.LineageId == mother.LineageId)
        {
            return (EnumCrossRelationship.Self, mother.InbreedingDepth + 1);
        }

        bool isParentChild =
            (mother.MotherLineageId != 0 && mother.MotherLineageId == father.LineageId) ||
            (mother.FatherLineageId != 0 && mother.FatherLineageId == father.LineageId) ||
            (father.MotherLineageId != 0 && father.MotherLineageId == mother.LineageId) ||
            (father.FatherLineageId != 0 && father.FatherLineageId == mother.LineageId);

        bool sharesParent =
            (mother.MotherLineageId != 0 &&
             (mother.MotherLineageId == father.MotherLineageId || mother.MotherLineageId == father.FatherLineageId)) ||
            (mother.FatherLineageId != 0 &&
             (mother.FatherLineageId == father.MotherLineageId || mother.FatherLineageId == father.FatherLineageId));

        if (isParentChild || sharesParent)
        {
            int nextDepth = Math.Max(mother.InbreedingDepth, father.InbreedingDepth) + 1;
            return (EnumCrossRelationship.CloseKin, nextDepth);
        }

        bool isInterSpecies = !string.IsNullOrEmpty(fatherSpecies) &&
                              !string.Equals(fatherSpecies, motherSpecies, StringComparison.OrdinalIgnoreCase);
        if (isInterSpecies)
        {
            return (EnumCrossRelationship.InterSpecies, 0);
        }

        return (EnumCrossRelationship.Outcross, 0);
    }

    public static float ComputeCrossPlasticity(
        PlantHeredityData mother,
        PlantHeredityData? father,
        string motherSpecies,
        string? fatherSpecies)
    {
        var (relation, nextDepth) = EvaluateCross(mother, father, motherSpecies, fatherSpecies);

        if (relation is EnumCrossRelationship.Self or EnumCrossRelationship.CloseKin)
        {
            return nextDepth switch
            {
                1 => relation == EnumCrossRelationship.Self ? 0.28f : 0.32f,
                2 => 0.18f,
                3 => 0.10f,
                _ => 0.05f
            };
        }

        float tempDist = MathF.Abs(mother.OriginTemperature - father!.OriginTemperature);
        float tolDist = MathF.Abs(mother.ColdHardinessOffset - father.ColdHardinessOffset) +
                        MathF.Abs(mother.HeatToleranceOffset - father.HeatToleranceOffset);
        float tempFactor = Math.Clamp(MathF.Max(tempDist, tolDist) / 20f, 0f, 1f);
        float rainFactor = Math.Clamp(MathF.Abs(mother.OriginRainfall - father.OriginRainfall) / 0.50f, 0f, 1f);
        float geoDist = Math.Clamp(tempFactor * 0.75f + rainFactor * 0.25f, 0f, 1f);

        if (relation == EnumCrossRelationship.InterSpecies)
        {
            return Math.Clamp(0.75f + geoDist * 0.15f, 0.75f, 0.90f);
        }

        return Math.Clamp(0.45f + geoDist * 0.30f, 0.45f, 0.75f);
    }

    public static PlantHeredityData CreateCrossedSeedHeredity(
        PlantHeredityData mother,
        PlantHeredityData? father,
        string motherSpecies,
        string? fatherSpecies,
        BlockPos pos,
        int worldSeed,
        Random rng)
    {
        var (relation, nextDepth) = EvaluateCross(mother, father, motherSpecies, fatherSpecies);
        bool isInterSpecies = relation == EnumCrossRelationship.InterSpecies;

        var parentB = father ?? mother;
        int nextGen = Math.Max(mother.Generation, parentB.Generation) + 1;
        float plasticity = ComputeCrossPlasticity(mother, father, motherSpecies, fatherSpecies);

        float Blend(float a, float b, float jitter)
            => a * 0.55f + b * 0.45f + (rng.NextSingle() * 2f - 1f) * jitter;

        string idInput = $"{worldSeed}:{pos.X}:{pos.Y}:{pos.Z}:{motherSpecies}:{mother.LineageId}:{parentB.LineageId}:{rng.Next()}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(idInput));
        long lineageId = BitConverter.ToInt64(hash, 0) & long.MaxValue;
        if (lineageId == 0) lineageId = 1;
        string shortTag = $"{lineageId & 0xFFFF:X4}";

        string cultivarLabel = isInterSpecies
            ? $"Hybrid #{shortTag}"
            : $"Cultivar #{shortTag}";

        float yieldFactor = nextDepth switch
        {
            0 => (mother.InbreedingDepth >= 2 || parentB.InbreedingDepth >= 2) ? 1.08f : 1.00f,
            1 => 0.95f,
            2 => 0.85f,
            3 => 0.75f,
            _ => 0.65f
        };
        float ripeShift = nextDepth switch
        {
            0 => 0.00f,
            1 => -0.04f,
            2 => -0.10f,
            3 => -0.16f,
            _ => -0.22f
        };
        float npkShift = nextDepth switch
        {
            0 => 0.00f,
            1 => 0.05f,
            2 => 0.12f,
            3 => 0.20f,
            _ => 0.28f
        };
        float hardinessLoss = GetInbreedingHardinessLoss(nextDepth);

        return new PlantHeredityData
        {
            LineageId = lineageId,
            MotherLineageId = mother.LineageId,
            FatherLineageId = relation == EnumCrossRelationship.Self ? 0 : parentB.LineageId,
            InbreedingDepth = nextDepth,
            Generation = nextGen,
            CultivarName = cultivarLabel,
            Plasticity = plasticity,
            OriginTemperature = Blend(mother.OriginTemperature, parentB.OriginTemperature, 1.0f),
            OriginRainfall = Math.Clamp(Blend(mother.OriginRainfall, parentB.OriginRainfall, 0.04f), 0f, 1f),
            YieldMultiplier = Math.Clamp(Blend(mother.YieldMultiplier, parentB.YieldMultiplier, 0.05f) * yieldFactor, 0.65f, 2.65f),
            RipeDurationMultiplier = Math.Clamp(Blend(mother.RipeDurationMultiplier, parentB.RipeDurationMultiplier, 0.04f) + ripeShift, 0.65f, 1.50f),
            NutrientUseMultiplier = Math.Clamp(Blend(mother.NutrientUseMultiplier, parentB.NutrientUseMultiplier, 0.04f) + npkShift, 0.60f, 1.45f),
            ColdHardinessOffset = Blend(mother.ColdHardinessOffset, parentB.ColdHardinessOffset, 0.5f) - hardinessLoss,
            HeatToleranceOffset = Blend(mother.HeatToleranceOffset, parentB.HeatToleranceOffset, 0.5f) - hardinessLoss
        };
    }

    public static string FormatHudLine(
        PollinationRecord rec,
        PlantHeredityData? mother = null,
        string? motherSpecies = null)
    {
        string fatherLabel = rec.Father != null
            ? (string.IsNullOrEmpty(rec.Father.CultivarName) ? "Wild" : rec.Father.CultivarName)
            : "Self";

        string kinTag = "";
        string? warnColor = null;
        if (mother != null && !string.IsNullOrEmpty(motherSpecies))
        {
            var (relation, nextDepth) = EvaluateCross(mother, rec.Father, motherSpecies, rec.FatherSpecies);
            if (relation == EnumCrossRelationship.CloseKin)
            {
                kinTag = $", close kin {nextDepth}x";
                warnColor = nextDepth >= 2 ? "#ff8484" : "#ffd97d";
            }
            else if (relation == EnumCrossRelationship.Self && nextDepth >= 2)
            {
                kinTag = $" ({nextDepth}x inbred)";
                warnColor = nextDepth >= 3 ? "#ff5c5c" : "#ff8484";
            }
        }

        return rec.Source switch
        {
            EnumPollinationSource.Hand =>
                $"<font color=\"{warnColor ?? "#ffd97d"}\">Pollinated by: Hand ({rec.FatherSpecies}, {fatherLabel}{kinTag})</font>",
            EnumPollinationSource.Bee =>
                $"<font color=\"{warnColor ?? "#84ff84"}\">Pollinated by: Bees ({fatherLabel}{kinTag})</font>",
            EnumPollinationSource.Ambient =>
                $"<font color=\"{warnColor ?? "#c8e6c9"}\">Pollinated by: Nearby ({fatherLabel}{kinTag})</font>",
            EnumPollinationSource.Self =>
                rec.BeeBoosted
                    ? $"<font color=\"{warnColor ?? "#84ff84"}\">Pollinated by: Bees (Self{kinTag})</font>"
                    : $"<font color=\"{warnColor ?? "#aaaaaa"}\">Self-pollinated{kinTag}</font>",
            _ => ""
        };
    }
}
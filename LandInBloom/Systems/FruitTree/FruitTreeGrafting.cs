// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using LandInBloom.Systems.Core;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.FruitTree;

public enum EnumCutQuality
{
    Bruised = -1,
    Standard = 0,
    Clean = 1
}

public enum EnumWoodMaturity
    {
        Softwood = -1,
        SemiHardwood = 0,
        Hardwood = 1
    }

public static class FruitTreeGrafting
{
    public const string CutQualityAttrKey = "landinbloom:cutQuality";
    public const string WoodMaturityAttrKey = "landinbloom:woodMaturity";

    public static EnumWoodMaturity GetWoodMaturityFromHardening(float hardening) => hardening switch
    {
        >= 0.65f => EnumWoodMaturity.Hardwood,
        <  0.25f => EnumWoodMaturity.Softwood,
        _        => EnumWoodMaturity.SemiHardwood
    };

    public static EnumWoodMaturity GetWoodMaturity(ItemStack? stack)
    {
        if (stack?.Attributes == null || !stack.Attributes.HasAttribute(WoodMaturityAttrKey))
            return EnumWoodMaturity.SemiHardwood;
        return (EnumWoodMaturity)stack.Attributes.GetAsInt(WoodMaturityAttrKey, 0);
    }

    public static void SetWoodMaturity(ItemStack stack, EnumWoodMaturity maturity)
    {
        if (maturity == EnumWoodMaturity.SemiHardwood)
            stack.Attributes.RemoveAttribute(WoodMaturityAttrKey);
        else
            stack.Attributes.SetInt(WoodMaturityAttrKey, (int)maturity);
    }

    private static readonly Dictionary<string, string> BotanicalFamily = new()
    {
        ["redapple"] = "pome",
        ["pinkapple"] = "pome",
        ["yellowapple"] = "pome",
        ["pear"] = "pome",
        ["cherry"] = "prunus",
        ["peach"] = "prunus",
        ["orange"] = "citrus",
        ["olive"] = "oleaceae",
        ["mango"] = "anacardiaceae",
        ["breadfruit"] = "moraceae",
        ["lychee"] = "sapindaceae",
        ["pomegranate"] = "lythraceae"
    };

    private static bool IsApple(string type) => type is "redapple" or "pinkapple" or "yellowapple";

    public static EnumCutQuality GetCutQualityFromToolTier(int toolTier) => toolTier switch
    {
        <= 1 => EnumCutQuality.Bruised,
        >= 4 => EnumCutQuality.Clean,
        _    => EnumCutQuality.Standard
    };

    public static EnumCutQuality GetCutQuality(ItemStack? stack)
    {
        if (stack?.Attributes == null || !stack.Attributes.HasAttribute(CutQualityAttrKey))
            return EnumCutQuality.Standard;
        return (EnumCutQuality)stack.Attributes.GetAsInt(CutQualityAttrKey, 0);
    }

    public static void SetCutQuality(ItemStack stack, EnumCutQuality quality)
    {
        if (quality == EnumCutQuality.Standard)
            stack.Attributes.RemoveAttribute(CutQualityAttrKey);
        else
            stack.Attributes.SetInt(CutQualityAttrKey, (int)quality);
    }

    public static float GetRelatednessBonus(string scionType, string? stockType)
    {
        if (string.IsNullOrEmpty(stockType)) return 0f;
        if (scionType == stockType) return 0.20f;
        if (IsApple(scionType) && IsApple(stockType)) return 0.15f;

        bool knownScion = BotanicalFamily.TryGetValue(scionType, out var scionFam);
        bool knownStock = BotanicalFamily.TryGetValue(stockType, out var stockFam);
        if (!knownScion || !knownStock) return 0f; // Graceful neutral fallback for modded trees

        return scionFam == stockFam ? 0.08f : -0.10f;
    }

    public static float ComputeSurvivalChance(
        bool isVertical,
        string scionType,
        string? stockType,
        int soilFertility,
        float climateFactor,
        EnumCutQuality cutQuality,
        bool isSealed,
        EnumWoodMaturity woodMaturity = EnumWoodMaturity.SemiHardwood)
    {
        float cutBonus = cutQuality switch
        {
            EnumCutQuality.Bruised => -0.15f,
            EnumCutQuality.Clean   =>  0.10f,
            _                      =>  0f
        };
        
        float woodBonus = woodMaturity switch
        {
            EnumWoodMaturity.Hardwood =>  0.12f,
            EnumWoodMaturity.Softwood => -0.12f,
            _                         =>  0f
        };

        float climateNorm = (climateFactor - 0.82f) / 0.18f;

        float chance;
        if (isVertical)
        {
            float soilBonus = soilFertility switch
            {
                >= 300 =>  0.25f, // Terra Preta
                >= 250 =>  0.15f, // High Fertility
                >= 200 =>  0.00f, // Medium
                _      => -0.10f  // Low / Very Low
            };
            float climateBonus = Math.Clamp(climateNorm * 0.10f, -0.15f, 0.10f);
            float sealBonus = isSealed ? 0.15f : 0f;

            chance = 0.35f + soilBonus + climateBonus + cutBonus + woodBonus + sealBonus;
        }
        else
        {
            float relatedBonus = GetRelatednessBonus(scionType, stockType);
            float climateBonus = Math.Clamp(climateNorm * 0.08f, -0.08f, 0.08f);
            float sealBonus = isSealed ? 0.20f : 0f;

            chance = 0.50f + relatedBonus + climateBonus + cutBonus + woodBonus + sealBonus;
        }

        return Math.Clamp(chance, 0.10f, 0.95f);
    }
    
    public static float GetColdWakeShift(PlantHeredityData data)
    => Math.Clamp(data.ColdHardinessOffset * 0.5f, 0f, 6f);
    public static void ApplyMentorStep(PlantHeredityData student, PlantHeredityData mentor, float years)
    {
        if (student.Plasticity <= 0f || years <= 0f || mentor.Plasticity > student.Plasticity) return;
        float influence = student.Plasticity * years;
        float tempRate = 1f - MathF.Exp(-1.8f * influence);
        float ripeRate = 1f - MathF.Exp(-0.45f * influence);
        student.ColdHardinessOffset += (mentor.ColdHardinessOffset - student.ColdHardinessOffset) * tempRate;
        student.HeatToleranceOffset += (mentor.HeatToleranceOffset - student.HeatToleranceOffset) * tempRate;
        student.RipeDurationMultiplier += (mentor.RipeDurationMultiplier - student.RipeDurationMultiplier) * ripeRate;
    }
    
    public static void ApplySeasonalAdaptation(
        FruitTreeProperties props,
        FruitTreeTypeProperties? typeProps,
        PlantHeredityData data)
    {
        if (typeProps == null) return;

        float coldBonus = MathF.Max(0f, data.ColdHardinessOffset);
        if (typeProps.EnterDormancyTemp != null)
            props.EnterDormancyTemp = typeProps.EnterDormancyTemp.avg - coldBonus * 0.35f;
        if (typeProps.LooseLeavesBelowTemp != null)
            props.LooseLeavesBelowTemp = typeProps.LooseLeavesBelowTemp.avg - coldBonus * 0.75f;
        if (typeProps.FruitingDays != null)
            props.FruitingDays = typeProps.FruitingDays.avg * (1f - Math.Clamp(coldBonus * 0.02f, 0f, 0.25f));

        float heatBonus = MathF.Max(0f, data.HeatToleranceOffset);
        if (typeProps.VernalizationTemp != null)
            props.VernalizationTemp = typeProps.VernalizationTemp.avg + heatBonus * 1.25f;
        if (typeProps.VernalizationHours != null)
            props.VernalizationHours = typeProps.VernalizationHours.avg * (1f - Math.Clamp(heatBonus * 0.055f, 0f, 0.45f));
        if (typeProps.RipeDays != null)
            props.RipeDays = typeProps.RipeDays.avg * data.RipeDurationMultiplier;
    }
}
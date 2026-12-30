// SPDX-License-Identifier: MPL-2.0

using System.Text;
using System.Collections.Generic;

namespace LandInBloom.Systems.Core;

public static class PlantHudFormatter
{
    private const string ColorGood   = "#84ff84";
    private const string ColorWarn   = "#ffd97d";
    private const string ColorTender = "#ff8484";
    private const string ColorFrost  = "#7ec8ff";
    private const string ColorHeat   = "#ff944d";
    private const string ColorDead   = "#ff5c5c";
    private const string ColorDebug  = "#aaaaaa";

    public static void AppendPlantInfo(
        StringBuilder dsc,
        PlantHeredityData data,
        bool showDebug,
        PlantConditionState? condition = null,
        bool isDormant = false,
        float? baseFrostDie = null,
        float? baseHeatDie = null)
    {
        string label = data.CultivarName
            ?? (data.Generation == 0
                ? $"Wild Ecotype #{data.LineageId & 0xFFFF:X4}"
                : $"Cultivar #{data.LineageId & 0xFFFF:X4}");

        if (condition is { IsDead: true })
        {
            string cause = condition.HeatDamage >= 1f ? "Killed by heat scorch." : "Killed by frost.";
            dsc.AppendLine($"<font color=\"{ColorDead}\">{cause}</font>");
            dsc.AppendLine($"Lineage: {label} (Gen {data.Generation})");

            if (showDebug) AppendDebugInfo(dsc, data, condition, baseFrostDie, baseHeatDie);
            return;
        }

        dsc.AppendLine($"Lineage: {label} (Gen {data.Generation})");
        dsc.AppendLine($"Origin: {data.OriginTemperature:0.#}°C, {data.OriginRainfall * 100:0}% rain");

        if (data.Plasticity > 0f)
            dsc.AppendLine($"Plasticity: {data.Plasticity * 100:0}%");
        else
            dsc.AppendLine($"<font color=\"{ColorDebug}\">Heredity: Fixed</font>");

        dsc.AppendLine(
            $"Tolerance: <font color=\"{ColorFrost}\">{data.ColdHardinessOffset:+0.#;-0.#;0}°C cold</font>, " +
            $"<font color=\"{ColorHeat}\">{data.HeatToleranceOffset:+0.#;-0.#;0}°C heat</font>");
        
        AppendQualitativeTraits(dsc, data);

        if (condition != null)
        {
            if (condition.WoodHardening > 0.05f || isDormant)
            {
                string woodColor = condition.WoodHardening >= 0.8f ? ColorGood
                                 : condition.WoodHardening >= 0.3f ? ColorWarn
                                 : ColorTender;
                string woodLabel = condition.WoodHardening >= 0.8f ? "Hardened"
                                 : condition.WoodHardening >= 0.3f ? "Progressing"
                                 : "Tender";
                dsc.AppendLine($"<font color=\"{woodColor}\">Hardening: {woodLabel} ({condition.WoodHardening * 100:0}%)</font>");
            }

            if (condition.FrostDamage > 0.01f)
                dsc.AppendLine($"<font color=\"{ColorFrost}\">Frost damage: {condition.FrostDamage * 100:0}%</font>");

            if (condition.HeatDamage > 0.01f)
                dsc.AppendLine($"<font color=\"{ColorHeat}\">Heat scorch: {condition.HeatDamage * 100:0}%</font>");
        }

        if (showDebug) AppendDebugInfo(dsc, data, condition, baseFrostDie, baseHeatDie);
    }

    private static void AppendDebugInfo(
        StringBuilder dsc,
        PlantHeredityData data,
        PlantConditionState? condition,
        float? baseFrostDie,
        float? baseHeatDie)
    {
        dsc.AppendLine($"<font color=\"{ColorDebug}\">[LiB Debug] Hash: {data.LineageId:X16}</font>");
        string mTag = data.MotherLineageId != 0 ? $"#{data.MotherLineageId & 0xFFFF:X4}" : "none";
        string fTag = data.FatherLineageId != 0 ? $"#{data.FatherLineageId & 0xFFFF:X4}" : "none";
        dsc.AppendLine($"<font color=\"{ColorDebug}\">[LiB Debug] Parents: M:{mTag} F:{fTag} | Inbred: {data.InbreedingDepth}×</font>");
        dsc.AppendLine($"<font color=\"{ColorDebug}\">[LiB Debug] Yield: {data.YieldMultiplier:0.##}x | Ripe: {data.RipeDurationMultiplier:0.##}x | NPK: {data.NutrientUseMultiplier:0.##}x</font>");

        if (condition != null && baseFrostDie.HasValue && baseHeatDie.HasValue)
        {
            float frostLim = Plasticity.GetEffectiveFrostLimit(data, condition, baseFrostDie.Value);
            float heatLim = Plasticity.GetEffectiveHeatLimit(data, baseHeatDie.Value);
            dsc.AppendLine($"<font color=\"{ColorDebug}\">[LiB Debug] Lethal: {frostLim:0.#}°C / {heatLim:0.#}°C (base {baseFrostDie.Value:0.#}°C / {baseHeatDie.Value:0.#}°C)</font>");
        }
    }
    
    private static void AppendQualitativeTraits(StringBuilder dsc, PlantHeredityData data)
    {
        var traits = new List<string>(3);

        if (data.YieldMultiplier >= 1.85f)      traits.Add($"<font color=\"{ColorWarn}\">Exceptional yield</font>");
        else if (data.YieldMultiplier >= 1.35f) traits.Add($"<font color=\"{ColorGood}\">Prolific yield</font>");
        else if (data.YieldMultiplier >= 1.10f) traits.Add($"<font color=\"{ColorGood}\">High yield</font>");
        else if (data.YieldMultiplier <= 0.88f) traits.Add($"<font color=\"{ColorTender}\">Sparse yield</font>");

        if (data.NutrientUseMultiplier <= 0.82f)      traits.Add($"<font color=\"{ColorGood}\">Thrifty feeder</font>");
        else if (data.NutrientUseMultiplier >= 1.30f) traits.Add($"<font color=\"{ColorTender}\">Voracious feeder</font>");
        else if (data.NutrientUseMultiplier >= 1.15f) traits.Add($"<font color=\"{ColorWarn}\">Heavy feeder</font>");

        if (data.RipeDurationMultiplier >= 1.15f)      traits.Add($"<font color=\"{ColorGood}\">Long-holding fruit</font>");
        else if (data.RipeDurationMultiplier <= 0.85f) traits.Add($"<font color=\"{ColorWarn}\">Brief harvest window</font>");

        if (traits.Count > 0)
        {
            dsc.AppendLine($"Traits: {string.Join(", ", traits)}");
        }
        
        if (data.InbreedingDepth >= 4)
            dsc.AppendLine($"<font color=\"{ColorDead}\">Vigor: Degenerated ({data.InbreedingDepth}x inbred)</font>");
        else if (data.InbreedingDepth == 3)
            dsc.AppendLine($"<font color=\"{ColorDead}\">Vigor: Severely inbred (3x inbred)</font>");
        else if (data.InbreedingDepth == 2)
            dsc.AppendLine($"<font color=\"{ColorTender}\">Vigor: Weakened (2x inbred)</font>");
        else if (data.InbreedingDepth == 1)
            dsc.AppendLine($"<font color=\"{ColorWarn}\">Vigor: Mildly inbred (1x)</font>");
    }
}
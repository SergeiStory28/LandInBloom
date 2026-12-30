// SPDX-License-Identifier: MPL-2.0

using System;

namespace LandInBloom.Systems.Core;

public static class Plasticity
{
    private const float ColdSoftKnee = 16f;
    private const float HeatSoftKnee = 8f;
    private const float DiminishingSlope = 0.25f;
    private const float OppositeShiftRatio = 0.65f;
    
    // Multiplier Caps and floors
    private const float MaxYieldMul = 2.65f;
    private const float MinYieldMul = 0.65f;
    private const float MaxRipeDurationMul = 1.50f;
    private const float MinRipeDurationMul = 0.65f;
    private const float MaxNutrientUseMul = 1.45f;
    private const float MinNutrientUseMul = 0.60f;
    
    // initial Pace constants
    private const float YieldRichSoilPace = 0.55f;
    private const float YieldLeanSoilPace = 0.15f;
    private const float YieldWetClimatePace = 0.20f;
    private const float NutrientLeanSoilPace = 0.30f;
    private const float NutrientRichSoilPace = 0.20f;
    private const float NutrientShadePace = 0.15f;
    private const float NutrientDryClimatePace = 0.18f;
    private const float RipeDryClimatePace = 0.45f;
    private const float RipeWetClimatePace = 0.25f;
    private const float RipeShadePace = 0.18f;

    private const float YoungDecayPerYear = 0.25f;
    private const float MatureDecayPerYear = 0.65f;
    private const float PlasticityFloor = 0.005f;
    
    public static float SoilFertilityToNutrient(int blockFertility) => blockFertility switch
    {
        >= 300 => 80f, // Terra Preta
        >= 250 => 65f, // High Fertility
        >= 200 => 50f, // Medium Fertility
        >= 150 => 25f, // Low Fertility
        > 0    => 5f,  // Very Low
        _      => 0f
    };

    public static float GetPotassiumYieldFactor(float k)
        => Math.Clamp(0.85f + (k / 100f) * 0.30f, 0.85f, 1.15f);

    public static float GetNitrogenGrowthFactor(float n)
        => Math.Clamp(0.75f + (n / 100f) * 0.50f, 0.75f, 1.25f);
    
    public static float GetTreeSoilYieldFactor(PlantHeredityData data, float soilNutrient)
    {
        float expectedSoil = Math.Clamp(50f + (data.NutrientUseMultiplier - 1f) * 70f, 20f, 80f);
        float deficit = MathF.Max(0f, expectedSoil - soilNutrient);
        float surplus = MathF.Max(0f, soilNutrient - expectedSoil);
        float factor = 1f - deficit * 0.0045f + MathF.Min(0.05f, surplus * 0.0015f);
        return Math.Clamp(factor, 0.75f, 1.05f);
    }

    public static void ApplyStep(
        PlantHeredityData data,
        float tempC,
        float localAvgRain,
        float sunlight,
        float n,
        float p,
        float k,
        float hoursElapsed,
        float hoursPerYear,
        bool isYoung,
        float youngDecayPerYear = YoungDecayPerYear,
        float matureDecayPerYear = MatureDecayPerYear,
        float baseFrostDie = -18f)
    {
        if (data.Plasticity <= 0f || hoursElapsed <= 0f || hoursPerYear <= 0f) return;

        float years = hoursElapsed / hoursPerYear;
        float step = data.Plasticity * years;

        float coldTrigger = MathF.Max(data.OriginTemperature - 10f, baseFrostDie + 10f);
        float heatTrigger = MathF.Max(22f, data.OriginTemperature + 6f);

        if (tempC < coldTrigger)
        {
            float coldTarget = MathF.Max(0f, (coldTrigger - tempC) * 0.75f);
            if (coldTarget > data.ColdHardinessOffset)
            {
                float nutrientHardeningMul = 1f;
                if (p >= 60f) nutrientHardeningMul *= 1.20f;
                if (n >= 65f) nutrientHardeningMul *= 0.65f;
                else if (n <= 30f) nutrientHardeningMul *= 1.15f;

                float excess = MathF.Max(0f, data.ColdHardinessOffset - ColdSoftKnee);
                float diminishing = 1f / (1f + excess * DiminishingSlope);

                float prevCold = data.ColdHardinessOffset;
                data.ColdHardinessOffset = NudgeToward(
                    prevCold, coldTarget, 4.5f * nutrientHardeningMul * diminishing * step);

                float gained = data.ColdHardinessOffset - prevCold;
                if (gained > 0f) data.HeatToleranceOffset -= gained * OppositeShiftRatio;
            }
        }
        else if (tempC > heatTrigger)
        {
            float heatTarget = MathF.Max(0f, (tempC - heatTrigger) * 0.75f);
            if (heatTarget > data.HeatToleranceOffset)
            {
                float excess = MathF.Max(0f, data.HeatToleranceOffset - HeatSoftKnee);
                float diminishing = 1f / (1f + excess * DiminishingSlope);

                float prevHeat = data.HeatToleranceOffset;
                data.HeatToleranceOffset = NudgeToward(
                    prevHeat, heatTarget, 4.5f * diminishing * step);

                float gained = data.HeatToleranceOffset - prevHeat;
                if (gained > 0f) data.ColdHardinessOffset -= gained * OppositeShiftRatio;
            }
        }

        if (tempC > 4f)
        {
            float sunFactor = Math.Clamp(sunlight, 0.25f, 1f);
            
            float avgNpk = (n + p + k) / 3f;

            if (k >= 60f)
                data.YieldMultiplier = NudgeAtPace(data.YieldMultiplier, 1f, MaxYieldMul, YieldRichSoilPace * sunFactor, step);
            else if (k <= 30f)
                data.YieldMultiplier = NudgeAtPace(data.YieldMultiplier, 1f, MinYieldMul, YieldLeanSoilPace, step);

            if (avgNpk >= 60f)
                data.NutrientUseMultiplier = NudgeAtPace(data.NutrientUseMultiplier, 1f, MaxNutrientUseMul, NutrientRichSoilPace, step);
            else if (avgNpk <= 30f)
                data.NutrientUseMultiplier = NudgeAtPace(data.NutrientUseMultiplier, 1f, MinNutrientUseMul, NutrientLeanSoilPace, step);

            if (sunlight < 0.60f)
            {
                data.NutrientUseMultiplier = NudgeAtPace(data.NutrientUseMultiplier, 1f, MinNutrientUseMul, NutrientShadePace, step);
                data.RipeDurationMultiplier = NudgeAtPace(data.RipeDurationMultiplier, 1f, MaxRipeDurationMul, RipeShadePace, step);
            }

            float rainDelta = localAvgRain - data.OriginRainfall;
            if (rainDelta < -0.10f)
            {
                data.RipeDurationMultiplier = NudgeAtPace(data.RipeDurationMultiplier, 1f, MaxRipeDurationMul, RipeDryClimatePace, step);
                data.NutrientUseMultiplier = NudgeAtPace(data.NutrientUseMultiplier, 1f, MinNutrientUseMul, NutrientDryClimatePace, step);
            }
            else if (rainDelta > 0.15f)
            {
                data.RipeDurationMultiplier = NudgeAtPace(data.RipeDurationMultiplier, 1f, MinRipeDurationMul, RipeWetClimatePace, step);
                data.YieldMultiplier = NudgeAtPace(data.YieldMultiplier, 1f, MaxYieldMul, YieldWetClimatePace, step);
            }
        }

        float decayRate = isYoung ? youngDecayPerYear : matureDecayPerYear;
        data.Plasticity *= MathF.Exp(-decayRate * years);
        if (data.Plasticity < PlasticityFloor) data.Plasticity = 0f;
    }
    
    public static float GetClimateYieldFactor(
        PlantHeredityData data,
        float localAvgTemp,
        float localAvgRain)
    {
        float tempDiff = localAvgTemp - data.OriginTemperature;
        float excessCold = MathF.Max(0f, (-tempDiff) - 5f - MathF.Max(0f, data.ColdHardinessOffset));
        float excessHeat = MathF.Max(0f, tempDiff - 5f - MathF.Max(0f, data.HeatToleranceOffset));
        float tempPenalty = (excessCold + excessHeat) * 0.025f;

        float droughtBuffer = MathF.Max(0f, (data.RipeDurationMultiplier - 1f) * 0.5f);
        float excessDry = MathF.Max(0f, (data.OriginRainfall - localAvgRain) - 0.15f - droughtBuffer);
        float rainPenalty = excessDry * 0.5f;

        return Math.Clamp(1f - tempPenalty - rainPenalty, 0.55f, 1f);
    }

    private static float NudgeToward(float current, float target, float amount)
    {
        if (amount <= 0f) return current;
        return current + (target - current) * (1f - MathF.Exp(-amount));
    }
    
    private static float NudgeAtPace(
        float current,
        float baseline,
        float target,
        float pacePerYear,
        float step)
    {
        float span = MathF.Abs(target - baseline);
        if (span <= 0.0001f || step <= 0f) return current;
        return NudgeToward(current, target, (pacePerYear / span) * step);
    }

    public static float GetEffectiveFrostLimit(PlantHeredityData heredity, PlantConditionState state,
        float baseFrostDie)
    {
        float fullFrostLimit = baseFrostDie - heredity.ColdHardinessOffset;
        float wateryShootLimit = MathF.Max(-3f, fullFrostLimit);
        return wateryShootLimit + (fullFrostLimit - wateryShootLimit) * state.WoodHardening;
    }

    public static float GetEffectiveHeatLimit(PlantHeredityData heredity, float baseHeatDie)
    {
        return baseHeatDie + heredity.HeatToleranceOffset;
    }

    public static bool ApplyConditionStep(
        PlantHeredityData heredity,
        PlantConditionState state,
        float tempC,
        float n,
        float p,
        float baseFrostDie,
        float baseHeatDie,
        float hoursElapsed,
        bool isDormant)
    {
        if (hoursElapsed <= 0f) return false;

        if (tempC <= 12f || isDormant)
        {
            float hardeningSpeed = 1f;
            if (p >= 60f) hardeningSpeed *= 1.25f;
            if (n >= 65f) hardeningSpeed *= 0.60f;
            else if (n <= 30f) hardeningSpeed *= 1.15f;

            float cap = (n >= 65f && !isDormant && tempC > 4f) ? 0.75f : 1.0f;
            state.WoodHardening = NudgeToward(state.WoodHardening, cap, (hoursElapsed / 180f) * hardeningSpeed);
        }
        else if (tempC > 14f)
        {
            state.WoodHardening = NudgeToward(state.WoodHardening, 0f, hoursElapsed / 120f);
        }

        float frostLimit = GetEffectiveFrostLimit(heredity, state, baseFrostDie);
        float heatLimit = GetEffectiveHeatLimit(heredity, baseHeatDie);
        float fragility = 1f + Math.Min(heredity.InbreedingDepth, 5) * 0.12f;

        if (tempC < frostLimit)
        {
            state.FrostDamage = MathF.Min(1f, state.FrostDamage + (frostLimit - tempC) * hoursElapsed * 0.015f * fragility);
        }
        else if (tempC > heatLimit)
        {
            state.HeatDamage = MathF.Min(1f, state.HeatDamage + (tempC - heatLimit) * hoursElapsed * 0.015f * fragility);
        }
        else if (tempC >= 5f && tempC <= heatLimit - 4f)
        {
            float heal = (hoursElapsed * 0.002f) / fragility;
            state.FrostDamage = MathF.Max(0f, state.FrostDamage - heal);
            state.HeatDamage = MathF.Max(0f, state.HeatDamage - heal);
        }

        return state.FrostDamage >= 1f || state.HeatDamage >= 1f;
    }
}
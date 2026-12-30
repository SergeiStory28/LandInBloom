// SPDX-License-Identifier: MPL-2.0

using System;

namespace LandInBloom.Systems.Core;

public static class Plasticity
{
    private const float MaxColdHardiness = 12f;
    private const float MinColdHardiness = -6f;
    private const float MaxHeatTolerance = 8f;
    private const float MinHeatTolerance = -6f;
    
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
        float matureDecayPerYear = MatureDecayPerYear)
    {
        if (data.Plasticity <= 0f || hoursElapsed <= 0f || hoursPerYear <= 0f) return;

        float years = hoursElapsed / hoursPerYear;
        float step = data.Plasticity * years;

        if (tempC < 0f)
        {
            float coldTarget = Math.Clamp(-tempC * 0.45f, 0f, MaxColdHardiness);
            if (coldTarget > data.ColdHardinessOffset)
            {
                float nutrientHardeningMul = 1f;
                if (p >= 60f) nutrientHardeningMul *= 1.20f;
                if (n >= 65f) nutrientHardeningMul *= 0.65f;
                else if (n <= 30f) nutrientHardeningMul *= 1.15f;

                data.ColdHardinessOffset = NudgeToward(data.ColdHardinessOffset, coldTarget, 2.5f * nutrientHardeningMul * step);
                data.HeatToleranceOffset = NudgeToward(data.HeatToleranceOffset, MinHeatTolerance, 0.8f * step);
            }
        }
        else if  (tempC > 22f)
        {
            float heatTarget = Math.Clamp((tempC - 22f) * 0.45f, 0f, MaxHeatTolerance);
            if (heatTarget > data.HeatToleranceOffset)
            {
                data.HeatToleranceOffset = NudgeToward(data.HeatToleranceOffset, heatTarget, 2.5f * step);
                data.ColdHardinessOffset = NudgeToward(data.ColdHardinessOffset, MinColdHardiness, 0.8f * step);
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

            float cap = (n >= 65f && !isDormant) ? 0.75f : 1.0f;
            state.WoodHardening = NudgeToward(state.WoodHardening, cap, (hoursElapsed / 180f) * hardeningSpeed);
        }
        else if (tempC > 14f)
        {
            state.WoodHardening = NudgeToward(state.WoodHardening, 0f, hoursElapsed / 120f);
        }

        float frostLimit = GetEffectiveFrostLimit(heredity, state, baseFrostDie);
        float heatLimit = GetEffectiveHeatLimit(heredity, baseHeatDie);

        if (tempC < frostLimit)
        {
            state.FrostDamage = MathF.Min(1f, state.FrostDamage + (frostLimit - tempC) * hoursElapsed * 0.015f);
        }
        else if (tempC > heatLimit)
        {
            state.HeatDamage = MathF.Min(1f, state.HeatDamage + (tempC - heatLimit) * hoursElapsed * 0.015f);
        }
        else if (tempC >= 5f && tempC <= heatLimit - 4f)
        {
            float heal = hoursElapsed * 0.002f;
            state.FrostDamage = MathF.Max(0f, state.FrostDamage - heal);
            state.HeatDamage = MathF.Max(0f, state.HeatDamage - heal);
        }

        return state.FrostDamage >= 1f || state.HeatDamage >= 1f;
    }
}
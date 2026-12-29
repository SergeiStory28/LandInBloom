// SPDX-License-Identifier: MPL-2.0

using System;

namespace LandInBloom.Systems.Core;

public static class Plasticity
{
    private const float MaxColdHardiness = 12f;
    private const float MinColdHardiness = -6f;
    private const float MaxHeatTolerance = 8f;
    private const float MinHeatTolerance = -6f;

    private const float MaxYieldMul = 1.35f;
    private const float MinYieldMul = 0.75f;
    private const float MaxNutrientUseMul = 1.35f;
    private const float MinNutrientUseMul = 0.70f;

    private const float YoungDecayPerYear = 0.25f;
    private const float MatureDecayPerYear = 0.65f;
    private const float PlasticityFloor = 0.005f;

    public static void ApplyStep(
        PlantHeredityData data,
        float tempC,
        int soilFertility,
        float hoursElapsed,
        float hoursPerYear,
        bool isYoung)
    {
        if (data.Plasticity <= 0f || hoursElapsed <= 0f || hoursPerYear <= 0f) return;

        float years = hoursElapsed / hoursPerYear;
        float step = data.Plasticity * years;

        if (tempC < 2f)
        {
            float soilHardeningMul = soilFertility <= 200 ? 1.25f : soilFertility >= 250 ? 0.60f : 1.0f;
            data.ColdHardinessOffset =
                NudgeToward(data.ColdHardinessOffset, MaxColdHardiness, 2.5f * soilHardeningMul * step);
            data.HeatToleranceOffset = NudgeToward(data.HeatToleranceOffset, MinHeatTolerance, 0.8f * step);
        }
        else if (tempC > 24f)
        {
            data.HeatToleranceOffset = NudgeToward(data.HeatToleranceOffset, MaxHeatTolerance, 2.5f * step);
            data.ColdHardinessOffset = NudgeToward(data.ColdHardinessOffset, MinColdHardiness, 0.8f * step);
        }

        if (tempC > 4f)
        {
            if (soilFertility >= 250)
            {
                data.YieldMultiplier = NudgeToward(data.YieldMultiplier, MaxYieldMul, 0.8f * step);
                data.NutrientUseMultiplier = NudgeToward(data.NutrientUseMultiplier, MaxNutrientUseMul, 0.5f * step);
            }
            else if (soilFertility <= 150)
            {
                data.NutrientUseMultiplier = NudgeToward(data.NutrientUseMultiplier, MinNutrientUseMul, 0.8f * step);
                data.YieldMultiplier = NudgeToward(data.YieldMultiplier, MinYieldMul, 0.4f * step);
            }
        }

        float decayRate = isYoung ? YoungDecayPerYear : MatureDecayPerYear;
        data.Plasticity *= MathF.Exp(-decayRate * years);
        if (data.Plasticity < PlasticityFloor) data.Plasticity = 0f;
    }

    private static float NudgeToward(float current, float target, float amount)
    {
        if (amount <= 0f) return current;
        return current + (target - current) * (1f - MathF.Exp(-amount));
    }

    public static float GetEffectiveFrostLimit(PlantHeredityData heredity, PlantConditionState state,
        float baseFrostDie)
    {
        float fullFrostLimit = baseFrostDie - heredity.ColdHardinessOffset;
        const float wateryShootLimit = -3f;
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
        int soilFertility,
        float baseFrostDie,
        float baseHeatDie,
        float hoursElapsed,
        bool isDormant)
    {
        if (hoursElapsed <= 0f) return false;

        if (tempC <= 12f || isDormant)
        {
            float soilSpeed = soilFertility <= 200 ? 1.25f : soilFertility >= 250 ? 0.55f : 1.0f;
            float cap = (soilFertility >= 250 && !isDormant) ? 0.75f : 1.0f;
            state.WoodHardening = NudgeToward(state.WoodHardening, cap, (hoursElapsed / 180f) * soilSpeed);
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
// SPDX-License-Identifier: MPL-2.0

using System;
using Vintagestory.API.Common;

namespace LandInBloom.Systems.Core;

public enum EnumProduceQuality
{
    Meager = 0,
    Ordinary = 1,
    Plump = 2,
    Prize = 3
}

public static class ProduceQuality
{
    public const string AttrKey = "landinbloom:quality";

    public static EnumProduceQuality GetQuality(ItemStack? stack)
    {
        if (stack?.Attributes == null || !stack.Attributes.HasAttribute(AttrKey))
            return EnumProduceQuality.Ordinary;
        return (EnumProduceQuality)stack.Attributes.GetAsInt(AttrKey, (int)EnumProduceQuality.Ordinary);
    }

    public static void SetQuality(ItemStack stack, EnumProduceQuality quality)
    {
        if (quality == EnumProduceQuality.Ordinary)
            stack.Attributes.RemoveAttribute(AttrKey);
        else
            stack.Attributes.SetInt(AttrKey, (int)quality);
    }

    public static float GetSatietyMultiplier(EnumProduceQuality q) => q switch
    {
        EnumProduceQuality.Meager => 0.75f,
        EnumProduceQuality.Plump  => 1.25f,
        EnumProduceQuality.Prize  => 1.50f,
        _ => 1.0f
    };

    public static float GetJuiceMultiplier(EnumProduceQuality q) => q switch
    {
        EnumProduceQuality.Meager => 0.75f,
        EnumProduceQuality.Plump  => 1.25f,
        EnumProduceQuality.Prize  => 1.50f,
        _ => 1.0f
    };
    
    public static float GetPerishRateMultiplier(EnumProduceQuality q) => q switch
    {
        EnumProduceQuality.Meager => 1.15f,
        EnumProduceQuality.Plump  => 0.85f,
        EnumProduceQuality.Prize  => 0.75f,
        _ => 1.0f
    };

    public static EnumProduceQuality ComputeFromPlant(PlantHeredityData data, float climateFactor)
    {
        float vigorPenalty = MathF.Max(0.60f, 1f - data.InbreedingDepth * 0.12f);
        float score = data.YieldMultiplier * climateFactor * vigorPenalty;

        EnumProduceQuality q;
        if (score < 0.85f) q = EnumProduceQuality.Meager;
        else if (score < 1.15f) q = EnumProduceQuality.Ordinary;
        else if (score >= 1.45f && data.Generation >= 1) q = EnumProduceQuality.Prize;
        else q = EnumProduceQuality.Plump;

        if (data.InbreedingDepth >= 3 && q > EnumProduceQuality.Ordinary) return EnumProduceQuality.Ordinary;
        if (data.InbreedingDepth >= 2 && q > EnumProduceQuality.Plump) return EnumProduceQuality.Plump;
        return q;
    }
}
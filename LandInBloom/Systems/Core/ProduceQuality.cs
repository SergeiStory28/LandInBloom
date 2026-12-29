// SPDX-License-Identifier: MPL-2.0

using Vintagestory.API.Common;

namespace LandInBloom.Systems.Core;

public enum EnumProduceQuality
{
    Poor = 0,
    Ordinary = 1,
    Good = 2,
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
        EnumProduceQuality.Poor  => 0.75f,
        EnumProduceQuality.Good  => 1.25f,
        EnumProduceQuality.Prize => 1.50f,
        _ => 1.0f
    };

    public static float GetJuiceMultiplier(EnumProduceQuality q) => q switch
    {
        EnumProduceQuality.Poor  => 0.75f,
        EnumProduceQuality.Good  => 1.25f,
        EnumProduceQuality.Prize => 1.50f,
        _ => 1.0f
    };
    
    public static float GetPerishRateMultiplier(EnumProduceQuality q) => q switch
    {
        EnumProduceQuality.Poor  => 1.15f,
        EnumProduceQuality.Good  => 0.85f,
        EnumProduceQuality.Prize => 0.75f,
        _ => 1.0f
    };

    public static EnumProduceQuality ComputeFromPlant(PlantHeredityData data, float climateFactor)
    {
        float score = data.YieldMultiplier * climateFactor;
        if (score < 0.85f) return EnumProduceQuality.Poor;
        if (score < 1.15f) return EnumProduceQuality.Ordinary;
        if (score >= 1.45f && data.Generation >= 1) return EnumProduceQuality.Prize;
        return EnumProduceQuality.Good;
    }
}
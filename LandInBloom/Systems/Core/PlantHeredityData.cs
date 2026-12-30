// SPDX-License-Identifier: MPL-2.0

using System.Security.Cryptography;
using System.Text;
using System;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace LandInBloom.Systems.Core;

public class PlantHeredityData
{
    public long LineageId;
    public int Generation;
    public string? CultivarName;

    public float Plasticity;
    public float OriginTemperature;
    public float OriginRainfall;
    
    public float YieldMultiplier { get; set; } = 1f;
    public float RipeDurationMultiplier {get; set;} = 1f;
    public float NutrientUseMultiplier {get; set;} = 1f;
    // float SweetnessMultiplier;

    public float ColdHardinessOffset;
    public float HeatToleranceOffset;
    
    public const string TreeKey = "landinbloom:heredity";

    public void ToTreeAttributes(ITreeAttribute parentTree)
    {
        var sub = parentTree.GetOrAddTreeAttribute(TreeKey);
        sub.SetLong("lineageId", LineageId);
        sub.SetInt("generation", Generation);
        
        sub.SetFloat("plasticity", Plasticity);
        sub.SetFloat("originTemperature", OriginTemperature);
        sub.SetFloat("originRainfall", OriginRainfall);
        
        sub.SetFloat("yieldMultiplier", YieldMultiplier);
        sub.SetFloat("ripeDurationMultiplier", RipeDurationMultiplier);
        sub.SetFloat("nutrientUseMultiplier", NutrientUseMultiplier);
        
        sub.SetFloat("coldHardinessOffset", ColdHardinessOffset);
        sub.SetFloat("heatToleranceOffset", HeatToleranceOffset);
        
        if (CultivarName != null) sub.SetString("cultivarName", CultivarName);
        else sub.RemoveAttribute("cultivarName");
    }

    public bool TryLoadFromTreeAttributes(ITreeAttribute parentTree)
    {
        var sub = parentTree.GetTreeAttribute(TreeKey);
        if (sub == null) return false;
        
        LineageId = sub.GetLong("lineageId");
        Generation = sub.GetInt("generation");
        CultivarName = sub.GetString("cultivarName");
        
        Plasticity = sub.GetFloat("plasticity");
        OriginTemperature = sub.GetFloat("originTemperature");
        OriginRainfall = sub.GetFloat("originRainfall");
        
        YieldMultiplier = sub.GetFloat("yieldMultiplier", 1f);
        RipeDurationMultiplier = sub.GetFloat("ripeDurationMultiplier", 1f);
        NutrientUseMultiplier = sub.GetFloat("nutrientUseMultiplier", 1f);
        
        ColdHardinessOffset = sub.GetFloat("coldHardinessOffset");
        HeatToleranceOffset = sub.GetFloat("heatToleranceOffset");
        
        return true;
    }

    public static PlantHeredityData CreateWildEcotype(
        BlockPos pos,
        int worldSeed,
        ClimateCondition? climate,
        string species,
        float initialPlasticity = 0.15f)
    {
        int regionX = pos.X >> 9;
        int regionZ = pos.Z >> 9;

        float rawTemp = climate?.WorldGenTemperature ?? 10f;
        float rawRain = climate?.WorldgenRainfall ?? 0.5f;

        float originTemp = MathF.Round(rawTemp);
        float originRain = MathF.Round(rawRain * 20f) / 20f;

        float tempDelta = 10f - originTemp;
        float coldHardiness = Math.Clamp(tempDelta * 0.25f, -3f, 5f);
        float heatTolerance = Math.Clamp(-tempDelta * 0.20f, -3f, 4f);

        return new PlantHeredityData
        {
            LineageId = ComputeRegionLineageId(worldSeed, regionX, regionZ, species),
            Generation = 0,
            Plasticity = initialPlasticity, // will need to move this default to a json for world gen config
            OriginTemperature = originTemp,
            OriginRainfall = originRain,
            ColdHardinessOffset = coldHardiness,
            HeatToleranceOffset = heatTolerance,
        };
    }

    private static long ComputeRegionLineageId(int worldSeed, int regionX, int regionZ, string species)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{worldSeed}:{regionX}:{regionZ}:{species}"));
        long id = BitConverter.ToInt64(hash, 0) & long.MaxValue;
        return id == 0 ? 1 : id;
    }

    public PlantHeredityData Clone() => (PlantHeredityData)MemberwiseClone();
    
    public PlantHeredityData CreateFromCutting(float maxPlasticity = 0.15f)
    {
        var copy = Clone();
        copy.Plasticity = MathF.Min(copy.Plasticity, maxPlasticity);
        return copy;
    }
    
}
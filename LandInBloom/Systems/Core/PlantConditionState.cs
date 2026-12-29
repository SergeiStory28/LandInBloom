// SPDX-License-Identifier: MPL-2.0

using Vintagestory.API.Datastructures;

namespace LandInBloom.Systems.Core;

public class PlantConditionState
{
    public float WoodHardening { get; set; } = 0f;
    public float FrostDamage { get; set; } = 0f;
    public float HeatDamage { get; set; } = 0f;
    
    public const string TreeKey = "landinbloom:condition";
    
    public void ToTreeAttributes(ITreeAttribute parentTree)
    {
        var sub = parentTree.GetOrAddTreeAttribute(TreeKey);
        sub.SetFloat("woodHardening", WoodHardening);
        sub.SetFloat("frostDamage", FrostDamage);
        sub.SetFloat("heatDamage", HeatDamage);
    }

    public bool TryLoadFromTreeAttributes(ITreeAttribute parentTree)
    {
        var sub = parentTree.GetTreeAttribute(TreeKey);
        if (sub == null) return false;
        
        WoodHardening = sub.GetFloat("woodHardening");
        FrostDamage = sub.GetFloat("frostDamage");
        HeatDamage = sub.GetFloat("heatDamage");
        
        return true;
    }
    
    public bool IsDead => FrostDamage >= 1f || HeatDamage >= 1f;
}
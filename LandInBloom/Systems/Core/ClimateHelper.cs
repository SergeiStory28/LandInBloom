// SPDX-License-Identifier: MPL-2.0

using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace LandInBloom.Systems.Core;

public static class ClimateHelper
{
    public static float GetGreenhouseTempBonus(IWorldAccessor world, BlockPos pos)
    {
        if (world.BlockAccessor.GetRainMapHeightAt(pos.X, pos.Z) <= pos.Y) return 0f;

        var room = world.Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(pos);
        return room != null && room.SkylightCount > room.NonSkylightCount && room.ExitCount == 0
            ? 5f
            : 0f;
    }
}
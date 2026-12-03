// Target classes reached by a combat ability or spell strike (#349 group M10).
namespace Aow.Game.Combat;

/// <summary>Flags naming which tactical battle targets a combat strike affects.</summary>
[Flags]
public enum StrikeTargets
{
    None = 0,
    Units = 1 << 0,
    GroundUnits = 1 << 1,
    WoodenWalls = 1 << 2,
    StoneWalls = 1 << 3,
    Structures = 1 << 4,
    Terrain = 1 << 5,
    AllWalls = WoodenWalls | StoneWalls,
}

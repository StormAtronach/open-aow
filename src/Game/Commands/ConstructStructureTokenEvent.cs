// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Commands;

public class ConstructStructureTokenEvent(CustomNode? owner) : TokenEvent(owner)
{
    public new const int ClassId = 135_962;

    public int UnitId { get; set; }
    public PlayerId? Player { get; set; } = PlayerId.Independent;
    public int ControlId { get; set; }

    // Structur.PAS:3098
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        ControlId = persister.Int32("ControlId", value: ControlId);
        UnitId = persister.Int32("UnitId", value: UnitId);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
    }

    // Structur.PAS:3106
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        string reason = "";
        _ = base.Execute(executor);
        Troop? troop = GetEngine().StrategicMap.UnitControl.FindUnit(UnitId);
        StructureConstructionControl? control = GetEngine().GamePack.AbilityControl.GetAbility<ConstructAbility>(AbilityId.Construct).ConstructionControls.FindId<StructureConstructionControl>(ControlId);
        if (control is not null && troop is not null && troop.Player == Player && control.CanConstruct(troop, ref reason))
        {
            StructureResource? resource = control.StructureResource(troop);
            if (resource is not null)
            {
                MapCoordinate location = troop.GetLocation();
                int x = location.X;
                int y = location.Y;
                int mapLevel = location.MapLevel;
                MapLevel level = GetEngine().StrategicMap.MapContainer.GetMapLevel(mapLevel);
                HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
                while (walk.HexNumber < resource.TerrainList.Count)
                {
                    if (walk.X >= 0 && walk.Y >= 0 && level.Width > walk.X && level.Height > walk.Y && resource.TerrainList.GetUsed(walk.HexNumber))
                    {
                        GetEngine().StrategicMap.ClearTerrain(walk.X, walk.Y, L: mapLevel, radius: 0, terrainType: -1);
                    }

                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                }

                bool isLocked = troop.Owner is not IHeroHolder;
                ObservableNode? owner = isLocked ? troop.OwnerUnits.Holder : null;
                // The owner is there when isLocked is true.
                using ObservableNode.UpdateBatch batch = isLocked ? owner!.BeginUpdate() : default;
                Structure? structure = resource.PlaceResourceUser<Structure>(GetEngine().StrategicMap, hexX: x, hexY: y, hexLevel: mapLevel);
                if (structure is not null)
                {
                    control.GetInfo(troop, out string text, out int gold, out int days);
                    _ = structure.ExecuteBuild(troop, days);
                    StrategicMap strategicMap = GetEngine().StrategicMap;
                    Player? player = strategicMap.Players.GetPlayers(troop.Player);
                    strategicMap.Players.GetPlayers(troop.Player).SetGems(player.Gems - gold);
                    troop.Killed();
                    return ExecuteResult.Done;
                }
            }
        }

        return ExecuteResult.DoneHalt;
    }
}

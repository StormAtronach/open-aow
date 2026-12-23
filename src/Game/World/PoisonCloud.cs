// Translated from PoisonC.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.World;

// Player, TurnsRemaining, Drifting, Direction, Updated
public class PoisonCloud(CustomNode? owner) : MultiHexMapObject(owner), IArmyPresenceObserver, IFieldHazard, IStormTarget, ITurnCycle
{

    // PoisonC.pas:64
    public new const int ClassId = 135_743;

    public PlayerId? Player { get; set; } = PlayerId.Independent;
    public int TurnsRemaining { get; set; }

    private bool _drifting;
    private int _direction;
    private bool _updated;

    // PoisonC.pas:149
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
        TurnsRemaining = persister.Int32("TurnsRemaining", value: TurnsRemaining);
        _drifting = persister.Boolean("Drifting", value: _drifting);
        _direction = persister.Byte("Direction", value: _direction.TruncateToByte());
    }

    // PoisonC.pas:275
    public virtual void StartTurnAfterChildren(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) == PlayerIdExtensions.ToOriginal(Player) && !_updated)
        {
            UpdateCloud();
        }
    }

    // PoisonC.pas:275
    public virtual void CompleteTurnStartAfterChildren(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) == PlayerIdExtensions.ToOriginal(Player))
        {
            _updated = false;
        }
    }

    // PoisonC.pas:67
    public override int GetShowPriority() => base.GetShowPriority() + 201_326_592;

    // PoisonC.pas:89
    public override bool PlaceOnMap()
    {
        bool result = base.PlaceOnMap();
        if (result)
        {
            int hexY = HexY;
            int hexX = HexX;
            UpdateMapFields(Owner.Owner, hexX, hexY);
        }

        return result;
    }

    // PoisonC.pas:111
    public override void RemoveFromMap()
    {
        MapLevel level = Owner.Owner;
        base.RemoveFromMap();
        UpdateMapFields(level, StoredHexX, StoredHexY);
    }

    public override void ClearTerrain(MapFieldVisit visit)
    {
        if (GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            base.ClearTerrain(visit);
        }
    }

    public virtual void ArmyArrived(ArmyHexSprite sprite, MapFieldVisit visit)
    {
        if (base.Resource.TerrainList.Terrain[visit.HexNumber].IsCovered)
        {
            ArmyPlaced(sprite);
        }
    }

    public virtual bool? Endangers(ArmyHexSprite sprite, MapFieldVisit visit)
    {
        if (base.Resource.TerrainList.Terrain[visit.HexNumber].IsCovered)
        {
            if (!sprite.Army.ImmunityTypes(255).Contains(DamageTypes.Poison))
            {
                return true;
            }
        }
        return null;
    }

    public virtual void TakeStorm(StormType storm, int distance, PlayerId? player, MapFieldVisit visit)
    {
        if (base.Resource.TerrainList.Terrain[visit.HexNumber].IsCovered)
        {
            if (storm == StormType.Fire && distance == 0 && visit.HexNumber == 0)
            {
                Dispose();
            }
        }
    }

    // PoisonC.pas:119
    public override int CanMoveOver(in HexSpriteSenderInfo info) => base.Resource.TerrainList.Terrain[info.HexNumber].IsCovered ? !CanDoDamage(((MoveControl)info.Sender).Settings.Units) ? 1 : 0 : 1;

    // PoisonC.pas:198
    public override void Activate()
    {
        base.Activate();
        if (_direction == 0)
        {
            _direction = (GetEngine().StrategicMap.Random(6) + 1).TruncateToByte();
        }
    }

    // PoisonC.pas:83
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (base.Resource.TerrainList.Terrain[info.HexNumber].IsCovered)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOverFlag;
        }
    }

    // PoisonC.pas:70
    public override bool CanSelect(int pixelX, int pixelY)
    {
        // A sprite is picked on the map that the engine runs.
        if (base.Resource.Engine.HexSpriteMap!.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            HexGeometry.PixelToHex(pixelX, vertical: pixelY, out int hexX, out int hexY);
            int hexNumber = HexGeometry.DeltaHexToHexNumber(Owner.HexX, Owner.HexY, hexX, hexY);
            return hexNumber < base.Resource.TerrainList.Count && base.Resource.TerrainList.Terrain[hexNumber].IsCovered;
        }
        else
        {
            return false;
        }
    }

    // PoisonC.pas:95
    public new void UpdateMapFields(MapLevel level, int hexX, int hexY)
    {
        int count = base.Resource.TerrainList.Count;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.HexNumber != count)
        {
            if (GetTerrain(walk.HexNumber).IsCovered && walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                level.GetField(walk.X, walk.Y).UpdateMapField();
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // PoisonC.pas:129
    public bool CanDoDamage(UnitUserList units)
    {
        bool result = false;
        int index = units.GetCount();
        while (!result && index != 0)
        {
            index -= 1;
            Troop? troop = units.GetUnit(index);
            result = !troop.GetImmunityTypes().Contains(DamageTypes.Poison) && !troop.GetAbilityEnabled(AbilityId.Flying);
        }

        return result;
    }

    // PoisonC.pas:142
    public void ArmyPlaced(ArmyHexSprite armyHexSprite)
    {
        if (!GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && !armyHexSprite.Owner.GetMagicShieldActive())
        {
            armyHexSprite.Army.IncomingStorm(StormType.Pestilence, distance: 0, armyHexSprite.Army.Player);
        }
    }

    // PoisonC.pas:158
    public void TriggerDamage()
    {
        PlayerId? normalizedPlayer = Player.NormalizeOptional();
        MapLevel level = Owner.Owner;
        int hexY = HexY;
        int hexX = HexX;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData hexNumberWalkData, hexX, hexY, radius: 0);
        ref HexNumberWalkData walk = ref hexNumberWalkData;
        while (base.Resource.TerrainList.Count > walk.HexNumber)
        {
            if (base.Resource.TerrainList.GetTerrain(walk.HexNumber).IsCovered && walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && level.Height > walk.Y)
            {
                int distance = walk.Radius;
                level.GetField(walk.X, walk.Y).Visit<IStormTarget>((target, visit) =>
                    target.TakeStorm(StormType.Pestilence, distance: distance, player: normalizedPlayer, visit: visit));
            }

            HexNumberWalkData.WalkToNextHexNumber(ref hexNumberWalkData);
        }
    }

    // PoisonC.pas:204
    public bool ValidMoveDirection(int direction)
    {
        int hexX = default;
        int hexY = default;
        MapLevel level = Owner.Owner;
        int cloudHexY = HexY;
        HexGeometry.CenterHexNumberToHex(HexX, cloudHexY, hexNumber: direction, ref hexX, ref hexY);
        HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: direction, ref hexX, ref hexY);
        return hexX >= 10 && hexY >= 10 && hexX + 10 <= level.Width && hexY + 10 <= level.Height;
    }

    // PoisonC.pas:216
    public void UpdateCloud()
    {
        if (TurnsRemaining != 1)
        {
            _updated = true;
            if (TurnsRemaining != 0)
            {
                TurnsRemaining -= 1;
            }

            if (_drifting)
            {
                int direction = 0;
                List<byte> directions = [];
                bool isValid = false;
                directions.Add(_direction.TruncateToByte());
                directions.Add(_direction != 1 ? (_direction - 1).TruncateToByte() : (byte)6);

                directions.Add(_direction != 6 ? (_direction + 1).TruncateToByte() : (byte)1);

                while (directions.Count != 0 && !isValid)
                {
                    direction = directions[GetEngine().StrategicMap.Random(directions.Count)];
                    isValid = ValidMoveDirection(direction);
                    if (!isValid)
                    {
                        _ = directions.Remove(direction.TruncateToByte());
                    }
                }
                if (!isValid)
                {
                    int tries = 20;
                    while (!isValid && tries != 0)
                    {
                        direction = GetEngine().StrategicMap.Random(6) + 1;
                        isValid = ValidMoveDirection(direction);
                        tries -= 1;
                    }
                }

                if (isValid)
                {
                    int oldHexX = HexX;
                    int oldHexY = HexY;
                    _direction = direction.TruncateToByte();
                    int hexLevel = HexLevel;
                    int cloudHexY = HexY;
                    int hexX = default;
                    int hexY = default;
                    HexGeometry.CenterHexNumberToHex(HexX, cloudHexY, hexNumber: direction, ref hexX, ref hexY);
                    HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: direction, ref hexX, ref hexY);
                    Disconnect();
                    StrategicMap strategicMap = GetEngine().StrategicMap;
                    UpdateMapFields(strategicMap.MapContainer.GetMapLevel(hexLevel), oldHexX, oldHexY);
                    StoredHexX = hexX.TruncateToSByte();
                    StoredHexY = hexY.TruncateToSByte();
                    Owner = strategicMap.MapContainer.GetField(hexX, hexY, hexLevel);
                    Connect();
                    UpdateMapFields(GetEngine().StrategicMap.MapContainer.GetMapLevel(hexLevel), hexX, hexY);
                }
            }

            TriggerDamage();
        }
        else
        {
            Dispose();
        }
    }

    public new class Resource(CustomNode? owner) : MultiHexMapObjectResource(owner)
    {

        // PoisonC.pas:286
        public new const int ClassId = 135_744;

        // PoisonC.pas:292
        public override int ResourceUserClassId() => PoisonCloud.ClassId;

        // PoisonC.pas:289
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_poisonCloudText);

        private static readonly string s_poisonCloudText = "Poison Cloud";

    }
}

#nullable disable warnings
// Translated from AoWTC.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;

using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;

using Aow.Rtl;

namespace Aow.Game.Combat;

// MovePoints. UnitHexSprite. PositionIndex. PositionGroup. CanFlee. DeathMethod
public class TacticalBattleUnit(CustomNode? owner) : CombatUnit(owner)
{
    public int MovePoints { get; set; }
    // The sprite of a unit on the battle map. Null before the unit is placed and after it left the map,
    // for which a reader asks UnitHexSpriteOrNull.
    [AllowNull]
    public TacticalBattleUnitHexSprite UnitHexSprite { get => field!; set; }
    public TacticalBattleUnitHexSprite? UnitHexSpriteOrNull => UnitHexSprite;
    public byte PositionIndex { get; set; }
    public byte PositionGroup { get; set; }
    public bool CanFlee { get; set; }
    public TacticalBattleUnitDeathMethod DeathMethod { get; set; }

    // AoWTC.pas:2612
    public override void NewTurn(byte combatPlayer)
    {
        base.NewTurn(combatPlayer);
        if (combatPlayer == (byte)CombatPlayer && GetEnabled())
        {
            MovePoints = Moves;
        }
    }

    // AoWTC.pas:2629
    public override int ExecuteDamage(int damage) => ExecuteDamageCore(damage, allowRetiredBlood: false);

    internal override int ExecuteDispelledSummonDamageCore(int damage) => ExecuteDamageCore(damage, allowRetiredBlood: true);

    private int ExecuteDamageCore(int damage, bool allowRetiredBlood)
    {
        void MakeBlood()
        {
            bool bloodAllowed = GetEnabled() || (allowRetiredBlood && IsDamageableDispelledSummon());
            if (bloodAllowed && UnitHexSprite is not null && Troop.BloodType != BloodType.None)
            {
                int hitPoints = HitPoints;
                int count = damage >= hitPoints && (GetAbilityEnabled(AbilityId.Decay) || DeathMethod == TacticalBattleUnitDeathMethod.Explode)
                    ? PresentationRandom.Draw(5) + 10
                    : PresentationRandom.Draw(damage + 7) - 4;

                int x2 = default;
                int y2 = default;
                while (count > 0)
                {
                    int direction = PresentationRandom.Draw(12);
                    if (direction > 6)
                    {
                        direction = 0;
                    }

                    int hexY = UnitHexSprite.HexY;
                    HexGeometry.CenterHexNumberToHex(UnitHexSprite.HexX, hexY, hexNumber: direction, ref x2, ref y2);
                    CombatMap combatMap = GetEngine().CombatMap;
                    if (combatMap.MapContainer.MapLevels[0].Field[x2, y2].TerrainNumber is not (sbyte)TerrainType.Water and not (sbyte)TerrainType.Lava)
                    {
                        TacticalBattleBloodHexSprite blood = new(combatMap.MapContainer.MapLevels[0].Field[x2, y2]);
                        blood.Activate();
                        blood.OffsetX = PresentationRandom.Draw(32) - 32;
                        blood.OffsetY = PresentationRandom.Draw(32) - 32;
                        blood.Frame = PresentationRandom.Draw(GetEngine().GamePack.ImageSequences.ImageSequences[4].TotalSequenceFrames);
                    }

                    count -= 1;
                }
            }
        }

        MakeBlood();
        int result = base.ExecuteDamage(damage);
        if (!GetEnabled())
        {
            if (UnitHexSprite is not null)
            {
                if (GetAbilityEnabled(AbilityId.Decay))
                {
                    MakeHitBlood(this, damage: 100);
                    for (int i = 0; i <= 9; i++)
                    {
                        BattleEffectSprite effect = GetEngine().CombatMap.AddEffect(BattleEffectType.DecayComet);
                        effect.AbilityIndex = AbilityId.SpellCasting;
                        effect.SpellIndex = SpellId.MindDecay.Value;
                        int hexY = UnitHexSprite.HexY;
                        HexGeometry.HexToPixel(UnitHexSprite.HexX, hexY, out int x, out int y);
                        Point3D xyz = new();
                        effect.Path.Add(xyz);
                        Point3DList path2 = effect.Path;
                        path2[0].X = x + 16;
                        effect.Path = path2;
                        Point3DList path3 = effect.Path;
                        path3[0].Y = y + 8;
                        effect.Path = path3;
                        for (int j = 0; j <= 10; j++)
                        {
                            // AoWTC.pas:2679,2681. AoWTCPCK.dpl 0x004206EC holds 0.1 for both speed and vertical speed.
                            // Horizontal speed does not change the arc point count. MakeArcPath stops on height.
                            float speed = (float)((PresentationRandom.Draw(50) + 50) * 0.1);
                            float gravity = (float)1.5;
                            float vz = (float)((DelphiRandom.Random(25) + 25) * 0.1);
                            float z = 0;
                            int count = effect.Path.Count;
                            Point3D? path = effect.Path[count - 1];
                            int fPathCount = effect.Path.Count;
                            Point3D? pathZ = effect.Path[fPathCount - 1];
                            int count2 = effect.Path.Count;
                            Point3D? pathX = effect.Path[count2 - 1];
                            Point3DList path4 = effect.Path;
                            EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: pathX.X, y: path.Y - pathZ.Z, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path4);
                            effect.Path = path4;
                        }
                    }
                }
                else
                {
                    int hexY = UnitHexSprite.HexY;
                    int hexX = UnitHexSprite.HexX;
                    CombatMap engineCombatMap = GetEngine().CombatMap;
                    bool condition = engineCombatMap.MapContainer.MapLevels[0].Field[hexX, hexY].TerrainNumber != TerrainType.Water.ToOriginal();
                    if (condition)
                    {
                        int fUnitHexSpriteHexY = UnitHexSprite.HexY;
                        int fUnitHexSpriteHexX = UnitHexSprite.HexX;
                        condition = engineCombatMap.MapContainer.MapLevels[0].Field[fUnitHexSpriteHexX, fUnitHexSpriteHexY].TerrainNumber != TerrainType.Lava.ToOriginal();
                    }

                    if (condition)
                    {
                        int fUnitHexSpriteHexY = UnitHexSprite.HexY;
                        int fUnitHexSpriteHexX = UnitHexSprite.HexX;
                        TacticalBattleCorpseHexSprite corpse = new(engineCombatMap.MapContainer.MapLevels[0].Field[fUnitHexSpriteHexX, fUnitHexSpriteHexY])
                        {
                            UnitGraphics = UnitHexSprite.UnitGraphicsResource
                        };
                        ImageSequence? sequence = corpse.UnitGraphics.Sequences.ImageSequences[30];
                        if (sequence is not null)
                        {
                            corpse.Frame = PresentationRandom.Draw(sequence.TotalSequenceFrames);
                        }

                        switch (DeathMethod)
                        {
                            case TacticalBattleUnitDeathMethod.Normal:
                                switch (Troop.BloodType)
                                {
                                    case BloodType.None:
                                        corpse.SequenceIndex = -1;
                                        break;
                                    case BloodType.Red:
                                    case BloodType.Blue:
                                    case BloodType.Green:
                                    default:
                                        {
                                            corpse.SequenceIndex = ((int)Troop.UnitSize & 0b0111_1111) + 30;
                                            if (corpse.SequenceIndex > 32)
                                            {
                                                corpse.SequenceIndex = 32;
                                            }
                                        }

                                        break;
                                }

                                break;
                            case TacticalBattleUnitDeathMethod.Explode:
                                corpse.SequenceIndex = -1;
                                break;
                            default:
                                break;
                        }

                        corpse.OffsetX = PresentationRandom.Draw(10) - 5;
                        corpse.OffsetY = PresentationRandom.Draw(10) - 5;
                        if (Troop.GetUnitType() != UnitType.Machine)
                        {
                            corpse.Unit = this;
                        }

                        corpse.Activate();
                    }
                }

                int hexY2 = UnitHexSprite.HexY;
                int hexX2 = UnitHexSprite.HexX;
                int hexY3 = UnitHexSprite.HexY;
                Rect r = new(UnitHexSprite.HexX, hexY3, hexX2 + 1, hexY2 + 1);
                GetEngine().CombatMap.UnitSelection.RemoveMoveObject(UnitHexSprite);
                UnitHexSprite?.Dispose();
                UnitHexSprite = null;
                GetEngine().CombatMap.TriggerMapChangedEvent(r, L: 0);
            }
        }
        else
        {
            if (UnitHexSprite is not null)
            {
                int unitGraphicsResourceIndex = Troop.UnitGraphicsResourceIndex;
                UnitHexSprite.SetUnitGraphicsResourceIndex(unitGraphicsResourceIndex);
            }
        }

        return result;
    }

    // AoWTC.pas:2605
    public int GetPositionValue()
    {
        int result = GetAttack() + GetDamage() + GetDefense() + (Moves / 3);
        if (SupportCombatMode(CombatModes.MediumRange))
        {
            result -= 100;
        }

        if (SupportCombatMode(CombatModes.LongRange))
        {
            result -= 200;
        }

        return result;
    }

    // AoWTC.pas:2618
    public void MovedTo(MapField? oldField, MapField newField, int moveCost)
    {
        MovePoints -= moveCost;
        if (MovePoints < 0)
        {
            MovePoints = 0;
        }

        if (GetAbilityEnabled(AbilityId.Ignition))
        {
            int hexY = UnitHexSprite.HexY;
            EffectPaths.CreateFire(50, UnitHexSprite.HexX, hexY, engine: GetEngine());
        }

        GetEngine().CombatMap.OnUnitChanged(UnitHexSprite);
    }

    internal static void MakeHitBlood(TacticalBattleUnit unitObject, int damage)
    {
        BattleEffectSprite effect = unitObject.GetEngine().CombatMap.AddEffect(BattleEffectType.Blood);
        Point3D point = new();
        effect.Path.Add(point);
        switch (damage)
        {
            case >= 1 and <= 3:
                point.Z = 1;
                break;
            case >= 4 and <= 7:
                point.Z = 2;
                break;
            case >= 8 and <= 100:
                point.Z = 3;
                break;
            default:
                break;
        }

        switch (unitObject.Troop.BloodType)
        {
            case BloodType.None:
                point.Z += 5;
                break;
            case BloodType.Red:
            case BloodType.Blue:
            case BloodType.Green:
            default:
                break;
        }

        int hexY = unitObject.UnitHexSprite.HexY;
        _ = point.X;
        _ = point.Y;
        HexGeometry.HexToPixel(unitObject.UnitHexSprite.HexX, hexY, out int x, out int y);
        point.X = x;
        point.Y = y;
        point.X = PresentationRandom.Draw(10) + point.X + 11;
        UnitSize unitSize = unitObject.Troop.UnitSize;
        point.Y = PresentationRandom.Draw(10) + point.Y + 9 - ((int)unitSize * 10);
    }

    internal static CombatMoveTokenEvent? CreateCombatMoveTokenEvent(TacticalBattleUnit unitObject, MovePath path)
    {
        return RefCountedInitialization.Run(
            () => new CombatMoveTokenEvent(null),
            initialize: built =>
            {
                built.Holder = unitObject;
                _ = built.Setup(unitObject, path);
            });
    }

    internal static bool MoveCombatUnit(TacticalBattleUnit unitObject, MovePath path)
    {
        bool result = false;
        sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(unitObject.GetPlayer());
        StrategicMap strategicMap = unitObject.GetEngine().StrategicMap;
        if (strategicMap.TokenManager.PlayerReady(PlayerId.FromOriginal(player)) && path.Count > 1)
        {
            int movePoints = unitObject.MovePoints;
            int cost = 0;
            int index = path.Count;
            while (index != 0 && cost <= movePoints)
            {
                index--;
                cost += path[index].MoveCost;
            }

            if (cost > movePoints)
            {
                index++;
            }

            if (index < path.Count - 1)
            {
                MovePath newPath = [];
                for (int i = index, last = path.Count - 1; i <= last; i++)
                {
                    _ = newPath.Add(path[i]);
                }

                CombatMoveTokenEvent? eventValue = CreateCombatMoveTokenEvent(unitObject, path: newPath);
                if (eventValue is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () =>
                    {
                        sbyte unitObjectPlayer = (sbyte)PlayerIdExtensions.ToOriginal(unitObject.GetPlayer());
                        strategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(unitObjectPlayer)).AddEvent(eventValue);
                    });
                    result = true;
                }

                newPath?.Dispose();
            }
        }

        return result;
    }
}

public enum TacticalBattleUnitDeathMethod : byte
{
    Normal = 0, Explode = 1
}

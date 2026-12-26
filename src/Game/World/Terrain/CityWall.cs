// Translated from CityWall.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.World.Terrain;

public class CityWall(CustomNode? owner) : CombatImageLibraryTerrain(owner), ICombatStrikeTarget
{

    // CityWall.pas:78
    public new const int ClassId = 2_229_508;

    public int HitPoints { get; private set; }

    private int _damageImage;
    private int _flagId;
    private bool _playSound;

    public int WallType { get; private set; }

    // CityWall.pas:133
    public override FootprintCell<OverlayType> GetOverlay(int index) => index == 0 ? HitPoints == 0 ? OverlayType.Rubble : OverlayType.Obstacle : base.GetOverlay(index);

    // CityWall.pas:230
    public virtual void TakeAbilityStrike(Ability ability, CombatStrike strike, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0
            && (WallType == 1
                ? ability.StrikeReach.HasFlag(StrikeTargets.WoodenWalls)
                : ability.StrikeReach.HasFlag(StrikeTargets.StoneWalls)))
        {
            AbilityCombatInfo abilityInfo = default;
            ability.GetCombatInfo(strike.Attacker.Troop, info: ref abilityInfo);
            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16_777_215);
            int defense = GetDefense();
            int executeDamageRole = AbilityRules.ExecuteDamageRole(abilityInfo.Damage, attackDefense: abilityInfo.Attack - defense, engine: GetEngine());
            SetHitPoints(HitPoints - executeDamageRole);
        }
    }

    // CityWall.pas:230
    public virtual void TakeSpellStrike(Spell spell, CombatStrike strike, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0
            && (WallType == 1
                ? spell.StrikeReach.HasFlag(StrikeTargets.WoodenWalls)
                : spell.StrikeReach.HasFlag(StrikeTargets.StoneWalls)))
        {
            if (strike.SingleImpactSound)
            {
                _playSound = !strike.SoundPlayed;
            }

            SpellCombatInfo spellInfo = default;
            spell.GetCombatInfo(strike.Attacker.Troop, info: ref spellInfo);
            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16_777_215);
            int defense = GetDefense();
            int executeDamageRole = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - defense, engine: GetEngine());
            SetHitPoints(HitPoints - executeDamageRole);
            if (strike.SingleImpactSound)
            {
                strike.SoundPlayed = true;
            }
        }
    }

    // CityWall.pas:230
    public virtual void TakeFireDamage(MapFieldVisit visit)
    {
        if (visit.HexNumber == 0 && WallType == 1)
        {
            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16_777_215);
            int defense = GetDefense();
            int executeDamageRole = AbilityRules.ExecuteDamageRole(TacticalTables.TacticalBattleDamage[1], attackDefense: TacticalTables.TacticalBattleAttack[1] - defense, engine: GetEngine());
            SetHitPoints(HitPoints - executeDamageRole);
        }
    }

    // CityWall.pas:155
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        if (info.HexNumber == 0)
        {
            if (HitPoints == 0)
            {
                moveResult.Code = ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: 6 - MovementTables.FirstOverlay);
            }
            else
            {
                if (((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Wall))
                {
                    moveResult.Code = 25;
                    moveResult.Done = true;
                }
                else
                {
                    moveResult.Code = ((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.WallCrushing) && HexX == ((MoveControl)info.Sender).Destination.X && HexY == ((MoveControl)info.Sender).Destination.Y
                        ? 0
                        : StandingWallMoveCost(((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Troop, table: ((MoveControl)info.Sender).MovePointTable, terrainNumber: info.MapField.TerrainNumber);
                }
            }

            moveResult.Done = true;
        }
    }

    /// <summary>
    /// The cost of a move onto a standing wall hex (TCityWall.CanMoveOn, CityWall.pas:155-176): Flying,
    /// Pass Wall and Wall Climbing by name read the no-overlay column of the move point table, Floating is
    /// refused, and any other troop reads the wall column (overlay 8). Only the flying template fills that
    /// column, and only on terrains 0 to 5, so a Wind Walking troop crosses a wall on grass and not on Dirt,
    /// the underground floor. -1 refuses the move. A missing troop has no ability.
    /// </summary>
    public static int StandingWallMoveCost(Troop? troop, in MovePointTable table, int terrainNumber)
    {
        return troop is not null && (troop.GetAbilityEnabled(AbilityId.Flying) || troop.GetAbilityEnabled(AbilityId.PassWall) || troop.GetAbilityEnabled(AbilityId.WallClimbing))
            ? table.CostOf(terrainNumber, overlayIndex: -1 - MovementTables.FirstOverlay)
            : troop is not null && troop.GetAbilityEnabled(AbilityId.Floating)
                ? -1
                : table.CostOf(terrainNumber, overlayIndex: 8 - MovementTables.FirstOverlay);
    }

    /// <summary>
    /// Issue 409 (docs/specs/deviations.md section 8): whether the troop moves onto a standing wall hex of
    /// this terrain in a tactical battle, by the wall's own rule (<see cref="StandingWallMoveCost"/>) and the
    /// troop's own move point table. The battle AI, the strategic predictor and the fast battle ask this
    /// one rule.
    /// </summary>
    public static bool CanCross(Troop? troop, int terrainNumber)
    {
        if (troop is null)
        {
            return false;
        }

        troop.CreateMovePointTable(out MovePointTable table);
        return StandingWallMoveCost(troop, table: table, terrainNumber: terrainNumber) > 0;
    }

    // CityWall.pas:180
    // A negative terrain number does not reach this check in play: every shipped tactical map covers
    // wall hexes with hexagons, ClearTerrain keeps hexagons, RandomMap skips negative samples, and
    // CanMoveOn rejects a blank field except for WallCrushing at its destination. In Delphi
    // FMovePointTable[-1, 8] reads byte 1 of FProcessedCount in front of the table.
    public override int CanMoveOver(in HexSpriteSenderInfo info)
    {
        return info.HexNumber == 0
            ? HitPoints == 0 || ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.PassWall) || ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.WallClimbing) || ((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Climbing) || ((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Wall)
                ? 1
                : ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Floating)
                    ? 0
                    : info.MapField.TerrainNumber < 0
                        ? 0
                        : ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: 8 - MovementTables.FirstOverlay) != 0 ? 1 : 0
            : 1;
    }

    // CityWall.pas:81
    public override void Activate()
    {
        base.Activate();
        if (!GetEngine().CombatMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            bool isRazed = false;
            _playSound = true;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            MapCoordinate battleLocation = GetEngine().BattleLocation;
            MapField field = strategicMap.MapContainer.GetMapLevel(battleLocation.MapLevel).GetField(battleLocation.X, battleLocation.Y);
            City? city = field.FindNoneTransparentHexSprite<City>();
            if (city is not null)
            {
                WallType = city.WallType;
                isRazed = city.GetRazed();
                _flagId = city.Player is null ? -1 : strategicMap.Players.GetPlayers(city.Player).PlayerRace;
            }
            else
            {
                Tower? tower = field.FindNoneTransparentHexSprite<Tower>();
                if (tower is not null)
                {
                    WallType = 1;
                    isRazed = tower.GetRazed();
                    _flagId = tower.Player is null ? -1 : strategicMap.Players.GetPlayers(tower.Player).PlayerRace;
                }
                else
                {
                    WallType = 0;
                }
            }

            if (WallType == 0)
            {
                RemoveFromMap();
                int hexY = HexY;
                int hexX = HexX;
                UpdateMapFields(GetEngine().CombatMap.MapContainer.GetMapLevel(0), hexX, hexY);
                Dispose();
            }
            else
            {
                if (isRazed)
                {
                    SetHitPoints(0);
                }
                else
                {
                    SetHitPoints(TacticalTables.WallMaxHitPoints[WallType - 1]);
                }

                if (_flagId == -1)
                {
                    _flagId = 32;
                }

                GetEngine().CombatMap.Walls.Add(this);
            }
        }
        else
        {
            WallType = 2;
        }
    }

    // CityWall.pas:147
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        base.UpdateMapField(info);
        if (info.HexNumber == 0)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOnFlag | MapField.MoveOverFlag;
        }
    }

    // CityWall.pas:141
    public override bool ValidTerrainType(int terrainType) => true;

    // CityWall.pas:144
    public override int GetTerrainTypeImage(int terrainType) => 0;

    // CityWall.pas:363
    public override void ShowShadow(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
    }

    // CityWall.pas:130
    public int Direction => GetResource<Resource>().Direction;

    // CityWall.pas:197
    public new int GetDefense() => -2;

    // CityWall.pas:200
    public void SetHitPoints(int hitPoints)
    {
        if (hitPoints < 0)
        {
            hitPoints = 0;
        }

        if (hitPoints < HitPoints)
        {
            if (hitPoints == 0)
            {
                CombatMap combatMap = GetEngine().CombatMap;
                combatMap.Combat.CombatData.WallBreached = true;
                if (_playSound && combatMap.PlaySounds)
                {
                    _ = AudioPlayback.PlaySample("SFX\\HIT_DEATH\\D_WOODLG.WAV");
                }

                BattleEffectSprite effect = GetEngine().CombatMap.AddEffect(BattleEffectType.WallSmoke);
                Point3D point = new();
                effect.Path.Add(point);
                _ = point.X;
                _ = point.Y;
                HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int x, out int y);
                point.X = x;
                point.Y = y;
                point.X = PresentationRandom.Draw(20) + point.X + 6;
                point.Y = PresentationRandom.Draw(20) + point.Y - 20;
            }
            else
            {
                if (_playSound && GetEngine().CombatMap.PlaySounds)
                {
                    _ = AudioPlayback.PlaySample("SFX\\HIT_DEATH\\D_WOODMD.WAV");
                }
            }
        }

        HitPoints = hitPoints;
        _damageImage = TacticalTables.WallMaxHitPoints[WallType - 1] == HitPoints
            ? 0
            : TacticalTables.WallMaxHitPoints[WallType - 1] / 2 < HitPoints ? 1 : HitPoints > 0 ? 2 : 3;

        _playSound = true;
    }

    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        int surfaceX = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "TCityWall.Show");
        pixelXSurface = surfaceX;
        int surfaceY = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "TCityWall.Show");
        pixelYSurface = surfaceY;
        int hexY = HexY;
        int hexX = HexX;
        int terrainOffset = GetEngine().CombatMap.MapContainer.GetMapLevel(0).GetField(hexX, hexY).TerrainNumber switch
        {
            3 => 10,
            5 or 7 or 12 => 20,
            _ => 0,
        };
        int sequenceBase = TacticalArithmetic.Add(WallIsIndex[WallType - 1], right: terrainOffset, procedure: "TCityWall.Show");
        int sequenceIndex = TacticalArithmetic.Add(sequenceBase, right: _damageImage, procedure: "TCityWall.Show");
        // The wall resources of the game set all have image sequences.
        ImageSequence? sequence = base.Resource.ImageSequenceList!.GetImageSequence(sequenceIndex);
        if (sequence is not null)
        {
            do
            {
                int imageIndex;
                switch (sequence.Layer)
                {
                    case 7:
                        imageIndex = sequence.GetFrameIndex(GetEngine().CombatMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                        if (imageIndex != -1)
                        {
                            if (!GetEngine().CombatMap.Status.Contains(HexSpriteMapStatuses.Editting))
                            {
                                int hexX2 = HexX;
                                int hexY2 = HexY;
                                int shiftedFrame = TacticalArithmetic.Add(hexX2, right: GetEngine().StrategicMap.Frame, procedure: "TCityWall.Show");
                                int frameOffset = TacticalArithmetic.Add(shiftedFrame, right: hexY2 * 100, procedure: "TCityWall.Show");
                                int sequenceY = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "TCityWall.Show");
                                int flagY = TacticalArithmetic.Add(sequenceY, right: 16, procedure: "TCityWall.Show");
                                int shiftedX = TacticalArithmetic.Add(pixelXSurface, right: 21, procedure: "TCityWall.Show");
                                int flagX = TacticalArithmetic.Add(shiftedX, right: sequence.OffsetX, procedure: "TCityWall.Show");
                                GetEngine().GamePack.FlagControl.ShowFlag(flagX, flagY, frameOffset: frameOffset, flagId: (byte)_flagId, lockedSurface, showBase: false);
                            }
                        }

                        break;
                    default:
                        {
                            imageIndex = sequence.GetUnloopedFrameIndex(ImageIndex);
                            if (imageIndex != -1)
                            {
                                int imageY = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "TCityWall.Show");
                                int imageX = TacticalArithmetic.Add(pixelXSurface, right: sequence.OffsetX, procedure: "TCityWall.Show");
                                ImageDraw.Required(sequence.ImageLibrary, index: imageIndex).Show(imageX, imageY, lockedSurface);
                            }
                        }

                        break;
                }

                sequence = sequence.Next;
            }
            while (sequence is not null);
        }
    }

    private static ReadOnlySpan<int> WallIsIndex => [30, 0];

    public new class Resource(CustomNode? owner) : CombatImageLibraryTerrainResource(owner)
    {

        // CityWall.pas:366
        public new const int ClassId = 2_229_509;

        public int Direction { get; private set; }

        // CityWall.pas:369
        public override void PersistFields(IPersister persister)
        {
            base.PersistFields(persister);
            Direction = persister.Byte("Direction", value: Direction.TruncateToByte());
        }

        // CityWall.pas:378
        public override int ResourceUserClassId() => CityWall.ClassId;

        // CityWall.pas:375
        public override string ResourceEditName() => "Combat City Wall";

    }
}

// Translated from CombatStructure.pas.
using Aow.Engine.Nodes;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.World.Terrain;

public class CombatStructure : CombatFixedImageLibraryTerrain, ICombatStrikeTarget
{
    public CombatStructure(CustomNode? owner) : base(owner) => SetHitPoints(5);

    // CombatStructure.pas:57
    public new const int ClassId = 2_229_510;

    public int HitPoints { get; private set; }

    private bool _playSound;

    // CombatStructure.pas:229
    public override FootprintCell<OverlayType> GetOverlay(int index) => ((MapObject)this).Resource.TerrainList.GetTerrain(index).Value is not null ? HitPoints == 0 ? OverlayType.Rubble : OverlayType.Obstacle : FootprintCell<OverlayType>.Keep;

    // CombatStructure.pas:104
    public virtual void TakeAbilityStrike(Ability ability, CombatStrike strike, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0 && ability.StrikeReach.HasFlag(StrikeTargets.Structures))
        {
            AbilityCombatInfo abilityInfo = default;
            ability.GetCombatInfo(strike.Attacker.Troop, info: ref abilityInfo);
            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16_777_215);
            int defense = GetDefense();
            int executeDamageRole = AbilityRules.ExecuteDamageRole(abilityInfo.Damage, attackDefense: abilityInfo.Attack - defense, engine: GetEngine());
            SetHitPoints(HitPoints - executeDamageRole);
        }
    }

    // CombatStructure.pas:104
    public virtual void TakeSpellStrike(Spell spell, CombatStrike strike, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0 && spell.StrikeReach.HasFlag(StrikeTargets.Structures))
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

    // CombatStructure.pas:104
    public virtual void TakeFireDamage(MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16_777_215);
            int defense = GetDefense();
            int executeDamageRole = AbilityRules.ExecuteDamageRole(TacticalTables.TacticalBattleDamage[1], attackDefense: TacticalTables.TacticalBattleAttack[1] - defense, engine: GetEngine());
            SetHitPoints(HitPoints - executeDamageRole);
        }
    }

    // CombatStructure.pas:216
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        if (((MapObject)this).Resource.TerrainList.GetUsed(info.HexNumber))
        {
            moveResult.Code = HitPoints == 0
                ? ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: 6 - MovementTables.FirstOverlay)
                : ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Floating)
                    ? -1
                    : ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: 8 - MovementTables.FirstOverlay);

            moveResult.Done = true;
        }
    }

    // CombatStructure.pas:60
    public override void Activate()
    {
        base.Activate();
        if (!GetEngine().CombatMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            _playSound = true;
            bool isRazed = false;
            GameEngine engine = GetEngine();
            MapCoordinate battleLocation = engine.BattleLocation;
            PlayerStructure? structure = engine.StrategicMap.MapContainer.GetMapLevel(battleLocation.MapLevel).GetField(battleLocation.X, battleLocation.Y).FindNoneTransparentHexSprite<PlayerStructure>();
            if (structure is not null)
            {
                isRazed = structure.GetRazed();
            }

            if (isRazed)
            {
                SetHitPoints(0);
            }
            else
            {
                SetHitPoints(5);
            }
        }
        else
        {
            SetHitPoints(5);
        }
    }

    // CombatStructure.pas:208
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        base.UpdateMapField(info);
        if (info.HexNumber == 0)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOnFlag | MapField.MoveOverFlag;
        }
    }

    // CombatStructure.pas:253
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel) => base.CanPlace(mapContainer, hexX, hexY, hexLevel);

    // CombatStructure.pas:250
    public override bool CanPlaceOnHexSprite(HexSprite hexSprite) => base.CanPlaceOnHexSprite(hexSprite) || hexSprite is CombatRoad;

    // CombatStructure.pas:247
    public override bool ValidTerrainType(int terrainType) => true;

    // CombatStructure.pas:237
    public override int GetTerrainTypeImage(int terrainType) => terrainType == 3 ? 20 : (byte)terrainType is (byte)Map.TerrainType.Wasteland or (byte)Map.TerrainType.Dirt ? 40 : 0;

    // CombatStructure.pas:244
    public override void ShowShadow(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
    }

    // CombatStructure.pas:79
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
                if (_playSound && GetEngine().CombatMap.PlaySounds)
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
        _playSound = true;
    }
}

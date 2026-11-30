#nullable disable warnings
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
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.World.Terrain;

public class CombatStructure : CombatFixedImageLibraryTerrain
{
    public CombatStructure(CustomNode? owner) : base(owner) => SetHitPoints(5);

    // CombatStructure.pas:57
    public new const int ClassId = 2_229_510;

    public int HitPoints { get; private set; }

    private bool _playSound;

    // CombatStructure.pas:229
    public override FootprintCell<OverlayType> GetOverlay(int index) => ((MapObject)this).Resource.TerrainList.GetTerrain(index).Value is not null ? HitPoints == 0 ? OverlayType.Rubble : OverlayType.Obstacle : FootprintCell<OverlayType>.Keep;

    // CombatStructure.pas:104
    public override void MapFieldMessageProc(ref MapFieldMessage message)
    {
        base.MapFieldMessageProc(ref message);
        if (message.HexNumber == 0)
        {
            AbilityCombatInfo abilityInfo = default;
            SpellCombatInfo spellInfo = default;
            switch (message.MessageId)
            {
                case 200704:
                    GetEngine().GamePack.AbilityControl[AbilityId.SelfDestruct].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref abilityInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense = GetDefense();
                    int executeDamageRole = AbilityRules.ExecuteDamageRole(abilityInfo.Damage, attackDefense: abilityInfo.Attack - defense);
                    SetHitPoints(HitPoints - executeDamageRole);
                    break;
                case 200705:
                    GetEngine().GamePack.AbilityControl[AbilityId.HurlBoulder].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref abilityInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense2 = GetDefense();
                    int executeDamageRole2 = AbilityRules.ExecuteDamageRole(abilityInfo.Damage, attackDefense: abilityInfo.Attack - defense2);
                    SetHitPoints(HitPoints - executeDamageRole2);
                    break;
                case 200706:
                    GetEngine().GamePack.AbilityControl[AbilityId.FireCannon].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref abilityInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense3 = GetDefense();
                    int executeDamageRole3 = AbilityRules.ExecuteDamageRole(abilityInfo.Damage, attackDefense: abilityInfo.Attack - defense3);
                    SetHitPoints(HitPoints - executeDamageRole3);
                    break;
                case 200707:
                    GetEngine().GamePack.SpellControl[SpellId.Fireball].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref spellInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense4 = GetDefense();
                    int executeDamageRole4 = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - defense4);
                    SetHitPoints(HitPoints - executeDamageRole4);
                    break;
                case 200714:
                    GetEngine().GamePack.AbilityControl[AbilityId.CallFlames].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref abilityInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense5 = GetDefense();
                    int executeDamageRole5 = AbilityRules.ExecuteDamageRole(abilityInfo.Damage, attackDefense: abilityInfo.Attack - defense5);
                    SetHitPoints(HitPoints - executeDamageRole5);
                    break;
                case 200715:
                    GetEngine().GamePack.SpellControl[SpellId.CallFlames].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref spellInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense6 = GetDefense();
                    int executeDamageRole6 = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - defense6);
                    SetHitPoints(HitPoints - executeDamageRole6);
                    break;
                case 200722:
                    if (message.Param[1].Int is 30 or 86)
                    {
                        GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(message.Param[1].Int)].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref abilityInfo);
                        RandSeed = GetEngine().StrategicMap.Random(16777215);
                        int defense7 = GetDefense();
                        int executeDamageRole7 = AbilityRules.ExecuteDamageRole(abilityInfo.Damage, attackDefense: abilityInfo.Attack - defense7);
                        SetHitPoints(HitPoints - executeDamageRole7);
                    }

                    break;
                case 200723:
                    if (message.Param[1].Int == 114)
                    {
                        GetEngine().GamePack.SpellControl[SpellId.FromInt32(message.Param[1].Int)].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref spellInfo);
                        RandSeed = GetEngine().StrategicMap.Random(16777215);
                        int defense7 = GetDefense();
                        int executeDamageRole7 = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - defense7);
                        SetHitPoints(HitPoints - executeDamageRole7);
                    }

                    break;
                case 200710:
                    GetEngine().GamePack.SpellControl[SpellId.GreatHail].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref spellInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense8 = GetDefense();
                    int executeDamageRole8 = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - defense8);
                    SetHitPoints(HitPoints - executeDamageRole8);
                    break;
                case 200717:
                    GetEngine().GamePack.SpellControl[SpellId.ShockWave].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref spellInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense9 = GetDefense();
                    int executeDamageRole9 = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - defense9);
                    SetHitPoints(HitPoints - executeDamageRole9);
                    break;
                case 200718:
                    GetEngine().GamePack.SpellControl[SpellId.SacrificialFlame].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref spellInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense10 = GetDefense();
                    int executeDamageRole10 = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - defense10);
                    SetHitPoints(HitPoints - executeDamageRole10);
                    break;
                case 200708:
                    _playSound = message.Param[1].Int == 0;
                    GetEngine().GamePack.SpellControl[SpellId.Tremors].GetCombatInfo(message.Param[0].As<CombatUnit>().Troop, info: ref spellInfo);
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense11 = GetDefense();
                    int executeDamageRole11 = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - defense11);
                    SetHitPoints(HitPoints - executeDamageRole11);
                    MapFieldMessageParameters param = message.Param;
                    param[1] = 1;
                    message.Param = param;
                    break;
                case 200711:
                    RandSeed = GetEngine().StrategicMap.Random(16777215);
                    int defense12 = GetDefense();
                    int executeDamageRole12 = AbilityRules.ExecuteDamageRole(TacticalTables.TacticalBattleDamage[1], attackDefense: TacticalTables.TacticalBattleAttack[1] - defense12);
                    SetHitPoints(HitPoints - executeDamageRole12);
                    break;
                default:
                    break;
            }
        }
    }

    // CombatStructure.pas:216
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        if (((MapObject)this).Resource.TerrainList.GetUsed(info.HexNumber))
        {
            moveResult.Code = HitPoints == 0
                ? ((MoveControl)info.Sender).MovePointTable[info.MapField.TerrainNumber][6 - MovementTables.FirstOverlay]
                : ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Floating)
                    ? -1
                    : ((MoveControl)info.Sender).MovePointTable[info.MapField.TerrainNumber][8 - MovementTables.FirstOverlay];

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
            bool razed = false;
            PlayerStructure structure = GetEngine().StrategicMap.MapContainer.GetMapLevel(CombatPlacement.CombatLLocation).GetField(CombatPlacement.CombatXLocation, CombatPlacement.CombatYLocation).FindNoneTransparentHexSprite<PlayerStructure>();
            if (structure is not null)
            {
                razed = structure.GetRazed();
            }

            if (razed)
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
    public void SetHitPoints(int value)
    {
        if (value < 0)
        {
            value = 0;
        }

        if (value < HitPoints)
        {
            if (value == 0)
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
                point.X = Random(20) + point.X + 6;
                point.Y = Random(20) + point.Y - 20;
            }
            else
            {
                if (_playSound && GetEngine().CombatMap.PlaySounds)
                {
                    _ = AudioPlayback.PlaySample("SFX\\HIT_DEATH\\D_WOODMD.WAV");
                }
            }
        }

        HitPoints = value;
        _playSound = true;
    }
}

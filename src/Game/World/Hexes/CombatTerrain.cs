// Translated from CombatTerrain.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.World.Hexes;

public class CombatTerrain(CustomNode? owner) : TerrainMapObject(owner), ICombatStrikeTarget
{

    // CombatTerrain.pas:82
    public new const int ClassId = 2_228_582;

    private CombatTerrainShadow? _shadow;
    private int _hitPoints;

    private int _defense;

    // CombatTerrain.pas:85
    public override void Dispose()
    {
        TeardownSequence teardown = new();
        teardown.Step("shadow", step: DestroyShadow);
        teardown.Step("terrain", step: base.Dispose);
        teardown.Finish();
    }

    // CombatTerrain.pas:269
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

    // CombatTerrain.pas:275
    public override void RemoveFromMap()
    {
        MapLevel mapLevel = Owner.Owner;
        base.RemoveFromMap();
        UpdateMapFields(mapLevel, StoredHexX, StoredHexY);
    }

    // CombatTerrain.pas:149
    public virtual void TakeAbilityStrike(Ability ability, CombatStrike strike, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0
            && ability.StrikeReach.HasFlag(StrikeTargets.Terrain)
            && (byte)base.Resource.DecorationType is >= 1 and <= 3)
        {
            AbilityCombatInfo abilityInfo = default;
            ability.GetCombatInfo(strike.Attacker.Troop, info: ref abilityInfo);
            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16_777_215);
            int executeDamageRole = AbilityRules.ExecuteDamageRole(abilityInfo.Damage, attackDefense: abilityInfo.Attack - _defense, engine: GetEngine());
            SetHitPoints(_hitPoints - executeDamageRole);
        }
    }

    // CombatTerrain.pas:149
    public virtual void TakeSpellStrike(Spell spell, CombatStrike strike, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0
            && spell.StrikeReach.HasFlag(StrikeTargets.Terrain)
            && (byte)base.Resource.DecorationType is >= 1 and <= 3)
        {
            SpellCombatInfo spellInfo = default;
            spell.GetCombatInfo(strike.Attacker.Troop, info: ref spellInfo);
            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16_777_215);
            int executeDamageRole = AbilityRules.ExecuteDamageRole(spellInfo.Damage, attackDefense: spellInfo.Attack - _defense, engine: GetEngine());
            SetHitPoints(_hitPoints - executeDamageRole);
            if (strike.SingleImpactSound)
            {
                strike.SoundPlayed = true;
            }
        }
    }

    // CombatTerrain.pas:149
    public virtual void TakeFireDamage(MapFieldVisit visit)
    {
        if (visit.HexNumber == 0 && (byte)base.Resource.DecorationType is >= 1 and <= 3)
        {
            GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16_777_215);
            int executeDamageRole = AbilityRules.ExecuteDamageRole(TacticalTables.TacticalBattleDamage[1], attackDefense: TacticalTables.TacticalBattleAttack[1] - _defense, engine: GetEngine());
            SetHitPoints(_hitPoints - executeDamageRole);
        }
    }

    // CombatTerrain.pas:291
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        if (((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Floating))
        {
            if (base.Resource.TerrainList.GetOverlay(info.HexNumber).Value == OverlayType.Obstacle)
            {
                moveResult.Code = -1;
                moveResult.Done = true;
            }
        }
    }

    // CombatTerrain.pas:254
    public override void Activate()
    {
        base.Activate();
        _hitPoints = (byte)base.Resource.DecorationType is >= 1 and <= 3 ? 3 : 0;

        _defense = -2;
        CreateShadow();
    }

    // CombatTerrain.pas:263
    public override void Deactivate()
    {
        DestroyShadow();
        base.Deactivate();
    }

    // CombatTerrain.pas:284
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        base.UpdateMapField(info);
        if (info.HexNumber < base.Resource.TerrainList.Count)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOnFlag;
        }
    }

    // CombatTerrain.pas:124
    public override void MakeVisible(VisibilityList visibilityList)
    {
        if (!Status.Contains(MapObjectStatuses.Visible))
        {
            base.MakeVisible(visibilityList);
            if (_shadow is not null)
            {
                _ = visibilityList.AddSortChild(sortValue: _shadow.GetShowPriority(), child: _shadow);
            }
        }
    }

    // CombatTerrain.pas:91
    public override MapObjectResourceList GetResourceList(GameEngine engine) => engine.GamePack.CombatResources;

    // CombatTerrain.pas:106
    public override bool CanPlaceOnHexSprite(HexSprite hexSprite) => base.CanPlaceOnHexSprite(hexSprite) || hexSprite is AbstractRoad;

    // CombatTerrain.pas:96
    public void DestroyShadow()
    {
        if (_shadow is not null)
        {
            try
            {
                if (Visible)
                {
                    // A visible terrain stands on the map that the engine runs.
                    _ = base.Resource.Engine.HexSpriteMap!.DynamicVisibleHexSprite.RemoveChild(_shadow);
                }

                _shadow.Dispose();
            }
            finally
            {
                _shadow = null;
            }
        }
    }

    // CombatTerrain.pas:111
    public void CreateShadow()
    {
        // The combat terrain resources of the game set all have image sequences.
        if (base.Resource.ImageSequenceList!.GetImageSequence(40) is not null)
        {
            if (_shadow is not null)
            {
                DestroyShadow();
            }

            StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
            if (strategicMap is null || strategicMap.ShowUnitShadows)
            {
                _shadow = new CombatTerrainShadow(null)
                {
                    Holder = CreationHolder(),
                    Terrain = this
                };
            }
        }
    }

    // CombatTerrain.pas:133-136, 231-238: the original ignores value and sets FDamaged, which nothing reads.
    public void SetHitPoints(int value)
    {
    }

    // CombatTerrain.pas:138
    public void ShowShadow(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(StoredHexX, StoredHexY, out int x, out int y);
        int difference = TacticalArithmetic.Subtract(x, right: pixelXSurface, procedure: "TCombatTerrain.ShowShadow");
        pixelXSurface = difference;
        int difference2 = TacticalArithmetic.Subtract(y, right: pixelYSurface, procedure: "TCombatTerrain.ShowShadow");
        pixelYSurface = difference2;
        base.Resource.ShowComplexImage(pixelXSurface, pixelYSurface, lockedSurface, index: 40, offset: (uint)(Owner.HexX + (Owner.HexY << 4)));
    }

    public new class Resource(CustomNode? owner) : TerrainMapObjectResource(owner)
    {

        // CombatTerrain.pas:301
        public new const int ClassId = 2_228_583;

        private int _burnValue;

        public int Defense { get; private set; }

        private int _hitPoints;
        private bool _meleeTarget;

        // CombatTerrain.pas:310
        public override void PersistFields(IPersister persister)
        {
            base.PersistFields(persister);
            Defense = persister.UnsignedByte(name: "Defense", value: Defense);
            _burnValue = persister.UnsignedByte(name: "BurnValue", value: _burnValue);
            _hitPoints = persister.Byte("HitPoints", value: _hitPoints.TruncateToByte());
            _meleeTarget = persister.Boolean("MeleeTarget", value: _meleeTarget);
        }

        // CombatTerrain.pas:304
        public override int ResourceUserClassId() => CombatTerrain.ClassId;

        // CombatTerrain.pas:307
        public override string ResourceEditName() => "Combat Terrain";

    }
}

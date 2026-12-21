#nullable disable warnings
// Translated from PoisonP.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;

using Aow.Game.Draw;
using Aow.Game.Draw.Animations;

using Aow.Game.Events;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.World.Terrain;

// summoning status. caster player. remaining turns. original overlay
public class PoisonPlant(CustomNode? owner) : ImageLibraryTerrainMapObject(owner), IArmyPresenceObserver, IFieldHazard, ITurnCycle
{

    // PoisonP.pas:87
    public new const int ClassId = 131_998;

    public PoisonPlantStatuses PlantStatus { get; set; } = PoisonPlantStatuses.None;

    public PlayerId? CasterPlayer { get; set; } = null;
    public int DaysRemaining { get; set; } = -1;
    public int OriginalOverlay { get; set; } = -1;

    // PoisonP.pas:97
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        CasterPlayer = persister.OptionalPlayer("CasterPlayer", value: CasterPlayer, fallback: -1, width: IdWidth.SByte);
        DaysRemaining = CountDomain.RequireLoaded(
            persister,
            field: "DaysRemaining",
            value: persister.SByte("DaysRemaining", value: DaysRemaining.TruncateToSByte(), fallback: -1),
            minimum: CountDomain.SignedDurationMinimum,
            maximum: CountDomain.SignedDurationMaximum,
            objectName: "PoisonPlant");
        OriginalOverlay = persister.SByte("OriginalOverlay", value: OriginalOverlay.TruncateToSByte(), fallback: -1);
    }

    // PoisonP.pas:255
    public virtual void StartTurnAfterChildren(PlayerId? player) => NewTurn(player ?? PlayerId.FromInt32(PlayerId.NoneValue));

    // PoisonP.pas:261
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (!PlantStatus.Contains(PoisonPlantStatuses.Summoning))
        {
            base.Show(pixelXSurface, pixelYSurface, lockedSurface);
        }
    }

    // PoisonP.pas:240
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

    // PoisonP.pas:246
    public override void RemoveFromMap()
    {
        MapLevel level = Owner.Owner;
        base.RemoveFromMap();
        UpdateMapFields(level, StoredHexX, StoredHexY);
    }

    public virtual void ArmyArrived(ArmyHexSprite sprite, MapFieldVisit visit)
    {
        if (base.Resource.TerrainList.GetTerrain(visit.HexNumber).Value is not null)
        {
            ArmyPlaced(sprite);
        }
    }

    public virtual bool? Endangers(ArmyHexSprite sprite, MapFieldVisit visit)
        => base.Resource.TerrainList.GetTerrain(visit.HexNumber).Value is not null
            && !sprite.Army.ImmunityTypes(255).Contains(DamageTypes.Poison)
            && PoisonPlantActive()
            ? true
            : null;

    public override void RestoreTerrain(MapFieldVisit visit)
    {
        // { Original excludes player zero from early restoration. }
        if (base.Resource.TerrainList.GetTerrain(visit.HexNumber).Value is not null && PlayerIdExtensions.ToOriginal(CasterPlayer) > 0 && DaysRemaining > 0)
        {
            RestoreTerrain();
        }
    }

    // PoisonP.pas:209
    public override int CanMoveOver(in HexSpriteSenderInfo info)
    {
        return base.Resource.TerrainList.GetTerrain(info.HexNumber).Value is not null && PoisonPlantActive()
            ? !CanDoDamage(((MoveControl)info.Sender).Settings.Units) ? 1 : 0
            : 1;
    }

    // PoisonP.pas:203
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (base.Resource.TerrainList.GetTerrain(info.HexNumber).Value is not null)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOverFlag;
        }
    }

    // PoisonP.pas:92
    public bool PoisonPlantActive() => TerrainType is not ((sbyte)Map.TerrainType.Snow or (sbyte)Map.TerrainType.Wasteland);

    // PoisonP.pas:105
    public bool CanDoDamage(UnitUserList units)
    {
        bool result = false;
        int i = units.Count;
        while (!result && i != 0)
        {
            i -= 1;
            Troop? u = units.GetUnit(i);
            result = !u.GetImmunityTypes().Contains(DamageTypes.Poison) && !u.GetAbilityEnabled(AbilityId.Flying);
        }

        return result;
    }

    // PoisonP.pas:120
    public void TriggerArmyDamage(ArmyHexSprite? armyHexSprite)
    {
        int count = 0;
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        ArmyEventLog log = RefCountedInitialization.Run(
            () => new ArmyEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: s_poisonPlantDamageText);
                built.Player = armyHexSprite.Army.Player;
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
        {
            string poisonPlantDamage = AbilityRules.TranslateResourceString(GetEngine(), S: s_poisonPlantDamageText);
            _ = log.ArmyMessages.Add(poisonPlantDamage);
            log.ArmyIcon = 1;
            log.ArmyView.Setup(armyHexSprite.Army, selection: 255);
            UnitCollection units = armyHexSprite.Army.Units;
            for (int i = 0, last = units.Count - 1; i <= last; i++)
            {
                Troop? u = units.GetUnit(i);
                _ = u.AddRef();
                if (!u.GetImmunityTypes().Contains(DamageTypes.Poison) && !u.GetAbilityEnabled(AbilityId.Flying))
                {
                    int damage = u.ExecuteDamageRole(4, damage: 3, damageTypes: DamageTypes.Poison);
                    if (damage > u.GetHitPoints())
                    {
                        damage = u.GetHitPoints();
                    }

                    if (damage != 0)
                    {
                        u.SetHitPoints((sbyte)(u.GetHitPoints() - damage));
                        if (u.GetHitPoints() != 0)
                        {
                            _ = u.ExecuteDamageEffects(DamageTypes.Poison);
                        }

                        count += 1;
                    }

                    log.DamageValues.Add(damage.TruncateToByte());
                    log.DamageTypes.Add(((int)DamageType.Poison).TruncateToByte());
                }
                else
                {
                    log.DamageValues.Add(0);
                    log.DamageTypes.Add(((int)DamageType.NonSpecific).TruncateToByte());
                }

                _ = u.Release();
            }

            log.ValidateGameOver();
            if (count != 0)
            {
                EventLog.DistributeLocationEventLog(y: HexY, level: HexLevel, x: HexX, log: log, player: log.Player, execute: true);
            }

            armyHexSprite.Army.Validate();
        });
    }

    // PoisonP.pas:168
    public void ArmyPlaced(ArmyHexSprite? armyHexSprite)
    {
        if (PoisonPlantActive() && !GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            TriggerArmyDamage(armyHexSprite);
        }
    }

    // PoisonP.pas:174
    public void RestoreTerrain()
    {
        MapField? mapField = Owner;
        int originalOverlay = OriginalOverlay;
        Dispose();
        if (originalOverlay > 0)
        {
            GetEngine().StrategicMap.PlaceTerrain(mapField.HexX, mapField.HexY, L: mapField.HexLevel, terrainType: mapField.TerrainNumber, overlayType: originalOverlay);
        }
    }

    // PoisonP.pas:186
    public void NewTurn(PlayerId player)
    {
        if (PoisonPlantActive())
        {
            ArmyHexSprite armyHexSprite = Owner.GetArmyHexSprite();
            if (armyHexSprite is not null && player == armyHexSprite.Army.Player)
            {
                TriggerArmyDamage(armyHexSprite);
            }
        }

        if (player == CasterPlayer && DaysRemaining > 0)
        {
            DaysRemaining = CountDomain.StepDownSigned(DaysRemaining);
            if (DaysRemaining == 0)
            {
                RestoreTerrain();
            }
        }
    }

    // PoisonP.pas:267
    public void ShowSummonAnimation(Animation animation, int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        int hexLevel = animation.HexLevel;
        int hexY = animation.HexY;
        int hexX = animation.HexX;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MapField mapField = strategicMap.MapContainer.GetField(hexX, hexY, hexLevel);
        if (this == mapField.FindOwnedChild(ClassId) && GetEngine().AnimationDetail != 0 && animation.FrameCounter == 0)
        {
            bool condition = PlayerIdExtensions.ToOriginal(strategicMap.SeatedPlayer) == animation.Tag;
            if (!condition)
            {
                int hexLevel2 = HexLevel;
                int hexY2 = HexY;
                int hexX2 = HexX;
                condition = strategicMap.WatchingTerrain(hexX2, hexY2, L: hexLevel2, radius: 0);
            }

            if (condition)
            {
                _ = GetEngine().GamePack.SpellControl[SpellId.PoisonPlants].CastSounds.Play(0);
            }
        }
    }

    // PoisonP.pas:279
    public void NewFrameSummonAnimation(Animation animation, int frameCounter)
    {
        int hexLevel = animation.HexLevel;
        int hexY = animation.HexY;
        int hexX = animation.HexX;
        MapField field = GetEngine().StrategicMap.MapContainer.GetField(hexX, hexY, hexLevel);
        if (this == field.FindOwnedChild(ClassId) && frameCounter == 9)
        {
            PlantStatus &= ~PoisonPlantStatuses.Summoning;
        }
    }

    private static readonly string s_poisonPlantDamageText = "Poison Plant Damage";

    public new class Resource(CustomNode owner) : ImageLibraryTerrainMapObjectResource(owner)
    {

        // PoisonP.pas:293
        public new const int ClassId = 131_999;

        // PoisonP.pas:298
        public override int ResourceUserClassId() => PoisonPlant.ClassId;

        // PoisonP.pas:288
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_poisonPlantText);

        private static readonly string s_poisonPlantText = "Poison Plant";

    }
}

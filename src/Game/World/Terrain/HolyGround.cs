#nullable disable warnings
// Translated from HolyG.pas.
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

// Mode, Player, Duration, OriginalOverlay
public class HolyGround(CustomNode? owner) : ImageLibraryTerrainMapObject(owner), IArmyPresenceObserver, IFieldHazard, ITurnCycle
{

    // HolyG.pas:92
    public new const int ClassId = 131_987;

    public HolySummonings Mode { get; set; }

    public PlayerId? Player { get; set; } = PlayerId.Independent;
    public int Duration { get; set; }
    public int OriginalOverlay { get; set; }

    // HolyG.pas:201
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Player = persister.OptionalPlayer("Player", value: Player, fallback: -1, width: IdWidth.SByte);
        Duration = CountDomain.RequireLoaded(
            persister,
            field: "Duration",
            value: persister.SByte("Duration", value: Duration.TruncateToSByte(), fallback: -1),
            minimum: CountDomain.SignedDurationMinimum,
            maximum: CountDomain.SignedDurationMaximum,
            objectName: "HolyGround");
        OriginalOverlay = persister.SByte("OriginalOverlay", value: OriginalOverlay.TruncateToSByte(), fallback: -1);
    }

    // HolyG.pas:243
    public virtual void StartTurnAfterChildren(PlayerId? player) => NewTurn(player ?? PlayerId.FromInt32(PlayerId.NoneValue));

    // HolyG.pas:249
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (!Mode.Contains(HolySummonings.Summoning))
        {
            base.Show(pixelXSurface, pixelYSurface, lockedSurface);
        }
    }

    // HolyG.pas:187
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

    // HolyG.pas:193
    public override void RemoveFromMap()
    {
        MapLevel level = Owner.Owner;
        base.RemoveFromMap();
        UpdateMapFields(level, StoredHexX, StoredHexY);
    }

    public virtual void ArmyArrived(ArmyHexSprite sprite, MapFieldVisit visit)
    {
        if (base.Resource.TerrainList.Terrain[visit.HexNumber].Value is not null && !GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            ArmyPlaced(sprite);
        }
    }

    public virtual bool? Endangers(ArmyHexSprite sprite, MapFieldVisit visit)
    {
        if (base.Resource.TerrainList.Terrain[visit.HexNumber].Value is not null)
        {
            if (CanDoDamage(sprite.Army.Units))
            {
                return true;
            }
        }
        return null;
    }

    public override void RestoreTerrain(MapFieldVisit visit)
    {
        // The original leaves out player 0 (deviations.md section 125).
        if (base.Resource.TerrainList.Terrain[visit.HexNumber].Value is not null && EndsEarly(Player, daysRemaining: Duration))
        {
            RestoreTerrain();
        }
    }

    // HolyG.pas:209
    public override int CanMoveOver(in HexSpriteSenderInfo info)
    {
        return base.Resource.TerrainList.Terrain[info.HexNumber].Value is not null
            ? !CanDoDamage(((MoveControl)info.Sender).Settings.Units.Units) ? 1 : 0
            : 1;
    }

    // HolyG.pas:181
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (base.Resource.TerrainList.Terrain[info.HexNumber].Value is not null)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOverFlag;
        }
    }

    // HolyG.pas:95
    public void TriggerArmyDamage(ArmyHexSprite? army)
    {
        int damaged = 0;
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        ArmyEventLog log = RefCountedInitialization.Run(
            () => new ArmyEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: s_holyGroundDamageText);
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
        {
            string holyGroundDamage = AbilityRules.TranslateResourceString(GetEngine(), S: s_holyGroundDamageText);
            _ = log.ArmyMessages.Add(holyGroundDamage);
            log.ArmyIcon = 2;
            log.Player = army.Army.Player;
            log.ArmyView.Setup(army.Army, selection: 255);
            Army armyLocal = army.Army;
            for (int i = 0, last = armyLocal.Units.Count - 1; i <= last; i++)
            {
                Troop? troop = armyLocal.Units.GetUnit(i);
                bool condition = troop.GetAlignment() != Alignment.Unaligned;
                if (condition)
                {
                    Alignment alignment = troop.GetAlignment();
                    condition = AlignmentTables.PureEvilAlignments.Contains(alignment.ToFlag());
                }

                if (condition && !troop.GetAbilityEnabled(AbilityId.Flying))
                {
                    int damage = troop.ExecuteDamageRole(3, damage: 4, damageTypes: DamageTypes.Holy);
                    if (damage > troop.GetHitPoints())
                    {
                        damage = troop.GetHitPoints();
                    }

                    if (damage != 0)
                    {
                        troop.SetHitPoints((sbyte)(troop.GetHitPoints() - damage));
                        damaged += 1;
                    }

                    log.DamageValues.Add(damage.TruncateToByte());
                    log.DamageTypes.Add(((int)DamageType.Holy).TruncateToByte());
                }
                else
                {
                    log.DamageValues.Add(0);
                    log.DamageTypes.Add(((int)DamageType.NonSpecific).TruncateToByte());
                }
            }

            log.ValidateGameOver();
            if (damaged != 0)
            {
                EventLog.DistributeLocationEventLog(y: HexY, level: HexLevel, x: HexX, log: log, player: log.Player, execute: true);
            }
        });
        army.Army.Validate();
    }

    // HolyG.pas:139
    public void ArmyPlaced(ArmyHexSprite? army)
    {
        if (!GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            TriggerArmyDamage(army);
        }
    }

    // HolyG.pas:144
    public void RestoreTerrain()
    {
        MapField? field = Owner;
        int overlay = OriginalOverlay;
        Dispose();
        if (overlay > 0)
        {
            GetEngine().StrategicMap.PlaceTerrain(field.HexX, field.HexY, L: field.HexLevel, terrainType: field.TerrainNumber, overlayType: overlay);
        }
    }

    // HolyG.pas:154
    public void NewTurn(PlayerId player)
    {
        ArmyHexSprite army = Owner.GetArmyHexSprite();
        if (army is not null && player == army.Army.Player)
        {
            TriggerArmyDamage(army);
        }

        if (player == Player && Duration > 0)
        {
            Duration = CountDomain.StepDownSigned(Duration);
            if (Duration == 0)
            {
                RestoreTerrain();
            }
        }
    }

    // HolyG.pas:166
    public bool CanDoDamage(UnitCollection units)
    {
        bool result = false;
        int i = units.Count;
        while (!result && i != 0)
        {
            i -= 1;
            Troop? troop = units.GetUnit(i);
            bool condition = !troop.GetImmunityTypes().Contains(DamageTypes.Holy) && troop.GetAlignment() != Alignment.Unaligned;
            if (condition)
            {
                Alignment alignment = troop.GetAlignment();
                condition = AlignmentTables.PureEvilAlignments.Contains(alignment.ToFlag());
            }

            result = condition && !troop.GetAbilityEnabled(AbilityId.Flying);
        }

        return result;
    }

    // HolyG.pas:254
    public void ShowSummonAnimation(Animation animation, int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        int hexLevel = animation.HexLevel;
        int hexY = animation.HexY;
        int hexX = animation.HexX;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MapField field = strategicMap.MapContainer.GetField(hexX, hexY, hexLevel);
        if (this == field.FindOwnedChild(ClassId) && GetEngine().AnimationDetail != 0 && animation.FrameCounter == 0)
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
                _ = GetEngine().GamePack.SpellControl[SpellId.HolyWoods].CastSounds.Play(0);
            }
        }
    }

    // HolyG.pas:265
    public void NewFrameSummonAnimation(Animation animation, int frameCounter)
    {
        int hexLevel = animation.HexLevel;
        int hexY = animation.HexY;
        int hexX = animation.HexX;
        MapField field = GetEngine().StrategicMap.MapContainer.GetField(hexX, hexY, hexLevel);
        if (this == field.FindOwnedChild(ClassId) && frameCounter == 9)
        {
            Mode &= ~HolySummonings.Summoning;
        }
    }

    private static readonly string s_holyGroundDamageText = "Holy Ground Damage";

    public new class Resource(CustomNode owner) : ImageLibraryTerrainMapObjectResource(owner)
    {

        // HolyG.pas:276
        public new const int ClassId = 131_988;

        // HolyG.pas:279
        public override int ResourceUserClassId() => HolyGround.ClassId;

        // HolyG.pas:273
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_holyGroundText);

        private static readonly string s_holyGroundText = "Holy Ground";

    }
}

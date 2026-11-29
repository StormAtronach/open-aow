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
public class PoisonPlant(CustomNode? owner) : ImageLibraryTerrainMapObject(owner)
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
        DaysRemaining = persister.SByte("DaysRemaining", value: DaysRemaining.TruncateToSByte(), fallback: -1);
        OriginalOverlay = persister.SByte("OriginalOverlay", value: OriginalOverlay.TruncateToSByte(), fallback: -1);
    }

    // PoisonP.pas:255
    public override void MessageProc(ref EngineMessage message, EngineObject? sender)
    {
        base.MessageProc(ref message, sender);
        if (message.MessageId == 537001986)
        {
            NewTurn(PlayerId.FromInt32((sbyte)message.Payload.Int));
        }
    }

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

    // PoisonP.pas:218
    public override void MapFieldMessageProc(ref MapFieldMessage message)
    {
        base.MapFieldMessageProc(ref message);
        if (message.MessageId == 4418)
        {
            if (base.Resource.TerrainList.GetTerrain(message.HexNumber).Value is not null)
            {
                ArmyPlaced(message.Param[0].As<ArmyHexSprite>());
            }
        }
        else
        {
            if (message.MessageId == 4384)
            {
                if (base.Resource.TerrainList.GetTerrain(message.HexNumber).Value is not null && !message.Param[0].As<ArmyHexSprite>().Army.ImmunityTypes(255).Contains(DamageTypes.Poison) && PoisonPlantActive())
                {
                    message.Result = 1;
                }
            }
            else
            {
                if (message.MessageId == 4402)
                {
                    // { Original excludes player zero from early restoration. }
                    if (base.Resource.TerrainList.GetTerrain(message.HexNumber).Value is not null && PlayerIdExtensions.ToOriginal(CasterPlayer) > 0 && DaysRemaining > 0)
                    {
                        RestoreTerrain();
                    }
                }
            }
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
        ArmyEventLog log = new(null, holder: CreationHolder())
        {
            ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: s_poisonPlantDamageText),
            Player = armyHexSprite.Army.Player
        };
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

                _ = log.DamageValues.Add(damage.TruncateToByte());
                _ = log.DamageTypes.Add((int)DamageType.Poison);
            }
            else
            {
                _ = log.DamageValues.Add(0);
                _ = log.DamageTypes.Add((int)DamageType.NonSpecific);
            }

            _ = u.Release();
        }

        log.ValidateGameOver();
        if (count != 0)
        {
            EventLog.DistributeLocationEventLog(y: HexY, level: HexLevel, x: HexX, log: log, player: log.Player, execute: true);
        }

        armyHexSprite.Army.Validate();
        _ = log.Release();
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
            DaysRemaining = (DaysRemaining - 1).TruncateToSByte();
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

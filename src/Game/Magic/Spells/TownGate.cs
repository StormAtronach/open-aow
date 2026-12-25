// Translated from CitySpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Magic.Spells;

public class TownGate : CityTargetSpell
{
    // CitySpells.pas:421
    public TownGate(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.TownGate)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_townGateText);
        CityTargetMode = CityTargetModes.Own | CityTargetModes.SkipSource;
        BaseManaCost = 5;
        SpellLevel = 3;
        MagicSphere = MagicSphere.Cosmos;
    }

    // CitySpells.pas:486
    protected override bool ExecuteTokenEvent(CityTargetSpellTokenEvent tokenEvent, Troop source, int executeCount)
    {
        // TownGate.CreateTokenEvent constructs TownGateTokenEvent.
        TownGateTokenEvent townGateEvent = (TownGateTokenEvent)tokenEvent;
        int selection = default;
        ArmyHexSprite? armyHexSprite = default;
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        // The validation of the event found the army by this id.
        _ = townGateEvent.ArmyId!.RetrieveArmy(ref armyHexSprite, ref selection);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MapField field = strategicMap.MapContainer.GetFieldMapCoordinate(townGateEvent.TeleportLocation);
        armyHexSprite!.Army.ResetDestinationPosition();
        if (strategicMap.SelectedArmy.ArmyHexSprite == armyHexSprite)
        {
            strategicMap.SelectedArmy.Select(armyHexSprite);
        }

        // The original puts a part of an army on the hex of an army as a second one. The map refuses it and the
        // units are gone. The port lets them join the army there, as a whole army does (deviations.md section 220).
        bool isJoining = !GateSwitches.EmulateOriginalBugs && field.GetArmyHexSprite() is not null;
        if (!isJoining && armyHexSprite.Army.ValidateSelection(selection) != armyHexSprite.Army.ValidateSelection(255))
        {
            ArmyHexSprite newArmyHexSprite = new(null) { Holder = CreationHolder() };
            try
            {
                newArmyHexSprite.Army.SetPlayer(armyHexSprite.Army.Player);
                _ = newArmyHexSprite.Army.AddUnitSelection(armyHexSprite.Army.Units, selection);
                _ = GetEngine().StrategicMap.PlaceHex(newArmyHexSprite, townGateEvent.TeleportLocation.X, townGateEvent.TeleportLocation.Y, L: townGateEvent.TeleportLocation.MapLevel);
            }
            catch
            {
                newArmyHexSprite.GiveUnitsBack(armyHexSprite.Army);
                throw;
            }
        }
        else
        {
            if (field.GetArmyHexSprite() is not null)
            {
                // The test above found the army of the field.
                _ = field.GetArmyHexSprite()!.Army.AddUnitSelection(armyHexSprite.Army.Units, selection);
            }
            else
            {
                _ = armyHexSprite.MoveTo(field, moveCost: 0);
            }
        }

        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
        bool showSource = engineStrategicMap.SeatedPlayer == source.Player || engineStrategicMap.Visible(x, y, L: mapLevel, radius: 0);
        bool showTarget = engineStrategicMap.SeatedPlayer == source.Player || engineStrategicMap.Visible(field.HexX, field.HexY, L: field.HexLevel, radius: 0);
        ImageSequenceAnimation animation;
        if (showSource)
        {
            GamePack gamePack = GetEngine().GamePack;
            if (gamePack.SpellControl[SpellId].CastImages.GetImageSequence(0) is not null)
            {
                animation = new ImageSequenceAnimation(null) { Holder = CreationHolder() };
                animation.SetImageSequence(gamePack.SpellControl[SpellId].CastImages.ImageSequences[0]);
                _ = engineStrategicMap.PlaceHex(animation, x, y, L: mapLevel);
            }
        }

        if (showTarget)
        {
            GamePack engineGamePack = GetEngine().GamePack;
            if (engineGamePack.SpellControl[SpellId].CastImages.GetImageSequence(0) is not null)
            {
                animation = new ImageSequenceAnimation(null) { Holder = CreationHolder() };
                animation.SetImageSequence(engineGamePack.SpellControl[SpellId].CastImages.ImageSequences[0]);
                _ = GetEngine().StrategicMap.PlaceHex(animation, field.HexX, field.HexY, L: field.HexLevel);
            }
        }

        StrategicMap centerViewToStrategicMap = GetEngine().StrategicMap;
        if (centerViewToStrategicMap.SeatedPlayer == source.Player)
        {
            centerViewToStrategicMap.CenterViewTo(field.HexX, field.HexY, field.HexLevel);
        }
        else
        {
            if (!GetEngine().StrategicMap.ValidateObservation(source.Player, field.HexX, field.HexY, field.HexLevel, radius: 0))
            {
                _ = GetEngine().StrategicMap.ValidateObservation(source.Player, x, y, mapLevel, radius: 0);
            }
        }

        StrategicMap watchingStrategicMap = GetEngine().StrategicMap;
        if (watchingStrategicMap.SeatedPlayer == source.Player || watchingStrategicMap.Watching(x, y, L: mapLevel, radius: 0) || watchingStrategicMap.Watching(field.HexX, field.HexY, L: field.HexLevel, radius: 0))
        {
            _ = GetEngine().GamePack.SpellControl[SpellId].CastSounds.Play(0);
        }

        CastingDone(source, mana: tokenEvent.EventMana);
        return false;
    }

    // CitySpells.pas:540
    public override bool CanActivate(Troop source, ref string messageText) => base.CanActivate(source, ref messageText);

    // CitySpells.pas:545
    public override void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        base.SetupTargetSelection(source, targetSelection);
        targetSelection.TargetMode &= ~(TargetSelectionModes.FixedLevel | TargetSelectionModes.ValidateDistance);
    }

    // CitySpells.pas:445
    public override TownGateTokenEvent CreateTokenEvent()
        => RefCountedInitialization.Run(
            () => new TownGateTokenEvent(null),
            initialize: built => built.Holder = CreationHolder());

    // CitySpells.pas:450
    public override bool SetupTokenEvent(CityTargetSpellTokenEvent tokenEvent, Troop source, int x, int y, int mapLevel)
    {
        bool result = base.SetupTokenEvent(tokenEvent, source, x, y, mapLevel);
        if (result)
        {
            // Without an army the source has no party to teleport.
            if (source.ArmyOwner is not Army armyOwner)
            {
                return false;
            }

            // The army of a unit that casts on the map has its sprite there.
            ArmyHexSprite armyHexSprite = armyOwner.GetArmyHexSprite()!;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            int selection = armyHexSprite.Army.Player == strategicMap.SeatedPlayer && strategicMap.SelectedArmy.ArmyHexSprite == armyHexSprite
                ? strategicMap.SelectedArmy.Selection
                : 255;

            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
            bool found = false;
            MapLevel level = strategicMap.MapContainer.GetMapLevel(mapLevel);
            while (walk.Radius < 4 && !found)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                {
                    found = ValidTeleportLocation(armyHexSprite, selection, walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), mapLevel: mapLevel.TruncateToSByte());
                }

                if (!found)
                {
                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                }
            }

            if (found)
            {
                // TownGate.CreateTokenEvent constructs TownGateTokenEvent.
                TownGateTokenEvent townGateEvent = (TownGateTokenEvent)tokenEvent;
                ArmyId id = armyHexSprite.Army.CreateId(selection);
                townGateEvent.ArmyId = id;
                MapCoordinate packMapCoordinate = new((sbyte)walk.X, (sbyte)walk.Y, (sbyte)mapLevel);
                townGateEvent.TeleportLocation = packMapCoordinate;
                return true;
            }
            else
            {
                return false;
            }
        }

        return result;
    }

    // CitySpells.pas:432
    public bool ValidTeleportLocation(ArmyHexSprite armyHexSprite, int selection, int x, int y, int mapLevel)
    {
        MapField field = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel);
        bool result = field.GetPlayer() is null || field.GetPlayer() == armyHexSprite.Army.Player;

        if (result)
        {
            result = armyHexSprite.Army.ValidTerrain(selection, terrainType: field.TerrainNumber, overlayType: field.OverlayType.ToOriginal());
            // { CanAddUnitSelection returns arOK (zero) when the destination accepts the selection. }
            // The first read tests for the army that the second one asks.
            return result && (field.GetArmyHexSprite() is null || field.GetArmyHexSprite()!.Army.CanAddUnitSelection(armyHexSprite.Army.Units, selection) == AddUnitsResult.Ok);
        }

        return result;
    }

    private static readonly string s_townGateText = "Town Gate";
}

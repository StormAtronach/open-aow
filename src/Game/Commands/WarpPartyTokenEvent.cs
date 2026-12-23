// Translated from GlobalSpells.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Commands;

// army ID, packed destination
public class WarpPartyTokenEvent(CustomNode? owner) : SpellTokenEvent(owner)
{

    // GlobalSpells.pas:564
    public new const int ClassId = 135_948;

    public ArmyId? ArmyId { get; set; }

    public MapCoordinate WarpLocation { get; internal set; }

    // GlobalSpells.pas:558
    public override void Dispose()
    {
        ArmyId?.Dispose();
        base.Dispose();
    }

    // GlobalSpells.pas:569
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        int location = persister.Int32("WarpLocation", value: StoredCoordinateImage.From(WarpLocation).ToInt32());
        WarpLocation = StoredCoordinateImage.FromInt32(location).Location;
        ArmyId = persister.Created("ArmyId", objectValue: ArmyId);
    }

    // GlobalSpells.pas:576
    public override bool Validate(Hero source)
    {
        // The spell gives the event the id, or the load reads it.
        bool result = base.Validate(source) && ArmyId!.Valid();
        if (result)
        {
            int selection = default;
            ArmyHexSprite? armyHexSprite = default;
            _ = ArmyId!.RetrieveArmy(ref armyHexSprite, ref selection);
            // Valid says that the army is there.
            return GetEngine().GamePack.SpellControl.GetSpell<WarpParty>(SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))).ValidTarget(armyHexSprite!, WarpLocation.X, WarpLocation.Y, mapLevel: WarpLocation.MapLevel);
        }

        return result;
    }

    // GlobalSpells.pas:590
    public override bool Process(Troop source, int executeCount)
    {
        int selection = default;
        ArmyHexSprite? armyHexSprite = default;
        _ = base.Process(source, executeCount);
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        _ = ArmyId!.RetrieveArmy(ref armyHexSprite, ref selection);
        MapField field = GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(WarpLocation);
        // Validate found the army by this id in the same run of the event.
        _ = armyHexSprite!.MoveTo(field, moveCost: 0);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        bool showSource = strategicMap.SeatedPlayer == source.Player || strategicMap.VisibleForPlayer(x, y, mapLevel, player: strategicMap.SeatedPlayer);
        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
        bool showTarget = engineStrategicMap.SeatedPlayer == source.Player || engineStrategicMap.VisibleForPlayer(field.HexX, field.HexY, field.HexLevel, player: engineStrategicMap.SeatedPlayer);
        ImageSequenceAnimation animation;
        if (showSource && GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.GetImageSequence(0) is not null)
        {
            animation = new ImageSequenceAnimation(null) { Holder = CreationHolder() };
            animation.SetImageSequence(GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.ImageSequences[0]);
            _ = GetEngine().StrategicMap.PlaceHex(animation, x, y, L: mapLevel);
        }

        if (showTarget && GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.GetImageSequence(0) is not null)
        {
            animation = new ImageSequenceAnimation(null) { Holder = CreationHolder() };
            animation.SetImageSequence(GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.ImageSequences[0]);
            _ = GetEngine().StrategicMap.PlaceHex(animation, field.HexX, field.HexY, L: field.HexLevel);
        }

        StrategicMap centerViewToStrategicMap = GetEngine().StrategicMap;
        if (source.Player == centerViewToStrategicMap.SeatedPlayer)
        {
            centerViewToStrategicMap.CenterViewTo(field.HexX, field.HexY, field.HexLevel);
        }
        else
        {
            _ = GetEngine().StrategicMap.ValidateObservation(source.Player, field.HexX, field.HexY, field.HexLevel, radius: 0);
        }

        StrategicMap watchingStrategicMap = GetEngine().StrategicMap;
        if (source.Player == watchingStrategicMap.SeatedPlayer || watchingStrategicMap.Watching(x, y, L: mapLevel, radius: 0) || watchingStrategicMap.Watching(field.HexX, field.HexY, L: field.HexLevel, radius: 0))
        {
            _ = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastSounds.Play(0);
        }

        GamePack gamePack = GetEngine().GamePack;
        Spell? spell = gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))];
        gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastingDone(source, mana: spell.BaseManaCost);
        return false;
    }
}

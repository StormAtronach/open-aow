// Translated from GlobalTargetSpells.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;

namespace Aow.Game.Commands;

// Location: packed X/Y/layer coordinates
public class GlobalTargetSpellTokenEvent(CustomNode? owner) : SpellTokenEvent(owner)
{

    // GlobalTargetSpells.pas:401
    public new const int ClassId = 135_976;

    public MapCoordinate Location { get; private set; }

    // GlobalTargetSpells.pas:406
    // packed coordinates
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        int location = persister.Int32("Location", value: StoredCoordinateImage.From(Location).ToInt32());
        Location = StoredCoordinateImage.FromInt32(location).ReadCheckedLocation("Location", ownDocument: persister.OwnDocument(), refuseOriginal: false);
    }

    // GlobalTargetSpells.pas:412
    public void SetLocation(MapCoordinate location) => Location = location;

    public void SetLocation(int x, int y, int layer)
        => SetLocation(new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)layer));

    // A picture that stays for the whole event goes with the event, also with one that the game drops after a failure
    // (deviations.md section 182).
    protected static void EndPicture(ref Animation? picture)
    {
        Animation? animation = picture;
        picture = null;
        animation?.Dispose();
    }

    // GlobalTargetSpells.pas:419
    public void PlayDefaultEffects(int x, int y, int mapLevel)
    {
        GamePack gamePack = GetEngine().GamePack;
        if (gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.GetImageSequence(0) is not null)
        {
            ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
            animation.SetImageSequence(gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.ImageSequences[0]);
            _ = GetEngine().StrategicMap.PlaceHex(animation, x, y, L: mapLevel);
        }

        _ = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastSounds.Play(0);
    }
}

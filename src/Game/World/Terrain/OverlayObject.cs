// Translated from OverlayObject.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.World.Terrain;

public class OverlayObject(CustomNode? owner) : FixedImageLibraryTerrainMapObject(owner)
{

    // OverlayObject.pas:36
    public new const int ClassId = 131_228;

    // OverlayType
    public new class Resource(CustomNode? owner) : FixedImageLibraryTerrainMapObjectResource(owner)
    {

        // OverlayObject.pas:42
        public new const int ClassId = 131_229;

        private int _overlayType;

        // OverlayObject.pas:48
        public override void PersistFields(IPersister persister)
        {
            base.PersistFields(persister);
            _overlayType = persister.Int32("OverlayType", value: _overlayType);
        }

        // OverlayObject.pas:45
        public override int ResourceUserClassId() => OverlayObject.ClassId;

        // OverlayObject.pas:39
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_overlayObjectText);

        private static readonly string s_overlayObjectText = "Overlay Object";

    }
}

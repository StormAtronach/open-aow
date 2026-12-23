// Translated from CombatHex.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.World.Hexes;

public class CombatHex(CustomNode? owner) : AbstractHexagon(owner)
{
    public new const int ClassId = 2_229_504;

    private int _imageVariant;
    private readonly byte[] _transitions = new byte[3];

    // CombatHex.pas:174. The test at CombatHex.pas:176 is `in [0, 6, 14]`, and an empty notice (-1) falls outside it.
    public override void TerrainChanged(in HexSpriteTerrainInfo message)
    {
        if (message.TryGetTerrain(out TerrainType terrain) && (terrain is TerrainType.Water or TerrainType.Ice or TerrainType.Coast))
        {
            if (terrain != TerrainType.Coast)
            {
                int hexLevel = HexLevel;
                int hexY = HexY;
                int hexX = HexX;
                _ = base.Resource.Engine.GamePack.CombatHexes.Place(GetEngine().CombatMap.MapContainer, hexX, hexY, L: hexLevel, terrainType: message.TerrainNumber);
            }
            else
            {
                int hexLevel = HexLevel;
                int hexY = HexY;
                int hexX = HexX;
                _ = base.Resource.Engine.GamePack.CombatHexes.Place(GetEngine().CombatMap.MapContainer, hexX, hexY, L: hexLevel, terrainType: 0);
            }
        }
    }

    // CombatHex.pas:138
    public override void NeighbourTerrainChanged(int hexNumber, in HexSpriteTerrainInfo info)
    {
        if (hexNumber == 0)
        {
            switch (info.HexNumber)
            {
                case 6:
                    UpdateTransition(1);
                    break;
                case 1:
                    UpdateTransition(2);
                    break;
                case 2:
                    UpdateTransition(3);
                    break;
                default:
                    break;
            }
        }
    }

    // CombatHex.pas:148
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (Owner.OverlayType != OverlayType.Road)
        {
            HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
            int difference = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "TCombatHexagon.Show");
            int difference2 = TacticalArithmetic.Subtract(difference, right: 8, procedure: "TCombatHexagon.Show");
            pixelX = difference2;
            TacticalArithmetic.SubtractFrom(ref pixelY, amount: pixelYSurface, procedure: "TCombatHexagon.Show");
            // The hexagon resources of the game set all have image sequences, and the first slot holds one.
            CustomImageLibrary? images = base.Resource.ImageSequenceList!.GetImageSequence(0)!.ImageLibrary;
            ImageDraw.Required(images, index: _imageVariant).Show(pixelX, pixelY, lockedSurface);
            images = GetResource<Resource>().TransitionLibrary;
            for (int side = 1; side <= 3; side++)
            {
                if (_transitions[side - 1] != 255)
                {
                    int difference4 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TCombatHexagon.Show");
                    int difference3 = TacticalArithmetic.Subtract(pixelX, right: 8, procedure: "TCombatHexagon.Show");
                    ImageDraw.Required(images, index: _transitions[side - 1]).Show(difference3, difference4, lockedSurface);
                }
            }
        }
    }

    // CombatHex.pas:168
    public override void Activate()
    {
        base.Activate();
        _imageVariant = PresentationRandom.Draw(12).TruncateToByte();
    }

    // CombatHex.pas:73
    public override MapObjectResourceList GetResourceList(GameEngine engine) => engine.GamePack.CombatResources;

    // CombatHex.pas:134
    public override void UpdateTransitions()
    {
        for (int side = 1; side <= 3; side++)
        {
            UpdateTransition(side.TruncateToByte());
        }
    }

    // CombatHex.pas:76
    public void UpdateTransition(int side)
    {
        int x = default;
        int y = default;
        MapLevel mapLevel = Owner.Owner;
        HexGeometry.CenterHexNumberToHex(Owner.HexX, Owner.HexY, hexNumber: TransitionNeighbours[side - 1], ref x, ref y);
        if (x >= 0 && y >= 0 && x < mapLevel.Width && y < mapLevel.Height)
        {
            int neighbourTerrain = mapLevel.GetField(x, y).TerrainNumber;
            int terrainType = base.Resource.TerrainList.GetTerrain(0).ToOriginal();
            int imageIndex = -1;
            if (neighbourTerrain != terrainType && neighbourTerrain != 7)
            {
                if (terrainType == 0)
                {
                    imageIndex = neighbourTerrain == 6 ? 10 : neighbourTerrain + 4;
                }
                else
                {
                    if (terrainType == 6)
                    {
                        imageIndex = neighbourTerrain == 0 ? 16 : neighbourTerrain + 10;
                    }
                    else
                    {
                        if (terrainType == 12)
                        {
                            imageIndex = 17;
                        }
                        else
                        {
                            if (terrainType == 10)
                            {
                                if (neighbourTerrain == 12)
                                {
                                    imageIndex = 18;
                                }
                                else
                                {
                                    if (neighbourTerrain == 13)
                                    {
                                        imageIndex = 19;
                                    }
                                    else
                                    {
                                        if (neighbourTerrain == 9)
                                        {
                                            imageIndex = 20;
                                        }
                                    }
                                }
                            }
                            else
                            {
                                if (terrainType == 13)
                                {
                                    if (neighbourTerrain == 12)
                                    {
                                        imageIndex = 21;
                                    }
                                    else
                                    {
                                        if (neighbourTerrain == 10)
                                        {
                                            imageIndex = 22;
                                        }
                                        else
                                        {
                                            if (neighbourTerrain == 9)
                                            {
                                                imageIndex = 23;
                                            }
                                        }
                                    }
                                }
                                else
                                {
                                    imageIndex = terrainType == 9 ? neighbourTerrain == 12 ? 24 : 25 : terrainType - 1;
                                }
                            }
                        }
                    }
                }
            }

            if (imageIndex != -1)
            {
                imageIndex = (PresentationRandom.Draw(2) * 3) + (imageIndex * 6) + (side - 1);
                // The value can be missing here, see issue #636: a library file that is not there links no library.
                _transitions[side - 1] = GetResource<Resource>().TransitionLibrary!.GetSafe(imageIndex) is not null ? (byte)imageIndex : (byte)255;
            }
            else
            {
                _transitions[side - 1] = 255;
            }
        }
    }

    private static ReadOnlySpan<byte> TransitionNeighbours => [6, 1, 2];

    public new class Resource(CustomNode? owner) : AbstractHexagonResource(owner)
    {
        public new const int ClassId = 2_229_505;

        public CustomImageLibrary? TransitionLibrary { get; private set; }

        // CombatHex.pas:198
        public override void PlaceOptionsAfterChildren(PlaceOptionsQuery query)
        {
            base.PlaceOptionsAfterChildren(query);
            query.Options = PlaceOptions.Brush | PlaceOptions.DropWhileDown;
        }

        // CombatHex.pas:194. A hexagon of terrain 0 or 6 registers with no control, and neither do
        // the nodes below it.
        public override NodeWalk RegisterWithControlsBeforeChildren()
            => IsUnregisteredTerrain() ? NodeWalk.StopBelow : base.RegisterWithControlsBeforeChildren();

        // CombatHex.pas:194
        public override void RegisterWithControlsAfterChildren()
        {
            if (!IsUnregisteredTerrain())
            {
                base.RegisterWithControlsAfterChildren();
            }
        }

        // CombatHex.pas:194
        public override void AttachToEngineAfterChildren(GameEngine engine)
        {
            base.AttachToEngineAfterChildren(engine);
            TransitionLibrary = GetEngine().GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TCombat\\Base_Hex\\CTransHx.ILB");
        }

        private bool IsUnregisteredTerrain()
        {
            int terrain = TerrainList.GetTerrain(0).ToOriginal();
            return (byte)terrain is 0 or 6;
        }

        // CombatHex.pas:207
        public override LibraryImage? GetCellImage()
        {
            LibraryImage? result = null;
            if (ImageSequenceList is not null && ImageSequenceList.Count > 0 && ImageSequenceList.GetImageSequence(0) is not null)
            {
                // The test above found the sequence. Its library can be missing here, see issue #636: a library
                // file that is not there links no library.
                result = ImageSequenceList.GetImageSequence(0)!.ImageLibrary![10];
            }

            result ??= base.GetCellImage();

            return result;
        }

        // CombatHex.pas:204
        public override int ResourceUserClassId() => CombatHex.ClassId;

        // CombatHex.pas:191
        public override HexControl HexControl => Engine.GamePack.CombatHexes;

        // CombatHex.pas:188
        public override string ResourceEditName() => "Combat Hexagon";

    }
}

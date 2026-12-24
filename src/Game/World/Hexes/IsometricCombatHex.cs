// Translated from IsoCombatHex.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.World.Map;

namespace Aow.Game.World.Hexes;

public class IsometricCombatHex(CustomNode? owner) : UpperIsometricHex(owner)
{

    // IsoCombatHex.pas:40
    public new const int ClassId = 2_229_514;

    // IsoCombatHex.pas:43
    public override MapObjectResourceList GetResourceList(GameEngine engine) => engine.GamePack.CombatResources;

    // IsoCombatHex.pas:46
    public override void ShowDynamic(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        int surfaceX = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "TIsometricCombatHexagon.ShowDynamic");
        int shiftedX = TacticalArithmetic.Subtract(surfaceX, right: 8, procedure: "TIsometricCombatHexagon.ShowDynamic");
        pixelX = shiftedX;
        TacticalArithmetic.SubtractFrom(ref pixelY, amount: pixelYSurface, procedure: "TIsometricCombatHexagon.ShowDynamic");
        // The hexagon resources of the game set all have image sequences.
        CustomImageLibrary? imageLibrary = ((MapObject)this).Resource.ImageSequenceList!.ImageSequences[0].ImageLibrary;
        int variant = FrameFixtureInputs.CombatTextureVariant(this);
        if (variant == 3)
        {
            variant = 0;
        }
        ImageDraw.Required(imageLibrary, index: (Sides >>> 6) + 40).Show(pixelX, pixelY, lockedSurface);
        if (OpenSides != 0)
        {
            TacticalArithmetic.SubtractFrom(ref pixelY, amount: 38, procedure: "TIsometricCombatHexagon.ShowDynamic");
            if ((OpenSides & 1) != 0)
            {
                if ((OpenSides & 0b0010_0000) == 0)
                {
                    int raisedY = TacticalArithmetic.Subtract(pixelY, right: 48, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int imageY = TacticalArithmetic.Subtract(raisedY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int imageX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    ImageDraw.Required(imageLibrary, index: 18).Show(imageX, imageY, lockedSurface);
                }

                if ((OpenSides & 0b0010) == 0)
                {
                    int raisedY = TacticalArithmetic.Subtract(pixelY, right: 48, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int imageY = TacticalArithmetic.Subtract(raisedY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int imageX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    ImageDraw.Required(imageLibrary, index: 19).Show(imageX, imageY, lockedSurface);
                }

                if ((OpenSides & 0b0010_0010) == 0b0010_0010)
                {
                    int raisedY = TacticalArithmetic.Subtract(pixelY, right: 48, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int imageY = TacticalArithmetic.Subtract(raisedY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int imageX = TacticalArithmetic.Subtract(pixelX, right: 20, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    ImageDraw.Required(imageLibrary, index: 23).Show(imageX, imageY, lockedSurface);
                }
                else
                {
                    if ((OpenSides & 0b0010_0010) == 0)
                    {
                        int raisedY = TacticalArithmetic.Subtract(pixelY, right: 50, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageY = TacticalArithmetic.Subtract(raisedY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageX = TacticalArithmetic.Subtract(pixelX, right: 20, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 20).Show(imageX, imageY, lockedSurface);
                    }
                }
            }

            if ((OpenSides & 0b1000) != 0)
            {
                if ((OpenSides & 0b0001_0000) != 0)
                {
                    if ((OpenSides & 0b0010_0000) != 0)
                    {
                        int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageX = TacticalArithmetic.Subtract(leftX, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 17).Show(imageX, imageY, lockedSurface);
                    }
                    else
                    {
                        int imageIndex = TacticalArithmetic.Add(variant, right: 3, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageX = TacticalArithmetic.Subtract(leftX, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: imageIndex).Show(imageX, imageY, lockedSurface);
                    }
                }

                if ((OpenSides & 0b0100) != 0)
                {
                    if ((OpenSides & 0b0010) != 0)
                    {
                        int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int middleX = TacticalArithmetic.Add(leftX, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageX = TacticalArithmetic.Add(middleX, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 16).Show(imageX, imageY, lockedSurface);
                    }
                    else
                    {
                        int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int middleX = TacticalArithmetic.Add(leftX, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageX = TacticalArithmetic.Add(middleX, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: variant + 0).Show(imageX, imageY, lockedSurface);
                    }
                }

                if ((OpenSides & 0b0001_0100) == 0b0001_0100)
                {
                    int imageX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    ImageDraw.Required(imageLibrary, index: 13).Show(imageX, pixelY, lockedSurface);
                }
                else
                {
                    if ((OpenSides & 0b0001_0100) == 0)
                    {
                        int imageX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 6).Show(imageX, pixelY, lockedSurface);
                    }
                }
            }
            else
            {
                if ((OpenSides & 0b0001_0000) != 0)
                {
                    if ((OpenSides & 0b0010_0000) == 0)
                    {
                        int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageX = TacticalArithmetic.Subtract(leftX, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 25).Show(imageX, imageY, lockedSurface);
                    }
                    else
                    {
                        if ((OpenSides & 1) != 0)
                        {
                            int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int imageX = TacticalArithmetic.Subtract(leftX, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            ImageDraw.Required(imageLibrary, index: 15).Show(imageX, imageY, lockedSurface);
                        }
                        else
                        {
                            int imageIndex = TacticalArithmetic.Add(variant, right: 10, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int imageX = TacticalArithmetic.Subtract(leftX, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            ImageDraw.Required(imageLibrary, index: imageIndex).Show(imageX, imageY, lockedSurface);
                        }
                    }
                }

                if ((OpenSides & 0b0100) != 0)
                {
                    if ((OpenSides & 0b0010) == 0)
                    {
                        int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int imageX = TacticalArithmetic.Add(leftX, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 24).Show(imageX, imageY, lockedSurface);
                    }
                    else
                    {
                        if ((OpenSides & 1) != 0)
                        {
                            int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int imageX = TacticalArithmetic.Add(leftX, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            ImageDraw.Required(imageLibrary, index: 14).Show(imageX, imageY, lockedSurface);
                        }
                        else
                        {
                            int imageIndex = TacticalArithmetic.Add(variant, right: 7, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int imageY = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int leftX = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int imageX = TacticalArithmetic.Add(leftX, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            ImageDraw.Required(imageLibrary, index: imageIndex).Show(imageX, imageY, lockedSurface);
                        }
                    }
                }
            }
        }
    }

    public new class Resource(CustomNode? owner) : UpperIsometricHex.Resource(owner)
    {

        // IsoCombatHex.pas:108
        public new const int ClassId = 2_229_515;

        // IsoCombatHex.pas:114
        public override int ResourceUserClassId() => IsometricCombatHex.ClassId;

        // IsoCombatHex.pas:117
        public override HexControl HexControl => Engine.GamePack.CombatHexes;

        // IsoCombatHex.pas:111
        public override string ResourceEditName() => "Combat ISO-Hex";

    }
}

#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from IsoCombatHex.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.World.Map;

namespace Aow.Game.World.Hexes;

public class IsometricCombatHex(CustomNode owner) : UpperIsometricHex(owner)
{

    // IsoCombatHex.pas:40
    public new const int ClassId = 2_229_514;

    // IsoCombatHex.pas:43
    public override MapObjectResourceList GetResourceList(GameEngine engine) => engine.GamePack.CombatResources;

    // IsoCombatHex.pas:46
    public override void ShowDynamic(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        int difference = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "TIsometricCombatHexagon.ShowDynamic");
        int difference2 = TacticalArithmetic.Subtract(difference, right: 8, procedure: "TIsometricCombatHexagon.ShowDynamic");
        pixelX = difference2;
        TacticalArithmetic.SubtractFrom(ref pixelY, amount: pixelYSurface, procedure: "TIsometricCombatHexagon.ShowDynamic");
        CustomImageLibrary imageLibrary = ((MapObject)this).Resource.ImageSequenceList.ImageSequences[0].ImageLibrary;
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
                    int difference4 = TacticalArithmetic.Subtract(pixelY, right: 48, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int difference5 = TacticalArithmetic.Subtract(difference4, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int difference3 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    ImageDraw.Required(imageLibrary, index: 18).Show(difference3, difference5, lockedSurface);
                }

                if ((OpenSides & 0b0010) == 0)
                {
                    int difference7 = TacticalArithmetic.Subtract(pixelY, right: 48, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int difference8 = TacticalArithmetic.Subtract(difference7, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int difference6 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    ImageDraw.Required(imageLibrary, index: 19).Show(difference6, difference8, lockedSurface);
                }

                if ((OpenSides & 0b0010_0010) == 0b0010_0010)
                {
                    int difference10 = TacticalArithmetic.Subtract(pixelY, right: 48, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int difference11 = TacticalArithmetic.Subtract(difference10, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    int difference9 = TacticalArithmetic.Subtract(pixelX, right: 20, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    ImageDraw.Required(imageLibrary, index: 23).Show(difference9, difference11, lockedSurface);
                }
                else
                {
                    if ((OpenSides & 0b0010_0010) == 0)
                    {
                        int difference13 = TacticalArithmetic.Subtract(pixelY, right: 50, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference14 = TacticalArithmetic.Subtract(difference13, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference12 = TacticalArithmetic.Subtract(pixelX, right: 20, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 20).Show(difference12, difference14, lockedSurface);
                    }
                }
            }

            if ((OpenSides & 0b1000) != 0)
            {
                if ((OpenSides & 0b0001_0000) != 0)
                {
                    if ((OpenSides & 0b0010_0000) != 0)
                    {
                        int difference17 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference15 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference16 = TacticalArithmetic.Subtract(difference15, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 17).Show(difference16, difference17, lockedSurface);
                    }
                    else
                    {
                        int sum = TacticalArithmetic.Add(variant, right: 3, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference20 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference18 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference19 = TacticalArithmetic.Subtract(difference18, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: sum).Show(difference19, difference20, lockedSurface);
                    }
                }

                if ((OpenSides & 0b0100) != 0)
                {
                    if ((OpenSides & 0b0010) != 0)
                    {
                        int difference22 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference21 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int sum2 = TacticalArithmetic.Add(difference21, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int sum3 = TacticalArithmetic.Add(sum2, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 16).Show(sum3, difference22, lockedSurface);
                    }
                    else
                    {
                        int difference24 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference23 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int sum4 = TacticalArithmetic.Add(difference23, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int sum5 = TacticalArithmetic.Add(sum4, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: variant + 0).Show(sum5, difference24, lockedSurface);
                    }
                }

                if ((OpenSides & 0b0001_0100) == 0b0001_0100)
                {
                    int difference25 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                    ImageDraw.Required(imageLibrary, index: 13).Show(difference25, pixelY, lockedSurface);
                }
                else
                {
                    if ((OpenSides & 0b0001_0100) == 0)
                    {
                        int difference26 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 6).Show(difference26, pixelY, lockedSurface);
                    }
                }
            }
            else
            {
                if ((OpenSides & 0b0001_0000) != 0)
                {
                    if ((OpenSides & 0b0010_0000) == 0)
                    {
                        int difference29 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference27 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference28 = TacticalArithmetic.Subtract(difference27, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 25).Show(difference28, difference29, lockedSurface);
                    }
                    else
                    {
                        if ((OpenSides & 1) != 0)
                        {
                            int difference32 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int difference30 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int difference31 = TacticalArithmetic.Subtract(difference30, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            ImageDraw.Required(imageLibrary, index: 15).Show(difference31, difference32, lockedSurface);
                        }
                        else
                        {
                            int sum6 = TacticalArithmetic.Add(variant, right: 10, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int difference35 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int difference33 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int difference34 = TacticalArithmetic.Subtract(difference33, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            ImageDraw.Required(imageLibrary, index: sum6).Show(difference34, difference35, lockedSurface);
                        }
                    }
                }

                if ((OpenSides & 0b0100) != 0)
                {
                    if ((OpenSides & 0b0010) == 0)
                    {
                        int difference37 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int difference36 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        int sum7 = TacticalArithmetic.Add(difference36, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                        ImageDraw.Required(imageLibrary, index: 24).Show(sum7, difference37, lockedSurface);
                    }
                    else
                    {
                        if ((OpenSides & 1) != 0)
                        {
                            int difference39 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int difference38 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int sum8 = TacticalArithmetic.Add(difference38, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            ImageDraw.Required(imageLibrary, index: 14).Show(sum8, difference39, lockedSurface);
                        }
                        else
                        {
                            int sum9 = TacticalArithmetic.Add(variant, right: 7, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int difference41 = TacticalArithmetic.Subtract(pixelY, right: 16, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int difference40 = TacticalArithmetic.Subtract(pixelX, right: 19, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            int sum10 = TacticalArithmetic.Add(difference40, right: 32, procedure: "TIsometricCombatHexagon.ShowDynamic");
                            ImageDraw.Required(imageLibrary, index: sum9).Show(sum10, difference41, lockedSurface);
                        }
                    }
                }
            }
        }
    }

    public new class Resource(CustomNode owner) : UpperIsometricHex.Resource(owner)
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

#nullable disable warnings
// Translated from AoWTC.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;
using Aow.Graphics;

namespace Aow.Game.Draw;

// MiscellaneousImages. TargetImages. Frame. FrameCount. Selection. Range
public sealed class RangedPathHexSprite(CustomNode? owner) : FixedVisibleHexSprite(owner)
{

    // AoWTC.pas:4846
    public new const int ClassId = 2_228_485;

    private CustomImageLibrary? _miscellaneousImages;
    private CustomImageLibrary? _targetImages;
    private int _frame;
    private int _frameCount;

    public CombatUnitSelectionControl? Selection { get; set; }
    public int Range { get; set; }

    // The two libraries form a pair and are set together.
    // Test fixture writer for image libraries without Activate linking.
    internal void SetImages(CustomImageLibrary? targetImages, CustomImageLibrary? miscellaneousImages)
    {
        _targetImages = targetImages;
        _miscellaneousImages = miscellaneousImages;
    }

    // AoWTC.pas:4849
    public override int GetShowPriority() => 1_811_939_328;

    // AoWTC.pas:4859
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (Selection is not null)
        {
            if (Selection.TacticalBattleUnitHexSprite is null)
            {
                return;
            }

            int pixelX;
            int pixelY;
            int hexX = default;
            int hexY = default;
            if (Range < 100)
            {
                int count8 = 6;
                int first = 1;
                for (int i = 0, last = Range - 2; i <= last; i++)
                {
                    TacticalArithmetic.AddTo(ref first, amount: count8, procedure: "TRangedPathHS.Show");
                    TacticalArithmetic.AddTo(ref count8, amount: 6, procedure: "TRangedPathHS.Show");
                }

                int sum = TacticalArithmetic.Add(first, right: count8, procedure: "TRangedPathHS.Show");
                int last2 = sum;
                int difference = TacticalArithmetic.Subtract(last2, right: 1, procedure: "TRangedPathHS.Show");
                for (int i = first; i <= difference; i++)
                {
                    int yhx = Selection.TacticalBattleUnitHexSprite.HexY;
                    HexGeometry.CenterHexNumberToHex(Selection.TacticalBattleUnitHexSprite.HexX, yhx, hexNumber: i, ref hexX, ref hexY);
                    HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                    int difference4 = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int sum2 = TacticalArithmetic.Add(difference4, right: 2, procedure: "TRangedPathHS.Show");
                    int difference2 = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    int difference3 = TacticalArithmetic.Subtract(difference2, right: 8, procedure: "TRangedPathHS.Show");
                    ImageDraw.Required(_targetImages, index: 2).Show(difference3, sum2, lockedSurface);
                }
            }

            if (Selection.RangedPath.Count > 0)
            {
                _frameCount++;
                if (_frameCount >= 5)
                {
                    _frameCount = 0;
                    _frame++;
                }

                if (_frame > 1)
                {
                    _frame = 0;
                }

                BattleEffectType effectType;
                if (Selection.TacticalBattleUnitHexSprite.SelectedAbility == 52)
                {
                    TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite = Selection.TacticalBattleUnitHexSprite;
                    effectType = TacticalTables.SpellTypes[tacticalBattleUnitHexSprite.SelectedSpell];
                }
                else
                {
                    TacticalBattleUnitHexSprite tacticalBattleUnitHexSprite = Selection.TacticalBattleUnitHexSprite;
                    effectType = TacticalTables.AbilityTypes[tacticalBattleUnitHexSprite.SelectedAbility];
                }

                int x;
                int y;
                switch (effectType)
                {
                    case BattleEffectType.Breath:
                        int count = Selection.RangedPath.Count;
                        int difference5 = TacticalArithmetic.Subtract(count, right: 1, procedure: "TRangedPathHS.Show");
                        Point3D? rangedPath = Selection.RangedPath[difference5];
                        int fRangedPathCount = Selection.RangedPath.Count;
                        int difference6 = TacticalArithmetic.Subtract(fRangedPathCount, right: 1, procedure: "TRangedPathHS.Show");
                        HexGeometry.PixelToHex(Selection.RangedPath[difference6].X, vertical: rangedPath.Y, out x, out y);
                        int markerHex = HexGeometry.DeltaHexToHexNumber(Selection.TacticalBattleUnitHexSprite.HexX, Selection.TacticalBattleUnitHexSprite.HexY, x, y);
                        if (TacticalTables.TryBreathMarker(markerHex))
                        {
                            for (int i = 0; i <= 11; i++)
                            {
                                int hexY2 = Selection.TacticalBattleUnitHexSprite.HexY;
                                int product = TacticalArithmetic.Multiply(markerHex, right: 12, procedure: "TRangedPathHS.Show");
                                int sum3 = TacticalArithmetic.Add(product, right: i, procedure: "TRangedPathHS.Show");
                                int difference7 = TacticalArithmetic.Subtract(sum3, right: 12, procedure: "TRangedPathHS.Show");
                                HexGeometry.CenterHexNumberToHex(Selection.TacticalBattleUnitHexSprite.HexX, hexY2, hexNumber: TacticalTables.BreathHexNumber[difference7], ref hexX, ref hexY);
                                HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                int sum4 = TacticalArithmetic.Add(pixelY, right: 2, procedure: "TRangedPathHS.Show");
                                int difference10 = TacticalArithmetic.Subtract(sum4, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                int difference8 = TacticalArithmetic.Subtract(pixelX, right: 8, procedure: "TRangedPathHS.Show");
                                int difference9 = TacticalArithmetic.Subtract(difference8, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                ImageDraw.Required(_targetImages, index: 0).ShowClipped(difference9, difference10, lockedSurface);
                            }
                        }

                        break;
                    case BattleEffectType.None:
                    case BattleEffectType.Arrow:
                    case BattleEffectType.Rock:
                    case BattleEffectType.Comet:
                    case BattleEffectType.Touch:
                    case BattleEffectType.CometBall:
                    case BattleEffectType.Effect:
                    case BattleEffectType.FBExplosion:
                    case BattleEffectType.ScreenNESW:
                    case BattleEffectType.ScreenNS:
                    case BattleEffectType.Ray:
                    case BattleEffectType.Chain:
                    case BattleEffectType.Swarm:
                    case BattleEffectType.ScreenSwarm:
                    case BattleEffectType.SFOverlay:
                    case BattleEffectType.DamLightning:
                    case BattleEffectType.DamFire:
                    case BattleEffectType.DamPoison:
                    case BattleEffectType.DamMagic:
                    case BattleEffectType.DamHoly:
                    case BattleEffectType.DamDeath:
                    case BattleEffectType.DamCold:
                    case BattleEffectType.SacredWrath:
                    case BattleEffectType.SWComet:
                    case BattleEffectType.Dispel:
                    case BattleEffectType.WallSmoke:
                    case BattleEffectType.Blood:
                    case BattleEffectType.AltArrow:
                    case BattleEffectType.Tremors:
                    case BattleEffectType.Geyser:
                    case BattleEffectType.GeyserWater:
                    case BattleEffectType.HailImpact:
                    case BattleEffectType.Cloud:
                    case BattleEffectType.CloudPuff:
                    case BattleEffectType.HitGround:
                    case BattleEffectType.HitWater:
                    case BattleEffectType.HighPrayer:
                    case BattleEffectType.PrayerGlow:
                    case BattleEffectType.Resurrect:
                    case BattleEffectType.FrostBeam:
                    case BattleEffectType.Frost:
                    case BattleEffectType.MindDecay:
                    case BattleEffectType.DecayLeg:
                    case BattleEffectType.ShockWave:
                    case BattleEffectType.DecayComet:
                    case BattleEffectType.SacFlame:
                    case BattleEffectType.Winds:
                    case BattleEffectType.SacFire:
                    case BattleEffectType.BreathDam:
                    default:
                        switch (Selection.TacticalBattleUnitHexSprite.SelectedAbility)
                        {
                            case 52:
                                // AoWTC.pas:4897,4904. AoWTCPCK.dpl index table at 0x00428296 routes 124 and 128 to the 0..18 arm (0x004282BD)
                                // and 104, 106, 116, 117, 120, 129, 130 to the 0..6 arm (0x004283A4).
                                switch (Selection.TacticalBattleUnitHexSprite.SelectedSpell)
                                {
                                    case 124:
                                    case 128:
                                        {
                                            for (int i = 0; i <= 18; i++)
                                            {
                                                int count2 = Selection.RangedPath.Count;
                                                int difference11 = TacticalArithmetic.Subtract(count2, right: 1, procedure: "TRangedPathHS.Show");
                                                Point3D? rangedPathY = Selection.RangedPath[difference11];
                                                int count3 = Selection.RangedPath.Count;
                                                int difference12 = TacticalArithmetic.Subtract(count3, right: 1, procedure: "TRangedPathHS.Show");
                                                HexGeometry.PixelToHex(Selection.RangedPath[difference12].X, vertical: rangedPathY.Y, out x, out y);
                                                HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref hexX, ref hexY);
                                                HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                                int sum5 = TacticalArithmetic.Add(pixelY, right: 2, procedure: "TRangedPathHS.Show");
                                                int difference15 = TacticalArithmetic.Subtract(sum5, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                                int difference13 = TacticalArithmetic.Subtract(pixelX, right: 8, procedure: "TRangedPathHS.Show");
                                                int difference14 = TacticalArithmetic.Subtract(difference13, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                                ImageDraw.Required(_targetImages, index: 0).ShowClipped(difference14, difference15, lockedSurface);
                                            }
                                        }

                                        break;
                                    case 104:
                                    case 106:
                                    case 116:
                                    case 117:
                                    case 120:
                                    case 129:
                                    case 130:
                                        {
                                            for (int i = 0; i <= 6; i++)
                                            {
                                                int count2 = Selection.RangedPath.Count;
                                                int difference16 = TacticalArithmetic.Subtract(count2, right: 1, procedure: "TRangedPathHS.Show");
                                                Point3D? rangedPathY = Selection.RangedPath[difference16];
                                                int count3 = Selection.RangedPath.Count;
                                                int difference17 = TacticalArithmetic.Subtract(count3, right: 1, procedure: "TRangedPathHS.Show");
                                                HexGeometry.PixelToHex(Selection.RangedPath[difference17].X, vertical: rangedPathY.Y, out x, out y);
                                                HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref hexX, ref hexY);
                                                HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                                int sum6 = TacticalArithmetic.Add(pixelY, right: 2, procedure: "TRangedPathHS.Show");
                                                int difference20 = TacticalArithmetic.Subtract(sum6, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                                int difference18 = TacticalArithmetic.Subtract(pixelX, right: 8, procedure: "TRangedPathHS.Show");
                                                int difference19 = TacticalArithmetic.Subtract(difference18, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                                ImageDraw.Required(_targetImages, index: 0).ShowClipped(difference19, difference20, lockedSurface);
                                            }
                                        }

                                        break;
                                    default:
                                        int count4 = Selection.RangedPath.Count;
                                        int difference21 = TacticalArithmetic.Subtract(count4, right: 1, procedure: "TRangedPathHS.Show");
                                        int difference22 = TacticalArithmetic.Subtract(Selection.RangedPath[difference21].Y, right: 20, procedure: "TRangedPathHS.Show");
                                        int difference23 = TacticalArithmetic.Subtract(difference22, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                        int vertical4 = difference23;
                                        int count5 = Selection.RangedPath.Count;
                                        int difference24 = TacticalArithmetic.Subtract(count5, right: 1, procedure: "TRangedPathHS.Show");
                                        int difference25 = TacticalArithmetic.Subtract(Selection.RangedPath[difference24].X, right: 21, procedure: "TRangedPathHS.Show");
                                        int difference26 = TacticalArithmetic.Subtract(difference25, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                        int horizontal4 = difference26;
                                        int frame4 = _frame + 3;
                                        ImageDraw.Required(_miscellaneousImages, index: frame4).ShowClipped(horizontal4, vertical4, lockedSurface);
                                        break;
                                }

                                break;
                            default:
                                int count6 = Selection.RangedPath.Count;
                                int difference27 = TacticalArithmetic.Subtract(count6, right: 1, procedure: "TRangedPathHS.Show");
                                int difference28 = TacticalArithmetic.Subtract(Selection.RangedPath[difference27].Y, right: 20, procedure: "TRangedPathHS.Show");
                                int difference29 = TacticalArithmetic.Subtract(difference28, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                int vertical6 = difference29;
                                int count7 = Selection.RangedPath.Count;
                                int difference30 = TacticalArithmetic.Subtract(count7, right: 1, procedure: "TRangedPathHS.Show");
                                int difference31 = TacticalArithmetic.Subtract(Selection.RangedPath[difference30].X, right: 21, procedure: "TRangedPathHS.Show");
                                int difference32 = TacticalArithmetic.Subtract(difference31, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                int horizontal6 = difference32;
                                int frame6 = _frame + 3;
                                ImageDraw.Required(_miscellaneousImages, index: frame6).ShowClipped(horizontal6, vertical6, lockedSurface);
                                break;
                        }

                        break;
                }

                int difference33 = TacticalArithmetic.Subtract(Selection.RangedPath.Count, right: 1, procedure: "TRangedPathHS.Show");
                for (int i = 0, last = difference33; i <= last; i++)
                {
                    Point3D? rangedPathY = Selection.RangedPath[i];
                    Point3D? rangedPathX = Selection.RangedPath[i];
                    int difference35 = TacticalArithmetic.Subtract(rangedPathY.Y, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int difference34 = TacticalArithmetic.Subtract(rangedPathX.X, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    ImageDraw.Required(_miscellaneousImages, index: 2).Show(difference34, difference35, lockedSurface);
                }

                int difference36 = TacticalArithmetic.Subtract(Selection.RangedPath.Count, right: 1, procedure: "TRangedPathHS.Show");
                for (int i = 0, last = difference36; i <= last; i++)
                {
                    Point3D? rangedPathY = Selection.RangedPath[i];
                    Point3D? rangedPathZ = Selection.RangedPath[i];
                    Point3D? rangedPathX = Selection.RangedPath[i];
                    int difference38 = TacticalArithmetic.Subtract(rangedPathY.Y, right: rangedPathZ.Z, procedure: "TRangedPathHS.Show");
                    int difference39 = TacticalArithmetic.Subtract(difference38, right: 8, procedure: "TRangedPathHS.Show");
                    int difference40 = TacticalArithmetic.Subtract(difference39, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int difference37 = TacticalArithmetic.Subtract(rangedPathX.X, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    ImageDraw.Required(_miscellaneousImages, index: 0).Show(difference37, difference40, lockedSurface);
                }

                int difference41 = TacticalArithmetic.Subtract(Selection.Obstacles.Count, right: 1, procedure: "TRangedPathHS.Show");
                for (int i = 0, last = difference41; i <= last; i++)
                {
                    RangedObstacle? obstacle = Selection.Obstacles[i];
                    Point3D? rangedPath = Selection.RangedPath[obstacle.PathIndex];
                    RangedObstacle? obstacle2 = Selection.Obstacles[i];
                    HexGeometry.PixelToHex(Selection.RangedPath[obstacle2.PathIndex].X, vertical: rangedPath.Y, out hexX, out hexY);
                    HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                    int sum8 = TacticalArithmetic.Add(pixelY, right: 5, procedure: "TRangedPathHS.Show");
                    int difference43 = TacticalArithmetic.Subtract(sum8, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int sum7 = TacticalArithmetic.Add(pixelX, right: 5, procedure: "TRangedPathHS.Show");
                    int difference42 = TacticalArithmetic.Subtract(sum7, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    ImageDraw.Required(_miscellaneousImages, index: 1).Show(difference42, difference43, lockedSurface);
                    GetEngine().CombatFont.Color = Color.Black;
                    RangedObstacle? obstacle3 = Selection.Obstacles[i];
                    int sum10 = TacticalArithmetic.Add(pixelY, right: 12, procedure: "TRangedPathHS.Show");
                    int difference45 = TacticalArithmetic.Subtract(sum10, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int sum9 = TacticalArithmetic.Add(pixelX, right: 16, procedure: "TRangedPathHS.Show");
                    int difference44 = TacticalArithmetic.Subtract(sum9, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    GetEngine().CombatFont.SetTextCentered(difference44, difference45, text: obstacle3.Chance.ToString(CultureInfo.InvariantCulture), lockedSurface);
                }
            }
        }
    }

    // AoWTC.pas:4852
    public override void Activate()
    {
        base.Activate();
        _miscellaneousImages = GamePack.Current.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TCombat\\Misc.ILB");
        _targetImages = GamePack.Current.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TargHex.ILB");
    }

    // AoWTC.pas:4839
    public override void Deactivate()
    {
        GamePack.Current.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TCombat\\Misc.ILB");
        GamePack.Current.ImageLibraryManager.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TargHex.ILB");
        base.Deactivate();
    }
}

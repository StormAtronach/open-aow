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
                int ringHexCount = 6;
                int firstHexNumber = 1;
                for (int i = 0, last = Range - 2; i <= last; i++)
                {
                    TacticalArithmetic.AddTo(ref firstHexNumber, amount: ringHexCount, procedure: "TRangedPathHS.Show");
                    TacticalArithmetic.AddTo(ref ringHexCount, amount: 6, procedure: "TRangedPathHS.Show");
                }

                int nextRingStart = TacticalArithmetic.Add(firstHexNumber, right: ringHexCount, procedure: "TRangedPathHS.Show");
                int ringEnd = nextRingStart;
                int lastHexNumber = TacticalArithmetic.Subtract(ringEnd, right: 1, procedure: "TRangedPathHS.Show");
                for (int hexNumber = firstHexNumber; hexNumber <= lastHexNumber; hexNumber++)
                {
                    int unitHexY = Selection.TacticalBattleUnitHexSprite.HexY;
                    HexGeometry.CenterHexNumberToHex(Selection.TacticalBattleUnitHexSprite.HexX, unitHexY, hexNumber: hexNumber, ref hexX, ref hexY);
                    HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                    int surfaceY = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int imageY = TacticalArithmetic.Add(surfaceY, right: 2, procedure: "TRangedPathHS.Show");
                    int surfaceX = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    int imageX = TacticalArithmetic.Subtract(surfaceX, right: 8, procedure: "TRangedPathHS.Show");
                    ImageDraw.Required(_targetImages, index: 2).Show(imageX, imageY, lockedSurface);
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

                int targetHexX;
                int targetHexY;
                switch (effectType)
                {
                    case BattleEffectType.Breath:
                        int breathPointCountForY = Selection.RangedPath.Count;
                        int breathPointIndexForY = TacticalArithmetic.Subtract(breathPointCountForY, right: 1, procedure: "TRangedPathHS.Show");
                        Point3D? breathPointForY = Selection.RangedPath[breathPointIndexForY];
                        int breathPointCountForX = Selection.RangedPath.Count;
                        int breathPointIndexForX = TacticalArithmetic.Subtract(breathPointCountForX, right: 1, procedure: "TRangedPathHS.Show");
                        HexGeometry.PixelToHex(Selection.RangedPath[breathPointIndexForX].X, vertical: breathPointForY.Y, out targetHexX, out targetHexY);
                        int markerHex = HexGeometry.DeltaHexToHexNumber(Selection.TacticalBattleUnitHexSprite.HexX, Selection.TacticalBattleUnitHexSprite.HexY, targetHexX, targetHexY);
                        if (TacticalTables.TryBreathMarker(markerHex))
                        {
                            for (int column = 0; column <= 11; column++)
                            {
                                int unitHexY = Selection.TacticalBattleUnitHexSprite.HexY;
                                int rowEnd = TacticalArithmetic.Multiply(markerHex, right: 12, procedure: "TRangedPathHS.Show");
                                int shiftedIndex = TacticalArithmetic.Add(rowEnd, right: column, procedure: "TRangedPathHS.Show");
                                int breathIndex = TacticalArithmetic.Subtract(shiftedIndex, right: 12, procedure: "TRangedPathHS.Show");
                                HexGeometry.CenterHexNumberToHex(Selection.TacticalBattleUnitHexSprite.HexX, unitHexY, hexNumber: TacticalTables.BreathHexNumber[breathIndex], ref hexX, ref hexY);
                                HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                int loweredY = TacticalArithmetic.Add(pixelY, right: 2, procedure: "TRangedPathHS.Show");
                                int imageY = TacticalArithmetic.Subtract(loweredY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                int shiftedX = TacticalArithmetic.Subtract(pixelX, right: 8, procedure: "TRangedPathHS.Show");
                                int imageX = TacticalArithmetic.Subtract(shiftedX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                ImageDraw.Required(_targetImages, index: 0).ShowClipped(imageX, imageY, lockedSurface);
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
                                            for (int hexNumber = 0; hexNumber <= 18; hexNumber++)
                                            {
                                                int pointCountForY = Selection.RangedPath.Count;
                                                int lastIndexForY = TacticalArithmetic.Subtract(pointCountForY, right: 1, procedure: "TRangedPathHS.Show");
                                                Point3D? pointForY = Selection.RangedPath[lastIndexForY];
                                                int pointCountForX = Selection.RangedPath.Count;
                                                int lastIndexForX = TacticalArithmetic.Subtract(pointCountForX, right: 1, procedure: "TRangedPathHS.Show");
                                                HexGeometry.PixelToHex(Selection.RangedPath[lastIndexForX].X, vertical: pointForY.Y, out targetHexX, out targetHexY);
                                                HexGeometry.CenterHexNumberToHex(targetHexX, targetHexY, hexNumber: hexNumber, ref hexX, ref hexY);
                                                HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                                int loweredY = TacticalArithmetic.Add(pixelY, right: 2, procedure: "TRangedPathHS.Show");
                                                int imageY = TacticalArithmetic.Subtract(loweredY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                                int shiftedX = TacticalArithmetic.Subtract(pixelX, right: 8, procedure: "TRangedPathHS.Show");
                                                int imageX = TacticalArithmetic.Subtract(shiftedX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                                ImageDraw.Required(_targetImages, index: 0).ShowClipped(imageX, imageY, lockedSurface);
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
                                            for (int hexNumber = 0; hexNumber <= 6; hexNumber++)
                                            {
                                                int pointCountForY = Selection.RangedPath.Count;
                                                int lastIndexForY = TacticalArithmetic.Subtract(pointCountForY, right: 1, procedure: "TRangedPathHS.Show");
                                                Point3D? pointForY = Selection.RangedPath[lastIndexForY];
                                                int pointCountForX = Selection.RangedPath.Count;
                                                int lastIndexForX = TacticalArithmetic.Subtract(pointCountForX, right: 1, procedure: "TRangedPathHS.Show");
                                                HexGeometry.PixelToHex(Selection.RangedPath[lastIndexForX].X, vertical: pointForY.Y, out targetHexX, out targetHexY);
                                                HexGeometry.CenterHexNumberToHex(targetHexX, targetHexY, hexNumber: hexNumber, ref hexX, ref hexY);
                                                HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                                                int loweredY = TacticalArithmetic.Add(pixelY, right: 2, procedure: "TRangedPathHS.Show");
                                                int imageY = TacticalArithmetic.Subtract(loweredY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                                int shiftedX = TacticalArithmetic.Subtract(pixelX, right: 8, procedure: "TRangedPathHS.Show");
                                                int imageX = TacticalArithmetic.Subtract(shiftedX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                                ImageDraw.Required(_targetImages, index: 0).ShowClipped(imageX, imageY, lockedSurface);
                                            }
                                        }

                                        break;
                                    default:
                                        int spellPointCountForY = Selection.RangedPath.Count;
                                        int spellPointIndexForY = TacticalArithmetic.Subtract(spellPointCountForY, right: 1, procedure: "TRangedPathHS.Show");
                                        int raisedSpellY = TacticalArithmetic.Subtract(Selection.RangedPath[spellPointIndexForY].Y, right: 20, procedure: "TRangedPathHS.Show");
                                        int surfaceSpellY = TacticalArithmetic.Subtract(raisedSpellY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                        int spellMarkerY = surfaceSpellY;
                                        int spellPointCountForX = Selection.RangedPath.Count;
                                        int spellPointIndexForX = TacticalArithmetic.Subtract(spellPointCountForX, right: 1, procedure: "TRangedPathHS.Show");
                                        int shiftedSpellX = TacticalArithmetic.Subtract(Selection.RangedPath[spellPointIndexForX].X, right: 21, procedure: "TRangedPathHS.Show");
                                        int surfaceSpellX = TacticalArithmetic.Subtract(shiftedSpellX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                        int spellMarkerX = surfaceSpellX;
                                        int spellMarkerFrame = _frame + 3;
                                        ImageDraw.Required(_miscellaneousImages, index: spellMarkerFrame).ShowClipped(spellMarkerX, spellMarkerY, lockedSurface);
                                        break;
                                }

                                break;
                            default:
                                int abilityPointCountForY = Selection.RangedPath.Count;
                                int abilityPointIndexForY = TacticalArithmetic.Subtract(abilityPointCountForY, right: 1, procedure: "TRangedPathHS.Show");
                                int raisedAbilityY = TacticalArithmetic.Subtract(Selection.RangedPath[abilityPointIndexForY].Y, right: 20, procedure: "TRangedPathHS.Show");
                                int surfaceAbilityY = TacticalArithmetic.Subtract(raisedAbilityY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                                int abilityMarkerY = surfaceAbilityY;
                                int abilityPointCountForX = Selection.RangedPath.Count;
                                int abilityPointIndexForX = TacticalArithmetic.Subtract(abilityPointCountForX, right: 1, procedure: "TRangedPathHS.Show");
                                int shiftedAbilityX = TacticalArithmetic.Subtract(Selection.RangedPath[abilityPointIndexForX].X, right: 21, procedure: "TRangedPathHS.Show");
                                int surfaceAbilityX = TacticalArithmetic.Subtract(shiftedAbilityX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                                int abilityMarkerX = surfaceAbilityX;
                                int abilityMarkerFrame = _frame + 3;
                                ImageDraw.Required(_miscellaneousImages, index: abilityMarkerFrame).ShowClipped(abilityMarkerX, abilityMarkerY, lockedSurface);
                                break;
                        }

                        break;
                }

                int lastShadowIndex = TacticalArithmetic.Subtract(Selection.RangedPath.Count, right: 1, procedure: "TRangedPathHS.Show");
                for (int i = 0, last = lastShadowIndex; i <= last; i++)
                {
                    Point3D? pointForY = Selection.RangedPath[i];
                    Point3D? pointForX = Selection.RangedPath[i];
                    int imageY = TacticalArithmetic.Subtract(pointForY.Y, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int imageX = TacticalArithmetic.Subtract(pointForX.X, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    ImageDraw.Required(_miscellaneousImages, index: 2).Show(imageX, imageY, lockedSurface);
                }

                int lastPathIndex = TacticalArithmetic.Subtract(Selection.RangedPath.Count, right: 1, procedure: "TRangedPathHS.Show");
                for (int i = 0, last = lastPathIndex; i <= last; i++)
                {
                    Point3D? pointForY = Selection.RangedPath[i];
                    Point3D? pointForZ = Selection.RangedPath[i];
                    Point3D? pointForX = Selection.RangedPath[i];
                    int raisedY = TacticalArithmetic.Subtract(pointForY.Y, right: pointForZ.Z, procedure: "TRangedPathHS.Show");
                    int centeredY = TacticalArithmetic.Subtract(raisedY, right: 8, procedure: "TRangedPathHS.Show");
                    int imageY = TacticalArithmetic.Subtract(centeredY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int imageX = TacticalArithmetic.Subtract(pointForX.X, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    ImageDraw.Required(_miscellaneousImages, index: 0).Show(imageX, imageY, lockedSurface);
                }

                int lastObstacleIndex = TacticalArithmetic.Subtract(Selection.Obstacles.Count, right: 1, procedure: "TRangedPathHS.Show");
                for (int i = 0, last = lastObstacleIndex; i <= last; i++)
                {
                    // The list holds one entry for each obstacle on the path.
                    RangedObstacle obstacleForY = Selection.Obstacles[i]!;
                    Point3D? pointForY = Selection.RangedPath[obstacleForY.PathIndex];
                    RangedObstacle obstacleForX = Selection.Obstacles[i]!;
                    HexGeometry.PixelToHex(Selection.RangedPath[obstacleForX.PathIndex].X, vertical: pointForY.Y, out hexX, out hexY);
                    HexGeometry.HexToPixel(hexX, hexY, out pixelX, out pixelY);
                    int loweredY = TacticalArithmetic.Add(pixelY, right: 5, procedure: "TRangedPathHS.Show");
                    int imageY = TacticalArithmetic.Subtract(loweredY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int shiftedX = TacticalArithmetic.Add(pixelX, right: 5, procedure: "TRangedPathHS.Show");
                    int imageX = TacticalArithmetic.Subtract(shiftedX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    ImageDraw.Required(_miscellaneousImages, index: 1).Show(imageX, imageY, lockedSurface);
                    GetEngine().CombatFont.Color = Color.Black;
                    RangedObstacle obstacleForText = Selection.Obstacles[i]!;
                    int chanceMapY = TacticalArithmetic.Add(pixelY, right: 12, procedure: "TRangedPathHS.Show");
                    int chanceY = TacticalArithmetic.Subtract(chanceMapY, right: pixelYSurface, procedure: "TRangedPathHS.Show");
                    int chanceMapX = TacticalArithmetic.Add(pixelX, right: 16, procedure: "TRangedPathHS.Show");
                    int chanceX = TacticalArithmetic.Subtract(chanceMapX, right: pixelXSurface, procedure: "TRangedPathHS.Show");
                    GetEngine().CombatFont.SetTextCentered(chanceX, chanceY, text: obstacleForText.Chance.ToString(CultureInfo.InvariantCulture), lockedSurface);
                }
            }
        }
    }

    // AoWTC.pas:4852
    public override void Activate()
    {
        base.Activate();
        GameEngine engine = GetEngine();
        _miscellaneousImages = engine.GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TCombat\\Misc.ILB");
        _targetImages = engine.GamePack.ImageLibraryManager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TargHex.ILB");
    }

    // AoWTC.pas:4839
    public override void Deactivate()
    {
        // A sprite that never reached an engine has no images to release.
        ImageLibraryManager? manager = FindEngine()?.GamePack.ImageLibraryManager;
        manager?.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TCombat\\Misc.ILB");
        manager?.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "TargHex.ILB");
        base.Deactivate();
    }
}

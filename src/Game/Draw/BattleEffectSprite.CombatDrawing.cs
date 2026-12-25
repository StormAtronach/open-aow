#nullable disable warnings
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Draw;

public sealed partial class BattleEffectSprite
{
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        LockedSurface lockedSurfaceValue = lockedSurface;
        ImageSequence? sequence;
        void SelectSequence(int number)
        {
            GameEngine gameEngine = GetEngine();
            sequence = AbilityIndex == AbilityId.SpellCasting
                ? gameEngine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastImages.ImageSequences[number]
                : gameEngine.GamePack.AbilityControl[AbilityIndex].ImageSequences.ImageSequences[number];
        }

        int index;
        ImageSequence? firstSequence;
        void SelectFrame()
        {
            if (sequence is not null)
            {
                index = sequence.GetUnloopedFrameIndex(Frame);
            }

            firstSequence = sequence;
        }

        void SelectDamageSequence()
        {
            int n = EffectType switch
            {
                BattleEffectType.DamLightning => 40,
                BattleEffectType.DamFire => 41,
                BattleEffectType.DamPoison => 42,
                BattleEffectType.DamMagic => 43,
                BattleEffectType.DamHoly => 44,
                BattleEffectType.DamDeath => 45,
                BattleEffectType.None or BattleEffectType.Arrow or BattleEffectType.Rock or BattleEffectType.Comet or BattleEffectType.Touch or BattleEffectType.Breath or BattleEffectType.CometBall or BattleEffectType.Effect or BattleEffectType.FBExplosion or BattleEffectType.ScreenNESW or BattleEffectType.ScreenNS or BattleEffectType.Ray or BattleEffectType.Chain or BattleEffectType.Swarm or BattleEffectType.ScreenSwarm or BattleEffectType.SFOverlay or BattleEffectType.DamCold or BattleEffectType.SacredWrath or BattleEffectType.SWComet or BattleEffectType.Dispel or BattleEffectType.WallSmoke or BattleEffectType.Blood or BattleEffectType.AltArrow or BattleEffectType.Tremors or BattleEffectType.Geyser or BattleEffectType.GeyserWater or BattleEffectType.HailImpact or BattleEffectType.Cloud or BattleEffectType.CloudPuff or BattleEffectType.HitGround or BattleEffectType.HitWater or BattleEffectType.HighPrayer or BattleEffectType.PrayerGlow or BattleEffectType.Resurrect or BattleEffectType.FrostBeam or BattleEffectType.Frost or BattleEffectType.MindDecay or BattleEffectType.DecayLeg or BattleEffectType.ShockWave or BattleEffectType.DecayComet or BattleEffectType.SacFlame or BattleEffectType.Winds or BattleEffectType.SacFire or BattleEffectType.BreathDam or _ => 46,
            };
            sequence = GetEngine().GamePack.ImageSequences.ImageSequences[n];
        }

        void ShowMovingLoop()
        {
            GameEngine gameEngine = GetEngine();
            while (sequence is not null)
            {
                index = sequence.GetFrameIndex(gameEngine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                {
                    Point3D? pathY = Path[Frame];
                    Point3D? pathZ = Path[Frame];
                    Point3D? pathX = Path[Frame];
                    int difference2 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "Show.ShowMovingLoop");
                    int difference3 = TacticalArithmetic.Subtract(difference2, right: pixelYSurface, procedure: "Show.ShowMovingLoop");
                    int sum2 = TacticalArithmetic.Add(difference3, right: sequence.OffsetY, procedure: "Show.ShowMovingLoop");
                    int difference = TacticalArithmetic.Subtract(pathX.X, right: pixelXSurface, procedure: "Show.ShowMovingLoop");
                    int sum = TacticalArithmetic.Add(difference, right: sequence.OffsetX, procedure: "Show.ShowMovingLoop");
                    drawnImage.ShowClipped(sum, sum2, lockedSurface: lockedSurfaceValue);
                }

                sequence = sequence.Next;
            }
        }

        void ShowSecondaryFrame()
        {
            while (sequence is not null)
            {
                index = sequence.GetUnloopedFrameIndex(Variant);
                if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                {
                    Point3D? pathY = Path[Frame];
                    Point3D? pathZ = Path[Frame];
                    Point3D? pathX = Path[Frame];
                    int difference5 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "Show.ShowSecondaryFrame");
                    int difference6 = TacticalArithmetic.Subtract(difference5, right: pixelYSurface, procedure: "Show.ShowSecondaryFrame");
                    int sum4 = TacticalArithmetic.Add(difference6, right: sequence.OffsetY, procedure: "Show.ShowSecondaryFrame");
                    int difference4 = TacticalArithmetic.Subtract(pathX.X, right: pixelXSurface, procedure: "Show.ShowSecondaryFrame");
                    int sum3 = TacticalArithmetic.Add(difference4, right: sequence.OffsetX, procedure: "Show.ShowSecondaryFrame");
                    drawnImage.ShowClipped(sum3, sum4, lockedSurface: lockedSurfaceValue);
                }

                sequence = sequence.Next;
            }
        }

        void ShowTrail()
        {
            if (sequence is not null)
            {
                int difference25 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "Show.ShowTrail");
                int lastFrame = difference25;
                for (int n = 0; n <= lastFrame; n++)
                {
                    int half = n / 2;
                    int difference26 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                    int sum18 = TacticalArithmetic.Add(difference26, right: half, procedure: "Show.ShowTrail");
                    int sum19 = TacticalArithmetic.Add(sum18, right: 5, procedure: "Show.ShowTrail");
                    bool condition = sum19 > -1;
                    if (condition)
                    {
                        int count = Path.Count;
                        int difference27 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                        int sum20 = TacticalArithmetic.Add(difference27, right: half, procedure: "Show.ShowTrail");
                        int sum21 = TacticalArithmetic.Add(sum20, right: 5, procedure: "Show.ShowTrail");
                        condition = sum21 < count;
                    }

                    if (condition)
                    {
                        int difference28 = TacticalArithmetic.Subtract(lastFrame, right: n, procedure: "Show.ShowTrail");
                        index = sequence.GetUnloopedFrameIndex(difference28);
                        if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                        {
                            int count = Path.Count;
                            int difference30 = TacticalArithmetic.Subtract(count, right: 1, procedure: "Show.ShowTrail");
                            int difference29 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                            int sum22 = TacticalArithmetic.Add(difference29, right: half, procedure: "Show.ShowTrail");
                            int sum23 = TacticalArithmetic.Add(sum22, right: 5, procedure: "Show.ShowTrail");
                            int product6 = TacticalArithmetic.Multiply(half, right: 2, procedure: "Show.ShowTrail");
                            if (sum23 == difference30 || product6 == n)
                            {
                                int difference33 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum27 = TacticalArithmetic.Add(difference33, right: half, procedure: "Show.ShowTrail");
                                int sum28 = TacticalArithmetic.Add(sum27, right: 5, procedure: "Show.ShowTrail");
                                int difference34 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum29 = TacticalArithmetic.Add(difference34, right: half, procedure: "Show.ShowTrail");
                                int sum30 = TacticalArithmetic.Add(sum29, right: 5, procedure: "Show.ShowTrail");
                                int difference35 = TacticalArithmetic.Subtract(Path[sum28].Y, right: Path[sum30].Z, procedure: "Show.ShowTrail");
                                int difference36 = TacticalArithmetic.Subtract(difference35, right: pixelYSurface, procedure: "Show.ShowTrail");
                                int sum31 = TacticalArithmetic.Add(difference36, right: sequence.OffsetY, procedure: "Show.ShowTrail");
                                int difference31 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum24 = TacticalArithmetic.Add(difference31, right: half, procedure: "Show.ShowTrail");
                                int sum25 = TacticalArithmetic.Add(sum24, right: 5, procedure: "Show.ShowTrail");
                                int difference32 = TacticalArithmetic.Subtract(Path[sum25].X, right: pixelXSurface, procedure: "Show.ShowTrail");
                                int sum26 = TacticalArithmetic.Add(difference32, right: sequence.OffsetX, procedure: "Show.ShowTrail");
                                drawnImage.ShowClipped(sum26, sum31, lockedSurface: lockedSurfaceValue);
                            }
                            else
                            {
                                int difference40 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum38 = TacticalArithmetic.Add(difference40, right: half, procedure: "Show.ShowTrail");
                                int sum39 = TacticalArithmetic.Add(sum38, right: 5, procedure: "Show.ShowTrail");
                                int difference41 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum40 = TacticalArithmetic.Add(difference41, right: half, procedure: "Show.ShowTrail");
                                int sum41 = TacticalArithmetic.Add(sum40, right: 5, procedure: "Show.ShowTrail");
                                int difference42 = TacticalArithmetic.Subtract(Path[sum39].Y, right: Path[sum41].Z, procedure: "Show.ShowTrail");
                                int difference43 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum42 = TacticalArithmetic.Add(difference43, right: half, procedure: "Show.ShowTrail");
                                int sum43 = TacticalArithmetic.Add(sum42, right: 6, procedure: "Show.ShowTrail");
                                int sum44 = TacticalArithmetic.Add(difference42, right: Path[sum43].Y, procedure: "Show.ShowTrail");
                                int difference44 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum45 = TacticalArithmetic.Add(difference44, right: half, procedure: "Show.ShowTrail");
                                int sum46 = TacticalArithmetic.Add(sum45, right: 6, procedure: "Show.ShowTrail");
                                int difference45 = TacticalArithmetic.Subtract(sum44, right: Path[sum46].Z, procedure: "Show.ShowTrail");
                                int difference46 = TacticalArithmetic.Subtract(difference45 / 2, right: pixelYSurface, procedure: "Show.ShowTrail");
                                int sum47 = TacticalArithmetic.Add(difference46, right: sequence.OffsetY, procedure: "Show.ShowTrail");
                                int difference37 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum32 = TacticalArithmetic.Add(difference37, right: half, procedure: "Show.ShowTrail");
                                int sum33 = TacticalArithmetic.Add(sum32, right: 5, procedure: "Show.ShowTrail");
                                int difference38 = TacticalArithmetic.Subtract(Frame, right: 9, procedure: "Show.ShowTrail");
                                int sum34 = TacticalArithmetic.Add(difference38, right: half, procedure: "Show.ShowTrail");
                                int sum35 = TacticalArithmetic.Add(sum34, right: 6, procedure: "Show.ShowTrail");
                                int sum36 = TacticalArithmetic.Add(Path[sum33].X, right: Path[sum35].X, procedure: "Show.ShowTrail");
                                int difference39 = TacticalArithmetic.Subtract(sum36 / 2, right: pixelXSurface, procedure: "Show.ShowTrail");
                                int sum37 = TacticalArithmetic.Add(difference39, right: sequence.OffsetX, procedure: "Show.ShowTrail");
                                drawnImage.ShowClipped(sum37, sum47, lockedSurface: lockedSurfaceValue);
                            }
                        }
                    }
                }
            }
        }

        void ShowRay()
        {
            if (sequence is not null)
            {
                for (int n = 0, last = Frame; n <= last; n++)
                {
                    index = sequence.GetUnloopedFrameIndex(0);
                    if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                    {
                        Point3D? pathY = Path[n];
                        Point3D? pathZ = Path[n];
                        Point3D? pathX = Path[n];
                        int difference8 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "Show.ShowRay");
                        int difference9 = TacticalArithmetic.Subtract(difference8, right: pixelYSurface, procedure: "Show.ShowRay");
                        int sum6 = TacticalArithmetic.Add(difference9, right: sequence.OffsetY, procedure: "Show.ShowRay");
                        int difference7 = TacticalArithmetic.Subtract(pathX.X, right: pixelXSurface, procedure: "Show.ShowRay");
                        int sum5 = TacticalArithmetic.Add(difference7, right: sequence.OffsetX, procedure: "Show.ShowRay");
                        drawnImage.ShowClipped(sum5, sum6, lockedSurface: lockedSurfaceValue);
                    }
                }
            }
        }

        void ShowFrostBeam()
        {
            switch (Frame)
            {
                case >= 0 and <= 1_999:
                    SelectSequence(0);
                    break;
                default:
                    SelectSequence(1);
                    break;
            }

            if (sequence is not null)
            {
                int n = 0;
                while (n <= Frame && n < Path.Count)
                {
                    int alpha;
                    switch (Frame)
                    {
                        case >= 0 and <= 1_999:
                            alpha = 25;
                            // { Original uses the object address as the animation phase. }
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            index = sequence.GetUnloopedFrameIndex(FrameFixtureInputs.PhaseModulo(this, divisor: totalSequenceFrames));
                            break;
                        case >= 2_000 and <= 2_998:
                            int difference18 = TacticalArithmetic.Subtract(Frame, right: 2_000, procedure: "Show.ShowFrostBeam");
                            if (n <= difference18)
                            {
                                int count = Path.Count;
                                int difference20 = TacticalArithmetic.Subtract(count, right: 1, procedure: "Show.ShowFrostBeam");
                                int difference19 = TacticalArithmetic.Subtract(Frame, right: 2_000, procedure: "Show.ShowFrostBeam");
                                int product5 = TacticalArithmetic.Multiply(difference19, right: 75, procedure: "Show.ShowFrostBeam");
                                int sum15 = TacticalArithmetic.Add(product5 / difference20, right: 25, procedure: "Show.ShowFrostBeam");
                                alpha = sum15;
                                index = sequence.GetUnloopedFrameIndex(0);
                            }
                            else
                            {
                                int difference21 = TacticalArithmetic.Subtract(Frame, right: 1_999, procedure: "Show.ShowFrostBeam");
                                if (n == difference21)
                                {
                                    SelectSequence(0);
                                }

                                alpha = 25;
                                int sequenceTotalSequenceFrames = sequence.TotalSequenceFrames;
                                index = sequence.GetUnloopedFrameIndex(FrameFixtureInputs.PhaseModulo(this, divisor: sequenceTotalSequenceFrames));
                            }

                            break;
                        default:
                            alpha = 100;
                            index = sequence.GetUnloopedFrameIndex(0);
                            break;
                    }

                    // { Stop at the path end in the loop condition. }
                    if (index != -1)
                    {
                        Point3D? pathY = Path[n];
                        Point3D? pathZ = Path[n];
                        Point3D? pathX = Path[n];
                        int difference23 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "Show.ShowFrostBeam");
                        int difference24 = TacticalArithmetic.Subtract(difference23, right: pixelYSurface, procedure: "Show.ShowFrostBeam");
                        int sum17 = TacticalArithmetic.Add(difference24, right: sequence.OffsetY, procedure: "Show.ShowFrostBeam");
                        int difference22 = TacticalArithmetic.Subtract(pathX.X, right: pixelXSurface, procedure: "Show.ShowFrostBeam");
                        int sum16 = TacticalArithmetic.Add(difference22, right: sequence.OffsetX, procedure: "Show.ShowFrostBeam");
                        ImageDraw.Required(sequence.ImageLibrary, index: index).ShowBlended(sum16, sum17, lockedSurface: lockedSurfaceValue, table: GraphicsState.IntensityBlendTable.LookupTables[alpha]);
                    }

                    TacticalArithmetic.AddTo(ref n, amount: 1, procedure: "Show.ShowFrostBeam");
                }
            }
        }

        void ShowAtStart()
        {
            while (sequence is not null)
            {
                index = sequence.GetUnloopedFrameIndex(Frame);
                if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                {
                    Point3D? pathY = Path[0];
                    Point3D? pathX = Path[0];
                    int difference11 = TacticalArithmetic.Subtract(pathY.Y, right: pixelYSurface, procedure: "Show.ShowAtStart");
                    int sum8 = TacticalArithmetic.Add(difference11, right: sequence.OffsetY, procedure: "Show.ShowAtStart");
                    int difference10 = TacticalArithmetic.Subtract(pathX.X, right: pixelXSurface, procedure: "Show.ShowAtStart");
                    int sum7 = TacticalArithmetic.Add(difference10, right: sequence.OffsetX, procedure: "Show.ShowAtStart");
                    drawnImage.ShowClipped(sum7, sum8, lockedSurface: lockedSurfaceValue);
                }

                sequence = sequence.Next;
            }
        }

        void ShowAtStartLooped()
        {
            GameEngine gameEngine = GetEngine();
            while (sequence is not null)
            {
                index = sequence.GetFrameIndex(gameEngine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                {
                    Point3D? pathY = Path[0];
                    Point3D? pathX = Path[0];
                    int difference13 = TacticalArithmetic.Subtract(pathY.Y, right: pixelYSurface, procedure: "Show.ShowAtStartLooped");
                    int sum10 = TacticalArithmetic.Add(difference13, right: sequence.OffsetY, procedure: "Show.ShowAtStartLooped");
                    int difference12 = TacticalArithmetic.Subtract(pathX.X, right: pixelXSurface, procedure: "Show.ShowAtStartLooped");
                    int sum9 = TacticalArithmetic.Add(difference12, right: sequence.OffsetX, procedure: "Show.ShowAtStartLooped");
                    drawnImage.ShowClipped(sum9, sum10, lockedSurface: lockedSurfaceValue);
                }

                sequence = sequence.Next;
            }
        }

        void ShowScreen()
        {
            while (sequence is not null)
            {
                if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                {
                    LibraryImage? imageLibraryHeight = sequence.ImageLibrary[index];
                    Point3D? pathY = Path[0];
                    LibraryImage? imageLibrary = sequence.ImageLibrary[index];
                    LibraryImage? imageLibraryWidth = sequence.ImageLibrary[index];
                    Point3D? pathX = Path[0];
                    LibraryImage? imageLibrary2 = sequence.ImageLibrary[index];
                    int sum12 = TacticalArithmetic.Add(imageLibraryHeight.Height, right: lockedSurfaceValue.Height, procedure: "Show.ShowScreen");
                    int product2 = TacticalArithmetic.Multiply(sum12, right: pathY.Y, procedure: "Show.ShowScreen");
                    int difference15 = TacticalArithmetic.Subtract(product2 / 100, right: imageLibrary.Height, procedure: "Show.ShowScreen");
                    int sum11 = TacticalArithmetic.Add(imageLibraryWidth.Width, right: lockedSurfaceValue.Width, procedure: "Show.ShowScreen");
                    int product = TacticalArithmetic.Multiply(sum11, right: pathX.X, procedure: "Show.ShowScreen");
                    int difference14 = TacticalArithmetic.Subtract(product / 100, right: imageLibrary2.Width, procedure: "Show.ShowScreen");
                    drawnImage.ShowClipped(difference14, difference15, lockedSurface: lockedSurfaceValue);
                }

                sequence = sequence.Next;
            }
        }

        void ShowScreenSwarm()
        {
            int difference47 = TacticalArithmetic.Subtract(100, right: Path[Frame].Z, procedure: "Show.ShowScreenSwarm");
            int product7 = TacticalArithmetic.Multiply(Frame % 10, right: 2, procedure: "Show.ShowScreenSwarm");
            int sum48 = TacticalArithmetic.Add(product7, right: FrameFixtureInputs.Address(this), procedure: "Show.ShowScreenSwarm");
            int difference48 = TacticalArithmetic.Subtract(difference47 / 2, right: sum48 % 20, procedure: "Show.ShowScreenSwarm");
            int alpha = difference48;
            if (alpha < 0)
            {
                alpha = 0;
            }

            GameEngine gameEngine = GetEngine();
            while (sequence is not null)
            {
                index = sequence.GetFrameIndex(gameEngine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                {
                    Point3D? pathX = Path[0];
                    Point3D? pathZ = Path[Frame];
                    Point3D? path = Path[0];
                    Point3D? path2 = Path[Frame];
                    Point3D? pathY = Path[0];
                    Point3D? path3 = Path[Frame];
                    Point3D? path4 = Path[Frame];
                    int difference51 = TacticalArithmetic.Subtract(pathY.Y, right: pixelYSurface, procedure: "Show.ShowScreenSwarm");
                    int sum53 = TacticalArithmetic.Add(difference51, right: 100, procedure: "Show.ShowScreenSwarm");
                    int difference52 = TacticalArithmetic.Subtract(100, right: path3.Z, procedure: "Show.ShowScreenSwarm");
                    int product9 = TacticalArithmetic.Multiply(sum53, right: difference52, procedure: "Show.ShowScreenSwarm");
                    int sum54 = TacticalArithmetic.Add(product9 / 100, right: path4.Y, procedure: "Show.ShowScreenSwarm");
                    int difference53 = TacticalArithmetic.Subtract(sum54, right: 100, procedure: "Show.ShowScreenSwarm");
                    int sum49 = TacticalArithmetic.Add(pixelXSurface, right: lockedSurfaceValue.Width, procedure: "Show.ShowScreenSwarm");
                    int difference49 = TacticalArithmetic.Subtract(sum49, right: pathX.X, procedure: "Show.ShowScreenSwarm");
                    int sum50 = TacticalArithmetic.Add(difference49, right: 100, procedure: "Show.ShowScreenSwarm");
                    int product8 = TacticalArithmetic.Multiply(sum50, right: pathZ.Z, procedure: "Show.ShowScreenSwarm");
                    int difference50 = TacticalArithmetic.Subtract(path.X, right: pixelXSurface, procedure: "Show.ShowScreenSwarm");
                    int sum51 = TacticalArithmetic.Add(product8 / 100, right: difference50, procedure: "Show.ShowScreenSwarm");
                    int sum52 = TacticalArithmetic.Add(sum51, right: path2.X, procedure: "Show.ShowScreenSwarm");
                    drawnImage.ShowBlended(sum52, difference53, lockedSurface: lockedSurfaceValue, table: GraphicsState.IntensityBlendTable.LookupTables[alpha]);
                }

                sequence = sequence.Next;
            }
        }

        void ShowParticle(bool shadow)
        {
            int count = Path.Count;
            int product10 = TacticalArithmetic.Multiply(Frame, right: 100, procedure: "Show.ShowParticle");
            int difference54 = TacticalArithmetic.Subtract(100, right: product10 / count, procedure: "Show.ShowParticle");
            int product11 = TacticalArithmetic.Multiply(Frame % 10, right: 2, procedure: "Show.ShowParticle");
            int sum55 = TacticalArithmetic.Add(product11, right: FrameFixtureInputs.Address(this), procedure: "Show.ShowParticle");
            int difference55 = TacticalArithmetic.Subtract(difference54, right: sum55 % 20, procedure: "Show.ShowParticle");
            int alpha = difference55;
            if (alpha < 0)
            {
                alpha = 0;
            }

            if (shadow)
            {
                TacticalArithmetic.AddTo(ref alpha, amount: 20, procedure: "Show.ShowParticle");
            }

            if (alpha > 100)
            {
                alpha = 100;
            }

            while (sequence is not null)
            {
                // { Original uses the object address rather than the current frame. }
                index = sequence.GetUnloopedFrameIndex(FrameFixtureInputs.PhaseModulo(this, divisor: 3));
                if (index != -1)
                {
                    if (shadow)
                    {
                        if (ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                        {
                            Point3D? pathY = Path[Frame];
                            Point3D? pathZ = Path[Frame];
                            Point3D? pathX = Path[Frame];
                            int difference57 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "Show.ShowParticle");
                            int difference58 = TacticalArithmetic.Subtract(difference57, right: pixelYSurface, procedure: "Show.ShowParticle");
                            int sum57 = TacticalArithmetic.Add(difference58, right: sequence.OffsetY, procedure: "Show.ShowParticle");
                            int difference56 = TacticalArithmetic.Subtract(pathX.X, right: pixelXSurface, procedure: "Show.ShowParticle");
                            int sum56 = TacticalArithmetic.Add(difference56, right: sequence.OffsetX, procedure: "Show.ShowParticle");
                            drawnImage.ShowBlended(sum56, sum57, lockedSurface: lockedSurfaceValue, table: GraphicsState.ShadowBlendTable.LookupTables[alpha]);
                        }
                    }
                    else
                    {
                        if (ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                        {
                            Point3D? pathY = Path[Frame];
                            Point3D? pathZ = Path[Frame];
                            Point3D? pathX = Path[Frame];
                            int difference60 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "Show.ShowParticle");
                            int difference61 = TacticalArithmetic.Subtract(difference60, right: pixelYSurface, procedure: "Show.ShowParticle");
                            int sum59 = TacticalArithmetic.Add(difference61, right: sequence.OffsetY, procedure: "Show.ShowParticle");
                            int difference59 = TacticalArithmetic.Subtract(pathX.X, right: pixelXSurface, procedure: "Show.ShowParticle");
                            int sum58 = TacticalArithmetic.Add(difference59, right: sequence.OffsetX, procedure: "Show.ShowParticle");
                            drawnImage.ShowBlended(sum58, sum59, lockedSurface: lockedSurfaceValue, table: GraphicsState.IntensityBlendTable.LookupTables[alpha]);
                        }
                    }
                }

                sequence = sequence.Next;
            }
        }

        void FinishPath()
        {
            int count = Path.Count;
            if (Frame >= count - 1)
            {
                Done = true;
                Frame = -1;
            }
        }

        void FinishSequence()
        {
            bool condition = firstSequence is null;
            if (!condition)
            {
                bool test = firstSequence is not null;
                if (test)
                {
                    int totalSequenceFrames = firstSequence.TotalSequenceFrames;
                    int difference16 = TacticalArithmetic.Subtract(totalSequenceFrames, right: 1, procedure: "Show.FinishSequence");
                    test = Frame >= difference16;
                }

                condition = test;
            }

            if (condition)
            {
                Done = true;
                Frame = -1;
            }
        }

        try
        {
            if (Frame >= 0)
            {
                sequence = null;
                index = 0;
                int i;
                int j;
                GameEngine engine = GetEngine();
                switch (EffectType)
                {
                    case BattleEffectType.Arrow:
                        SelectSequence(Variant);
                        ShowMovingLoop();
                        FinishPath();
                        break;
                    case BattleEffectType.AltArrow:
                        SelectSequence(0);
                        ShowSecondaryFrame();
                        SelectSequence(1);
                        ShowTrail();
                        FinishPath();
                        break;
                    case BattleEffectType.Rock:
                        SelectSequence(0);
                        ShowMovingLoop();
                        FinishPath();
                        break;
                    case BattleEffectType.Breath:
                        SelectSequence(0);
                        ShowTrail();
                        FinishPath();
                        break;
                    case BattleEffectType.CometBall:
                    case BattleEffectType.ScreenNS:
                        SelectSequence(0);
                        ShowMovingLoop();
                        SelectSequence(1);
                        ShowTrail();
                        FinishPath();
                        break;
                    case BattleEffectType.Comet:
                    case BattleEffectType.DecayComet:
                        SelectSequence(0);
                        ShowTrail();
                        FinishPath();
                        break;
                    case BattleEffectType.Touch:
                    case BattleEffectType.Effect:
                        SelectSequence(0);
                        SelectFrame();
                        ShowAtStart();
                        FinishSequence();
                        break;
                    case BattleEffectType.FBExplosion:
                        SelectSequence(1);
                        if (sequence is not null)
                        {
                            SelectFrame();
                            ShowAtStart();
                            FinishSequence();
                        }

                        break;
                    case BattleEffectType.SFOverlay:
                        SelectSequence(2);
                        if (sequence is not null)
                        {
                            index = sequence.GetFrameIndex(engine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                            ShowAtStart();
                            FinishPath();
                        }

                        break;
                    case BattleEffectType.ScreenNESW:
                        SelectSequence(FrameFixtureInputs.PhaseModulo(this, divisor: 3));
                        index = sequence.GetUnloopedFrameIndex(0);
                        ShowScreen();
                        break;
                    case BattleEffectType.Ray:
                        SelectSequence(0);
                        ShowRay();
                        FinishPath();
                        break;
                    case BattleEffectType.FrostBeam:
                        ShowFrostBeam();
                        break;
                    case BattleEffectType.Chain:
                        SelectSequence(0);
                        ShowRay();
                        int count = Path.Count;
                        int difference17 = TacticalArithmetic.Subtract(count, right: 1, procedure: "TfxHS.Show");
                        if (Frame >= difference17 && Path[Frame].Z == 1)
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.Swarm:
                        SelectSequence(0);
                        ShowMovingLoop();
                        FinishPath();
                        break;
                    case BattleEffectType.ScreenSwarm:
                        SelectSequence(0);
                        ShowScreenSwarm();
                        FinishPath();
                        break;
                    case BattleEffectType.DamLightning:
                    case BattleEffectType.DamFire:
                    case BattleEffectType.DamPoison:
                    case BattleEffectType.DamMagic:
                    case BattleEffectType.DamHoly:
                    case BattleEffectType.DamDeath:
                    case BattleEffectType.DamCold:
                        SelectDamageSequence();
                        ShowParticle(EffectType == BattleEffectType.DamDeath);
                        FinishPath();
                        break;
                    case BattleEffectType.SacredWrath:
                        if ((byte)Frame is 5 or 6)
                        {
                            SelectSequence(2);
                            while (sequence is not null)
                            {
                                index = sequence.GetUnloopedFrameIndex(0);
                                if (index != -1 && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
                                {
                                    i = 0;
                                    int last = lockedSurfaceValue.Width / drawnImage.Width;
                                    for (; i <= last; i += 1)
                                    {
                                        j = 0;
                                        int limit = lockedSurfaceValue.Height / drawnImage.Height;
                                        for (; j <= limit; j += 1)
                                        {
                                            int product4 = TacticalArithmetic.Multiply(drawnImage.Height, right: j, procedure: "TfxHS.Show");
                                            int product3 = TacticalArithmetic.Multiply(drawnImage.Width, right: i, procedure: "TfxHS.Show");
                                            drawnImage.ShowClipped(product3, product4, lockedSurface: lockedSurfaceValue);
                                        }
                                    }
                                }

                                sequence = sequence.Next;
                            }
                        }

                        SelectSequence(1);
                        if (sequence is not null)
                        {
                            SelectFrame();
                            ShowAtStart();
                            FinishSequence();
                        }

                        break;
                    case BattleEffectType.SWComet:
                        int hexY = Target.UnitHexSprite.HexY;
                        HexGeometry.HexToPixel(Target.UnitHexSprite.HexX, hexY, out i, out j);
                        Point3DList path5 = Path;
                        int sum14 = TacticalArithmetic.Add(lockedSurfaceValue.Height / 2, right: pixelYSurface, procedure: "TfxHS.Show");
                        int sum13 = TacticalArithmetic.Add(lockedSurfaceValue.Width / 2, right: pixelXSurface, procedure: "TfxHS.Show");
                        EffectPaths.MakeArcPathXY(sum13.TruncateToInt16(), sum14.TruncateToInt16(), i.TruncateToInt16(), j.TruncateToInt16(), stepSize: 25, height: 50, list: path5);
                        Path = path5;
                        EffectType = BattleEffectType.Comet;
                        SelectSequence(0);
                        ShowTrail();
                        break;
                    case BattleEffectType.WallSmoke:
                        sequence = engine.GamePack.ImageSequences.ImageSequences[5];
                        SelectFrame();
                        ShowAtStart();
                        FinishSequence();
                        break;
                    case BattleEffectType.HitGround:
                        sequence = engine.GamePack.ImageSequences.ImageSequences[9];
                        SelectFrame();
                        ShowAtStart();
                        FinishSequence();
                        break;
                    case BattleEffectType.HitWater:
                        sequence = engine.GamePack.ImageSequences.ImageSequences[10];
                        SelectFrame();
                        ShowAtStart();
                        FinishSequence();
                        break;
                    case BattleEffectType.Blood:
                        Point3D? path = Path[0];
                        sequence = engine.GamePack.ImageSequences.ImageSequences[path.Z];
                        SelectFrame();
                        ShowAtStart();
                        FinishSequence();
                        break;
                    case BattleEffectType.Geyser:
                        if (Frame < 5)
                        {
                            SelectSequence(1);
                            ShowAtStart();
                        }
                        else
                        {
                            SelectSequence(2);
                            ShowAtStartLooped();
                        }

                        break;
                    case BattleEffectType.HailImpact:
                        SelectSequence(2);
                        SelectFrame();
                        ShowAtStart();
                        FinishSequence();
                        break;
                    case BattleEffectType.PrayerGlow:
                        SelectSequence(1);
                        SelectFrame();
                        ShowAtStart();
                        FinishSequence();
                        break;
                    case BattleEffectType.CloudPuff:
                        SelectSequence(0);
                        SelectFrame();
                        ShowAtStart();
                        FinishSequence();
                        break;
                    case BattleEffectType.GeyserWater:
                        SelectSequence(0);
                        ShowParticle(SpellId.FromRawOrNull(SpellIndex) == SpellId.AnimateDead || SpellId.FromRawOrNull(SpellIndex) == SpellId.MindDecay);
                        FinishPath();
                        break;
                    case BattleEffectType.Frost:
                        SelectSequence(1);
                        ShowParticle(SpellId.FromRawOrNull(SpellIndex) == SpellId.AnimateDead);
                        FinishPath();
                        break;
                    case BattleEffectType.DecayLeg:
                        SelectSequence(0);
                        ShowRay();
                        Cancelled = true;
                        break;
                    case BattleEffectType.SacFire:
                        SelectSequence(0);
                        ShowMovingLoop();
                        FinishPath();
                        break;
                    case BattleEffectType.None:
                    case BattleEffectType.Dispel:
                    case BattleEffectType.Tremors:
                    case BattleEffectType.Cloud:
                    case BattleEffectType.HighPrayer:
                    case BattleEffectType.Resurrect:
                    case BattleEffectType.MindDecay:
                    case BattleEffectType.ShockWave:
                    case BattleEffectType.SacFlame:
                    case BattleEffectType.Winds:
                    case BattleEffectType.BreathDam:
                    default:
                        break;
                }
            }
        }
        catch (Exception error)
        {
            // A checked overflow keeps its warning. The blit that did not run stays skipped (deviations.md section 130).
            if (error is TacticalArithmeticOverflowException)
            {
                HostLog.Warning(RtlHost.Logger, text: error.Message);
            }
            else if (!DrawFault.Record(error, itemKind: nameof(BattleEffectSprite)))
            {
                throw;
            }
        }
    }
}

// Translated from AoWTC.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Draw;

// Done. Cancelled. Frame. AbilityIndex. SpellIndex. Path. Variant. TargetX. TargetY.
// Target. EffectType
public sealed partial class BattleEffectSprite(CustomNode? owner) : FixedVisibleHexSprite(owner)
{

    // AoWTC.pas:5227
    public new const int ClassId = 2_228_486;

    public bool Done { get; set; }
    public bool Cancelled { get; set; }
    public int Frame { get; private set; } = -1;
    public AbilityId AbilityIndex { get; set; }
    public int SpellIndex { get; set; }

    public Point3DList Path { get; internal set; } = new Point3DList();

    public int Variant { get; set; }

    public int TargetX { get; internal set; }
    public int TargetY { get; internal set; }

    // Every effect that names a target names a tactical battle unit or nothing.
    public TacticalBattleUnit? Target { get; set; }
    public CombatAction? CombatAction { get; set; }
    public BattleEffectType EffectType { get; set; }

    // AoWTC.pas:5221
    public override void Dispose()
    {
        Path.Dispose();
        base.Dispose();
    }

    // AoWTC.pas:5239
    public override int GetShowPriority() => 1_811_939_328;

    // AoWTC.pas:5232
    public override void Activate()
    {
        base.Activate();
        GetEngine().CombatMap.FrameStarted += NewFrame;
        Frame = -1;
    }

    // AoWTC.pas:5208
    public override void Deactivate()
    {
        // The battle can be over before the effect goes. Then nothing calls the effect any more.
        FindEngine()?.CombatMapOrNull?.FrameStarted -= NewFrame;
        base.Deactivate();
    }

    // AoWTC.pas:5244
    public void NewFrame(object? sender, EventArgs e)
    {
        BattleEffectSprite? effect;
        int j = default;
        void MakeCloud(int count, int radius)
        {
            GameEngine gameEngine = GetEngine();
            for (int n = 1; n <= count - 1; n++)
            {
                effect = gameEngine.CombatMap.AddEffect(BattleEffectType.CloudPuff);
                effect.AbilityIndex = AbilityIndex;
                effect.SpellIndex = SpellIndex;
                Point3D xyz = new();
                effect.Path.Add(xyz);
                j = PresentationRandom.Draw(70) + 10;
                double pi = Math.PI;
                double cos = Math.Cos((double)(j * pi) / 180);
                int random = PresentationRandom.Draw(radius);
                Point3D? pathX = Path[0];
                Point3DList path12 = effect.Path;
                int sum = TacticalArithmetic.Add(pathX.X, right: Round((double)cos * (random - (radius / 2))), procedure: "NewFrame.MakeCloud");
                path12[0].X = sum;
                effect.Path = path12;
                double mathPI = Math.PI;
                double sin = Math.Sin((double)(j * mathPI) / 180);
                int random2 = PresentationRandom.Draw(radius);
                Point3D? pathY = Path[0];
                Point3DList path13 = effect.Path;
                int sum2 = TacticalArithmetic.Add(pathY.Y, right: Round((double)sin * (random2 - (radius / 2))) / 2, procedure: "NewFrame.MakeCloud");
                path13[0].Y = sum2;
                effect.Path = path13;
            }
        }

        int i;
        void MakeImpact()
        {
            effect = null;
            Point3D? pathY = Path[Frame];
            HexGeometry.PixelToHex(Path[Frame].X, vertical: pathY.Y, out i, out j);
            CombatMap combatMap = GetEngine().CombatMap;
            if (combatMap.MapContainer.MapLevels[0].Field[i, j].TerrainNumber == TerrainType.Water.ToOriginal())
            {
                effect = combatMap.AddEffect(BattleEffectType.HitWater);
            }
            else
            {
                if (combatMap.MapContainer.MapLevels[0].Field[i, j].OverlayType != OverlayType.Obstacle && combatMap.MapContainer.MapLevels[0].Field[i, j].FindOwnedChild(World.Terrain.CityWall.ClassId) is null && combatMap.MapContainer.MapLevels[0].Field[i, j].FindOwnedChild(2_229_510) is null)
                {
                    effect = combatMap.AddEffect(BattleEffectType.HitGround);
                }
            }

            if (effect is not null)
            {
                Point3D xyz = new();
                effect.Path.Add(xyz);
                Point3D? pathX = Path[Frame];
                Point3DList path14 = effect.Path;
                path14[0].X = pathX.X;
                effect.Path = path14;
                Point3D? path = Path[Frame];
                Point3DList path15 = effect.Path;
                path15[0].Y = path.Y;
                effect.Path = path15;
            }
        }

        try
        {
            if (Cancelled)
            {
                Frame = -1;
            }
            else
            {
                {
                    int heldFrame = Frame;
                    Frame = heldFrame + 1;
                    _ = TacticalArithmetic.Add(heldFrame, right: 1, procedure: "TfxHS.NewFrame");
                }

                int x;
                int y;
                ImageSequence? sequence;
                int k = default;
                float z;
                float speed;
                float vz;
                float gravity;
                GameEngine engine = GetEngine();
                switch (EffectType)
                {
                    case BattleEffectType.Arrow:
                    case BattleEffectType.Rock:
                    case BattleEffectType.Comet:
                    case BattleEffectType.Breath:
                    case BattleEffectType.CometBall:
                    case BattleEffectType.Swarm:
                        switch (AbilityIndex.Value)
                        {
                            case AbilityId.Values.FireCannon:
                            case AbilityId.Values.FireMusket:
                            case AbilityId.Values.ShootJavelin:
                            case AbilityId.Values.ShootBlackJavelin:
                            case AbilityId.Values.LightningBolts:
                                {
                                    int heldFrame = Frame;
                                    Frame = heldFrame + 1;
                                    _ = TacticalArithmetic.Add(heldFrame, right: 1, procedure: "TfxHS.NewFrame");
                                }

                                break;
                            case AbilityId.Values.SpellCasting:
                                switch (SpellIndex)
                                {
                                    case SpellId.Values.Fireball:
                                        {
                                            int heldFrame = Frame;
                                            Frame = heldFrame + 1;
                                            _ = TacticalArithmetic.Add(heldFrame, right: 1, procedure: "TfxHS.NewFrame");
                                        }

                                        break;
                                    default:
                                        break;
                                }

                                break;
                            default:
                                break;
                        }

                        if (Frame == 0 && engine.CombatMap.PlaySounds && AbilityIndex == AbilityId.SpellCasting && SpellId.FromRawOrNull(SpellIndex) == SpellId.Stoning)
                        {
                            _ = engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds.Play(0);
                        }

                        int count = Path.Count;
                        int difference = TacticalArithmetic.Subtract(count, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference)
                        {
                            if (engine.CombatMap.PlaySounds)
                            {
                                _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                            }

                            int difference2 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference2;
                            Done = true;
                            if (Target is null)
                            {
                                MakeImpact();
                            }

                            Point3D? pathY = Path[Frame];
                            Point3D? pathZ = Path[Frame];
                            int difference3 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                            HexGeometry.PixelToHex(Path[Frame].X, vertical: difference3, out i, out j);
                            engine.CombatMap.MakeVisible(i, j, 0, radius: 2);
                        }

                        break;
                    case BattleEffectType.DecayComet:
                        if (Frame == 0 && engine.CombatMap.PlaySounds && AbilityIndex == AbilityId.SpellCasting)
                        {
                            _ = engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds.Play(0);
                        }

                        int fPathCount = Path.Count;
                        int difference4 = TacticalArithmetic.Subtract(fPathCount, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference4)
                        {
                            if (engine.CombatMap.PlaySounds)
                            {
                                _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                            }

                            int difference5 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference5;
                            Done = true;
                        }

                        break;
                    case BattleEffectType.AltArrow:
                        if (Frame == 0 && engine.CombatMap.PlaySounds && AbilityIndex == AbilityId.SpellCasting)
                        {
                            _ = engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds.Play(0);
                        }

                        {
                            int heldFrame = Frame;
                            Frame = heldFrame + 3;
                            _ = TacticalArithmetic.Add(heldFrame, right: 3, procedure: "TfxHS.NewFrame");
                        }
                        int count2 = Path.Count;
                        int difference6 = TacticalArithmetic.Subtract(count2, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference6)
                        {
                            if (engine.CombatMap.PlaySounds)
                            {
                                _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                            }

                            int difference7 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference7;
                            Done = true;
                            if (Target is null)
                            {
                                MakeImpact();
                            }

                            Point3D? pathY = Path[Frame];
                            Point3D? pathZ = Path[Frame];
                            int difference8 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                            HexGeometry.PixelToHex(Path[Frame].X, vertical: difference8, out i, out j);
                            engine.CombatMap.MakeVisible(i, j, 0, radius: 2);
                        }

                        break;
                    case BattleEffectType.ScreenNS:
                        {
                            int heldFrame = Frame;
                            Frame = heldFrame + 1;
                            _ = TacticalArithmetic.Add(heldFrame, right: 1, procedure: "TfxHS.NewFrame");
                        }

                        int count3 = Path.Count;
                        int difference9 = TacticalArithmetic.Subtract(count3, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference9)
                        {
                            if (engine.CombatMap.PlaySounds)
                            {
                                _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                            }

                            int difference10 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference10;
                            Done = true;
                            effect = engine.CombatMap.AddEffect(BattleEffectType.HailImpact);
                            effect.AbilityIndex = AbilityIndex;
                            effect.SpellIndex = SpellIndex;
                            Point3D xyz = new();
                            effect.Path.Add(xyz);
                            Point3D? pathX = Path[Frame];
                            Point3DList path16 = effect.Path;
                            path16[0].X = pathX.X;
                            effect.Path = path16;
                            Point3D? pathY = Path[Frame];
                            Point3DList path17 = effect.Path;
                            path17[0].Y = pathY.Y;
                            effect.Path = path17;
                        }

                        break;
                    case BattleEffectType.HailImpact:
                        sequence = AbilityIndex == AbilityId.SpellCasting
                            ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastImages.GetImageSequence(2)
                            : engine.GamePack.AbilityControl[AbilityIndex].ImageSequences.GetImageSequence(2);

                        if (sequence is not null)
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            int difference11 = TacticalArithmetic.Subtract(totalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                            if (Frame >= difference11)
                            {
                                int difference12 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference12;
                                Done = true;
                            }
                        }
                        else
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.PrayerGlow:
                        sequence = AbilityIndex == AbilityId.SpellCasting
                            ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastImages.GetImageSequence(1)
                            : engine.GamePack.AbilityControl[AbilityIndex].ImageSequences.GetImageSequence(1);

                        if (sequence is not null)
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            int difference13 = TacticalArithmetic.Subtract(totalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                            if (Frame >= difference13)
                            {
                                int difference14 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference14;
                                Done = true;
                            }
                        }
                        else
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.SFOverlay:
                        int count4 = Path.Count;
                        int difference15 = TacticalArithmetic.Subtract(count4, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference15)
                        {
                            int difference16 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference16;
                            Done = true;
                        }

                        break;
                    case BattleEffectType.ScreenSwarm:
                        if (Frame == 0)
                        {
                            Frame = 1;
                        }

                        int count5 = Path.Count;
                        int difference17 = TacticalArithmetic.Subtract(count5, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference17)
                        {
                            if (engine.CombatMap.PlaySounds)
                            {
                                _ = (Target is not null && AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                            }

                            int difference18 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference18;
                            Done = true;
                        }

                        break;
                    case BattleEffectType.Ray:
                        {
                            int heldFrame = Frame;
                            Frame = heldFrame + 12;
                            _ = TacticalArithmetic.Add(heldFrame, right: 12, procedure: "TfxHS.NewFrame");
                        }
                        int count6 = Path.Count;
                        int difference19 = TacticalArithmetic.Subtract(count6, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference19)
                        {
                            if (engine.CombatMap.PlaySounds)
                            {
                                _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                            }

                            int difference20 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference20;
                            Done = true;
                        }

                        break;
                    case BattleEffectType.FrostBeam:
                        switch (Frame)
                        {
                            case >= 0 and <= 999:
                                {
                                    int heldFrame = Frame;
                                    Frame = heldFrame + 1;
                                    _ = TacticalArithmetic.Add(heldFrame, right: 1, procedure: "TfxHS.NewFrame");
                                }

                                int count7 = Path.Count;
                                int difference21 = TacticalArithmetic.Subtract(count7, right: 1, procedure: "TfxHS.NewFrame");
                                if (Frame >= difference21)
                                {
                                    Frame = 999;
                                }

                                int sum3 = TacticalArithmetic.Add(DelphiRandom.Random(5), right: 5, procedure: "TfxHS.NewFrame");
                                j = sum3;
                                HexGeometry.HexToPixel(TargetX, TargetY, out k, out x);
                                {
                                    i = 0;
                                    int last = j;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int random = DelphiRandom.Random(100);
                                        int random2 = DelphiRandom.Random(5);
                                        int random3 = DelphiRandom.Random(100);
                                        Point3DList path18 = effect.Path;
                                        int sum5 = TacticalArithmetic.Add(random, right: x, procedure: "TfxHS.NewFrame");
                                        int difference25 = TacticalArithmetic.Subtract(sum5, right: 50, procedure: "TfxHS.NewFrame");
                                        int sum6 = TacticalArithmetic.Add(random2, right: 5, procedure: "TfxHS.NewFrame");
                                        int sum4 = TacticalArithmetic.Add(random3, right: k, procedure: "TfxHS.NewFrame");
                                        int difference24 = TacticalArithmetic.Subtract(sum4, right: 50, procedure: "TfxHS.NewFrame");
                                        int difference23 = TacticalArithmetic.Subtract(x, right: 200, procedure: "TfxHS.NewFrame");
                                        int difference22 = TacticalArithmetic.Subtract(k, right: 200, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPathXY(difference22.TruncateToInt16(), difference23.TruncateToInt16(), difference24.TruncateToInt16(), difference25.TruncateToInt16(), stepSize: sum6.TruncateToInt16(), height: 100, list: path18);
                                        effect.Path = path18;
                                    }
                                }

                                int sum7 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 10, procedure: "TfxHS.NewFrame");
                                j = sum7;
                                {
                                    i = 0;
                                    int last = j;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum8 = TacticalArithmetic.Add(PresentationRandom.Draw(50), right: 20, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum8 / 10);
                                        gravity = (float)0.5;
                                        vz = (float)((double)DelphiRandom.Random(10) / 10);
                                        z = 100;
                                        Point3DList path19 = effect.Path;
                                        int difference27 = TacticalArithmetic.Subtract(x, right: 100, procedure: "TfxHS.NewFrame");
                                        int difference26 = TacticalArithmetic.Subtract(k, right: 200, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: difference26, y: difference27, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path19);
                                        effect.Path = path19;
                                    }
                                }

                                break;
                            case >= 1_000 and <= 1_029:
                                HexGeometry.HexToPixel(TargetX, TargetY, out k, out x);
                                int sum9 = TacticalArithmetic.Add(DelphiRandom.Random(5), right: 5, procedure: "TfxHS.NewFrame");
                                j = sum9;
                                {
                                    i = 0;
                                    int last = j;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int random = DelphiRandom.Random(100);
                                        int random2 = DelphiRandom.Random(5);
                                        int random3 = DelphiRandom.Random(100);
                                        Point3DList path20 = effect.Path;
                                        int sum11 = TacticalArithmetic.Add(random, right: x, procedure: "TfxHS.NewFrame");
                                        int difference31 = TacticalArithmetic.Subtract(sum11, right: 50, procedure: "TfxHS.NewFrame");
                                        int sum12 = TacticalArithmetic.Add(random2, right: 5, procedure: "TfxHS.NewFrame");
                                        int sum10 = TacticalArithmetic.Add(random3, right: k, procedure: "TfxHS.NewFrame");
                                        int difference30 = TacticalArithmetic.Subtract(sum10, right: 50, procedure: "TfxHS.NewFrame");
                                        int difference29 = TacticalArithmetic.Subtract(x, right: 200, procedure: "TfxHS.NewFrame");
                                        int difference28 = TacticalArithmetic.Subtract(k, right: 200, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPathXY(difference28.TruncateToInt16(), difference29.TruncateToInt16(), difference30.TruncateToInt16(), difference31.TruncateToInt16(), stepSize: sum12.TruncateToInt16(), height: 100, list: path20);
                                        effect.Path = path20;
                                    }
                                }

                                int sum13 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 10, procedure: "TfxHS.NewFrame");
                                j = sum13;
                                {
                                    i = 0;
                                    int last = j;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum14 = TacticalArithmetic.Add(PresentationRandom.Draw(50), right: 20, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum14 / 10);
                                        gravity = (float)0.5;
                                        vz = (float)((double)DelphiRandom.Random(10) / 10);
                                        z = 100;
                                        Point3DList path21 = effect.Path;
                                        int difference33 = TacticalArithmetic.Subtract(x, right: 100, procedure: "TfxHS.NewFrame");
                                        int difference32 = TacticalArithmetic.Subtract(k, right: 200, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: difference32, y: difference33, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path21);
                                        effect.Path = path21;
                                    }
                                }

                                int sum15 = TacticalArithmetic.Add(DelphiRandom.Random(5), right: 5, procedure: "TfxHS.NewFrame");
                                j = sum15;
                                {
                                    i = 0;
                                    int last = j;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum16 = TacticalArithmetic.Add(PresentationRandom.Draw(20), right: 20, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum16 / 10);
                                        gravity = (float)0.5;
                                        int sum17 = TacticalArithmetic.Add(DelphiRandom.Random(50), right: 20, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)sum17 / 10);
                                        z = 0;
                                        int count8 = Path.Count;
                                        int difference34 = TacticalArithmetic.Subtract(count8, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? path = Path[difference34];
                                        int count9 = Path.Count;
                                        int difference35 = TacticalArithmetic.Subtract(count9, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? pathZ = Path[difference35];
                                        Point3DList path22 = effect.Path;
                                        int difference37 = TacticalArithmetic.Subtract(path.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                                        int difference36 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: Path[difference36].X, y: difference37, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path22);
                                        effect.Path = path22;
                                    }
                                }

                                break;
                            case 1_030:
                                Frame = 1_999;
                                break;
                            case >= 2_000 and <= 2_999:
                                {
                                    int heldFrame = Frame;
                                    Frame = heldFrame + 1;
                                    _ = TacticalArithmetic.Add(heldFrame, right: 1, procedure: "TfxHS.NewFrame");
                                }

                                int count11 = Path.Count;
                                int sum18 = TacticalArithmetic.Add(count11, right: 2_000, procedure: "TfxHS.NewFrame");
                                int difference38 = TacticalArithmetic.Subtract(sum18, right: 1, procedure: "TfxHS.NewFrame");
                                if (Frame >= difference38)
                                {
                                    Frame = 2_999;
                                }

                                int sum19 = TacticalArithmetic.Add(DelphiRandom.Random(5), right: 5, procedure: "TfxHS.NewFrame");
                                j = sum19;
                                {
                                    i = 0;
                                    int last = j;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum20 = TacticalArithmetic.Add(PresentationRandom.Draw(20), right: 20, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum20 / 10);
                                        gravity = (float)0.5;
                                        int sum21 = TacticalArithmetic.Add(DelphiRandom.Random(50), right: 20, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)sum21 / 10);
                                        z = 0;
                                        int count8 = Path.Count;
                                        int difference39 = TacticalArithmetic.Subtract(count8, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? path = Path[difference39];
                                        int count9 = Path.Count;
                                        int difference40 = TacticalArithmetic.Subtract(count9, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? pathZ = Path[difference40];
                                        Point3DList path23 = effect.Path;
                                        int difference42 = TacticalArithmetic.Subtract(path.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                                        int difference41 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: Path[difference41].X, y: difference42, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path23);
                                        effect.Path = path23;
                                    }
                                }

                                break;
                            case 3_000:
                                if (engine.CombatMap.PlaySounds)
                                {
                                    _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                                }

                                {
                                    i = 0;
                                    int difference43 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                    int last = difference43;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.Frost);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum22 = TacticalArithmetic.Add(PresentationRandom.Draw(25), right: 25, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum22 / 10);
                                        gravity = (float)0.5;
                                        int sum23 = TacticalArithmetic.Add(DelphiRandom.Random(50), right: 40, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)sum23 / 10);
                                        z = 0;
                                        Point3D? pathY = Path[i];
                                        Point3D? pathZ = Path[i];
                                        Point3DList path24 = effect.Path;
                                        int difference44 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: Path[i].X, y: difference44, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path24);
                                        effect.Path = path24;
                                    }
                                }

                                int sum24 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 100, procedure: "TfxHS.NewFrame");
                                j = sum24;
                                {
                                    i = 0;
                                    int last = j;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.Frost);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum25 = TacticalArithmetic.Add(PresentationRandom.Draw(50), right: 50, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum25 / 10);
                                        gravity = (float)0.1;
                                        int sum26 = TacticalArithmetic.Add(DelphiRandom.Random(5), right: 5, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)sum26 / 10);
                                        z = 0;
                                        int count8 = Path.Count;
                                        int difference45 = TacticalArithmetic.Subtract(count8, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? path = Path[difference45];
                                        int count9 = Path.Count;
                                        int difference46 = TacticalArithmetic.Subtract(count9, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? pathZ = Path[difference46];
                                        Point3DList path25 = effect.Path;
                                        int difference48 = TacticalArithmetic.Subtract(path.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                                        int difference47 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: Path[difference47].X, y: difference48, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path25);
                                        effect.Path = path25;
                                    }
                                }

                                Done = true;
                                Target = null;
                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.ShockWave:
                        switch (Frame)
                        {
                            case >= 0 and <= 29:
                                if (Frame == 0 && engine.CombatMap.PlaySounds)
                                {
                                    _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(0);
                                }

                                {
                                    i = 1;
                                    for (; i <= 20; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int random = PresentationRandom.Draw(360);
                                        Point3D? pathX = Path[0];
                                        Point3D? pathY = Path[0];
                                        int random2 = PresentationRandom.Draw(2);
                                        int random3 = PresentationRandom.Draw(10);
                                        Point3DList path26 = effect.Path;
                                        int sum27 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 10, procedure: "TfxHS.NewFrame");
                                        int product = TacticalArithmetic.Multiply(i % 6, right: 60, procedure: "TfxHS.NewFrame");
                                        int sum29 = TacticalArithmetic.Add(product, right: Frame, procedure: "TfxHS.NewFrame");
                                        int sum28 = TacticalArithmetic.Add(random3, right: Frame / 4, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeSwarmPath(sum27, radius: sum28, phase: sum29, angle: random, pathX.X, pathY.Y, direction: (SwarmDirection)random2, list: path26);
                                        effect.Path = path26;
                                    }
                                }

                                break;
                            case >= 30 and <= 59:
                                {
                                    i = 1;
                                    for (; i <= 20; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int random = PresentationRandom.Draw(360);
                                        Point3D? pathX = Path[0];
                                        Point3D? pathY = Path[0];
                                        int random2 = PresentationRandom.Draw(2);
                                        int random3 = PresentationRandom.Draw(10);
                                        Point3DList path27 = effect.Path;
                                        int difference49 = TacticalArithmetic.Subtract(60, right: Frame, procedure: "TfxHS.NewFrame");
                                        int sum30 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 10, procedure: "TfxHS.NewFrame");
                                        int product2 = TacticalArithmetic.Multiply(i % 6, right: 60, procedure: "TfxHS.NewFrame");
                                        int sum32 = TacticalArithmetic.Add(product2, right: Frame, procedure: "TfxHS.NewFrame");
                                        int sum31 = TacticalArithmetic.Add(random3, right: difference49 / 4, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeSwarmPath(sum30, radius: sum31, phase: sum32, angle: random, pathX.X, pathY.Y, direction: (SwarmDirection)random2, list: path27);
                                        effect.Path = path27;
                                    }
                                }

                                break;
                            case >= 60 and <= 89:
                                {
                                    i = 1;
                                    for (; i <= 20; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int random = PresentationRandom.Draw(360);
                                        Point3D? pathX = Path[0];
                                        Point3D? pathY = Path[0];
                                        int random2 = PresentationRandom.Draw(2);
                                        int random3 = PresentationRandom.Draw(10);
                                        Point3DList path28 = effect.Path;
                                        int difference50 = TacticalArithmetic.Subtract(Frame, right: 60, procedure: "TfxHS.NewFrame");
                                        int sum33 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 10, procedure: "TfxHS.NewFrame");
                                        int product3 = TacticalArithmetic.Multiply(i % 6, right: 60, procedure: "TfxHS.NewFrame");
                                        int sum35 = TacticalArithmetic.Add(product3, right: Frame, procedure: "TfxHS.NewFrame");
                                        int sum34 = TacticalArithmetic.Add(random3, right: difference50 / 2, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeSwarmPath(sum33, radius: sum34, phase: sum35, angle: random, pathX.X, pathY.Y, direction: (SwarmDirection)random2, list: path28);
                                        effect.Path = path28;
                                    }
                                }

                                break;
                            case >= 90 and <= 119:
                                {
                                    i = 1;
                                    for (; i <= 20; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int random = PresentationRandom.Draw(360);
                                        Point3D? pathX = Path[0];
                                        Point3D? pathY = Path[0];
                                        int random2 = PresentationRandom.Draw(2);
                                        int random3 = PresentationRandom.Draw(10);
                                        Point3DList path29 = effect.Path;
                                        int difference51 = TacticalArithmetic.Subtract(120, right: Frame, procedure: "TfxHS.NewFrame");
                                        int sum36 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 10, procedure: "TfxHS.NewFrame");
                                        int product4 = TacticalArithmetic.Multiply(i % 6, right: 60, procedure: "TfxHS.NewFrame");
                                        int sum38 = TacticalArithmetic.Add(product4, right: Frame, procedure: "TfxHS.NewFrame");
                                        int sum37 = TacticalArithmetic.Add(random3, right: difference51 / 2, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeSwarmPath(sum36, radius: sum37, phase: sum38, angle: random, pathX.X, pathY.Y, direction: (SwarmDirection)random2, list: path29);
                                        effect.Path = path29;
                                    }
                                }

                                break;
                            case 150:
                                if (engine.CombatMap.PlaySounds)
                                {
                                    _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                                }

                                x = 200;
                                y = 200;
                                j = PresentationRandom.Draw(5);
                                {
                                    i = 0;
                                    for (; i <= 359; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        {
                                            int held = x;
                                            x = unchecked(-held);
                                            _ = TacticalArithmetic.Subtract(0, right: held, procedure: "TfxHS.NewFrame");
                                        }
                                        double pi = Math.PI;
                                        int sum39 = TacticalArithmetic.Add(i, right: j, procedure: "TfxHS.NewFrame");
                                        double sin = Math.Sin((double)(sum39 * pi) / 180);
                                        int random = PresentationRandom.Draw(10);
                                        Point3D? pathY = Path[0];
                                        double mathPI = Math.PI;
                                        int sum40 = TacticalArithmetic.Add(i, right: j, procedure: "TfxHS.NewFrame");
                                        double cos = Math.Cos((double)(sum40 * mathPI) / 180);
                                        int random2 = PresentationRandom.Draw(10);
                                        Point3D? pathX = Path[0];
                                        Point3D? path = Path[0];
                                        Point3DList path30 = effect.Path;
                                        int sum43 = TacticalArithmetic.Add(random, right: y, procedure: "TfxHS.NewFrame");
                                        int sum44 = TacticalArithmetic.Add(pathY.Y, right: Round((double)sin * sum43) / 2, procedure: "TfxHS.NewFrame");
                                        int sum41 = TacticalArithmetic.Add(random2, right: x, procedure: "TfxHS.NewFrame");
                                        int sum42 = TacticalArithmetic.Add(pathX.X, right: Round((double)cos * sum41), procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeLinePath(Path[0].X, path.Y, sum42, sum44, steps: 75, list: path30);
                                        effect.Path = path30;
                                        if (i % 10 == 0)
                                        {
                                            k = 1;
                                            for (; k <= 10; k += 1)
                                            {
                                                BattleEffectSprite effect2 = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                                effect2.AbilityIndex = AbilityIndex;
                                                effect2.SpellIndex = SpellIndex;
                                                int count7 = effect.Path.Count;
                                                int difference52 = TacticalArithmetic.Subtract(count7, right: 1, procedure: "TfxHS.NewFrame");
                                                Point3D? path2 = effect.Path[difference52];
                                                int count8 = effect.Path.Count;
                                                int difference53 = TacticalArithmetic.Subtract(count8, right: 1, procedure: "TfxHS.NewFrame");
                                                Point3D? path3 = effect.Path[difference53];
                                                Point3D? path4 = Path[0];
                                                Point3DList path31 = effect2.Path;
                                                int product5 = TacticalArithmetic.Multiply(k, right: 5, procedure: "TfxHS.NewFrame");
                                                int sum45 = TacticalArithmetic.Add(product5, right: 75, procedure: "TfxHS.NewFrame");
                                                EffectPaths.MakeLinePath(Path[0].X, path4.Y, path3.X, path2.Y, steps: sum45, list: path31);
                                                effect2.Path = path31;
                                            }
                                        }
                                    }
                                }

                                break;
                            case >= 151 and <= 169:
                            case >= 210 and <= 229:
                                Point3D? path5 = Path[0];
                                HexGeometry.PixelToHex(Path[0].X, vertical: path5.Y, out x, out y);
                                {
                                    i = 1;
                                    for (; i <= 36; i += 1)
                                    {
                                        HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref j, ref k);
                                        engine.CombatMap.MapContainer.MapLevels[0].Field[j, k].Visit<TacticalBattleUnitHexSprite>(static (unit, visit) => unit.Shake(1, visit: visit));
                                    }
                                }

                                break;
                            case >= 170 and <= 184:
                            case >= 195 and <= 209:
                                Point3D? path6 = Path[0];
                                HexGeometry.PixelToHex(Path[0].X, vertical: path6.Y, out x, out y);
                                {
                                    i = 1;
                                    for (; i <= 36; i += 1)
                                    {
                                        HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref j, ref k);
                                        engine.CombatMap.MapContainer.MapLevels[0].Field[j, k].Visit<TacticalBattleUnitHexSprite>(static (unit, visit) => unit.Shake(2, visit: visit));
                                    }
                                }

                                break;
                            case >= 185 and <= 194:
                                Point3D? path7 = Path[0];
                                HexGeometry.PixelToHex(Path[0].X, vertical: path7.Y, out x, out y);
                                {
                                    i = 1;
                                    for (; i <= 36; i += 1)
                                    {
                                        HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref j, ref k);
                                        engine.CombatMap.MapContainer.MapLevels[0].Field[j, k].Visit<TacticalBattleUnitHexSprite>(static (unit, visit) => unit.Shake(3, visit: visit));
                                    }
                                }

                                break;
                            case 230:
                                Point3D? path8 = Path[0];
                                HexGeometry.PixelToHex(Path[0].X, vertical: path8.Y, out x, out y);
                                {
                                    i = 1;
                                    for (; i <= 36; i += 1)
                                    {
                                        HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref j, ref k);
                                        engine.CombatMap.MapContainer.MapLevels[0].Field[j, k].Visit<TacticalBattleUnitHexSprite>(static (unit, visit) => unit.StopShaking(visit));
                                    }
                                }

                                Frame = -1;
                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.Winds:
                        switch (Frame)
                        {
                            case >= 0 and <= 1_999:
                                int count7 = Path.Count;
                                int sum46 = TacticalArithmetic.Add(count7, right: 20, procedure: "TfxHS.NewFrame");
                                if (Frame >= sum46)
                                {
                                    if (Target is not null && Target.GetEnabled())
                                    {
                                        if (engine.CombatMap.PlaySounds)
                                        {
                                            _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                                        }

                                        int count8 = Path.Count;
                                        int difference54 = TacticalArithmetic.Subtract(count8, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? path = Path[difference54];
                                        int count9 = Path.Count;
                                        int difference55 = TacticalArithmetic.Subtract(count9, right: 1, procedure: "TfxHS.NewFrame");
                                        HexGeometry.PixelToHex(Path[difference55].X, vertical: path.Y, out j, out k);
                                        MapField mapField = engine.CombatMap.MapContainer.MapLevels[0].Field[j, k];
                                        _ = Target.UnitHexSprite.MoveTo(mapField, moveCost: 0);
                                        Target.UnitHexSprite.OffsetX = 0;
                                        Target.UnitHexSprite.OffsetY = 0;
                                        Target.UnitHexSprite.Busy = false;
                                    }

                                    Frame = -1;
                                }
                                else
                                {
                                    if (engine.CombatMap.PlaySounds && (Frame == TargetX || Frame == TargetY))
                                    {
                                        _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(0);
                                    }

                                    if (Target is not null && Target.GetEnabled())
                                    {
                                        int count8 = Path.Count;
                                        int difference56 = TacticalArithmetic.Subtract(Frame, right: 20, procedure: "TfxHS.NewFrame");
                                        if (difference56 < count8 && Frame >= 20)
                                        {
                                            int difference57 = TacticalArithmetic.Subtract(Frame, right: 20, procedure: "TfxHS.NewFrame");
                                            Point3D? pathX = Path[difference57];
                                            Point3D? path = Path[0];
                                            int difference58 = TacticalArithmetic.Subtract(pathX.X, right: path.X, procedure: "TfxHS.NewFrame");
                                            Target.UnitHexSprite.OffsetX = difference58;
                                            int difference59 = TacticalArithmetic.Subtract(Frame, right: 20, procedure: "TfxHS.NewFrame");
                                            Point3D? pathY = Path[difference59];
                                            int difference60 = TacticalArithmetic.Subtract(Frame, right: 20, procedure: "TfxHS.NewFrame");
                                            Point3D? pathZ = Path[difference60];
                                            Point3D? path2 = Path[0];
                                            int difference61 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                                            int difference62 = TacticalArithmetic.Subtract(difference61, right: path2.Y, procedure: "TfxHS.NewFrame");
                                            Target.UnitHexSprite.OffsetY = difference62;
                                            int sum47 = TacticalArithmetic.Add(Target.UnitHexSprite.Direction, right: 1, procedure: "TfxHS.NewFrame");
                                            Target.UnitHexSprite.SetDirection(sum47.TruncateToByte());
                                            if (Target.UnitHexSprite.Direction > 6)
                                            {
                                                Target.UnitHexSprite.SetDirection(1);
                                            }

                                            Target.UnitHexSprite.Busy = true;
                                        }
                                    }

                                    int difference63 = TacticalArithmetic.Subtract(Frame, right: 20, procedure: "TfxHS.NewFrame");
                                    i = difference63;
                                    int last = Frame;
                                    for (; i <= last; i += 1)
                                    {
                                        bool condition = i >= 0;
                                        if (condition)
                                        {
                                            int count8 = Path.Count;
                                            condition = i < count8;
                                        }

                                        if (condition)
                                        {
                                            effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                            effect.AbilityIndex = AbilityIndex;
                                            effect.SpellIndex = SpellIndex;
                                            int random = PresentationRandom.Draw(360);
                                            Point3D? pathX = Path[i];
                                            int random2 = PresentationRandom.Draw(10);
                                            Point3D? pathY = Path[i];
                                            Point3D? pathZ = Path[i];
                                            int random3 = PresentationRandom.Draw(10);
                                            int random4 = PresentationRandom.Draw(2);
                                            int count8 = Path.Count;
                                            Point3DList path32 = effect.Path;
                                            int difference66 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                                            int sum50 = TacticalArithmetic.Add(difference66, right: random3, procedure: "TfxHS.NewFrame");
                                            int difference67 = TacticalArithmetic.Subtract(sum50, right: 5, procedure: "TfxHS.NewFrame");
                                            int sum49 = TacticalArithmetic.Add(pathX.X, right: random2, procedure: "TfxHS.NewFrame");
                                            int difference65 = TacticalArithmetic.Subtract(sum49, right: 5, procedure: "TfxHS.NewFrame");
                                            int difference64 = TacticalArithmetic.Subtract(count8, right: i, procedure: "TfxHS.NewFrame");
                                            int sum48 = TacticalArithmetic.Add(DelphiRandom.Random(5), right: 20, procedure: "TfxHS.NewFrame");
                                            EffectPaths.MakeSwarmPath(sum48, radius: difference64 / 5, phase: 0, angle: random, difference65, difference67, direction: (SwarmDirection)random4, list: path32);
                                            effect.Path = path32;
                                        }
                                    }
                                }

                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.SacFlame:
                        switch (Frame)
                        {
                            case >= 0 and <= 99:
                                if (Frame == 0 && engine.CombatMap.PlaySounds)
                                {
                                    _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(0);
                                }

                                int sum51 = TacticalArithmetic.Add(DelphiRandom.Random(6), right: 10, procedure: "TfxHS.NewFrame");
                                j = sum51;
                                // The flame burns on its target.
                                int hexY = Target!.UnitHexSprite.HexY;
                                HexGeometry.HexToPixel(Target.UnitHexSprite.HexX, hexY, out k, out x);
                                {
                                    i = 1;
                                    int difference68 = TacticalArithmetic.Subtract(j, right: 1, procedure: "TfxHS.NewFrame");
                                    int last = difference68;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.Frost);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum52 = TacticalArithmetic.Add(PresentationRandom.Draw(25), right: 25, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum52 / 10);
                                        gravity = (float)0.5;
                                        int sum53 = TacticalArithmetic.Add(DelphiRandom.Random(50), right: Frame, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)sum53 / 10);
                                        z = 0;
                                        Point3DList path33 = effect.Path;
                                        int product6 = TacticalArithmetic.Multiply(i, right: 360, procedure: "TfxHS.NewFrame");
                                        int sum55 = TacticalArithmetic.Add(x, right: 16, procedure: "TfxHS.NewFrame");
                                        int sum54 = TacticalArithmetic.Add(k, right: 16, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(sum54, sum55, angle: product6 / j, ref z, speed, ref vz, gravity, list: path33);
                                        effect.Path = path33;
                                    }
                                }

                                switch (Frame)
                                {
                                    case 0:
                                    case 20:
                                    case 40:
                                    case 60:
                                    case 75:
                                    case 85:
                                    case 90:
                                    case 94:
                                    case 97:
                                    case 99:
                                        if (engine.CombatMap.PlaySounds)
                                        {
                                            _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                                        }

                                        int sum56 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 100, procedure: "TfxHS.NewFrame");
                                        j = sum56;
                                        {
                                            i = 0;
                                            int last = j;
                                            for (; i <= last; i += 1)
                                            {
                                                effect = engine.CombatMap.AddEffect(BattleEffectType.Frost);
                                                effect.AbilityIndex = AbilityIndex;
                                                effect.SpellIndex = SpellIndex;
                                                int sum57 = TacticalArithmetic.Add(PresentationRandom.Draw(50), right: 50, procedure: "TfxHS.NewFrame");
                                                speed = (float)((double)sum57 / 10);
                                                gravity = (float)0.1;
                                                int sum58 = TacticalArithmetic.Add(DelphiRandom.Random(5), right: 5, procedure: "TfxHS.NewFrame");
                                                vz = (float)((double)sum58 / 10);
                                                z = 0;
                                                Point3DList path34 = effect.Path;
                                                int sum60 = TacticalArithmetic.Add(x, right: 16, procedure: "TfxHS.NewFrame");
                                                int sum59 = TacticalArithmetic.Add(k, right: 16, procedure: "TfxHS.NewFrame");
                                                EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: sum59, y: sum60, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path34);
                                                effect.Path = path34;
                                            }
                                        }

                                        break;
                                    default:
                                        break;
                                }

                                break;
                            case >= 125 and <= 199:
                                if (Frame == 125)
                                {
                                    Point3D? path = Path[0];
                                    HexGeometry.PixelToHex(Path[0].X, vertical: path.Y, out i, out j);
                                    int difference69 = TacticalArithmetic.Subtract(j, right: 3, procedure: "TfxHS.NewFrame");
                                    engine.CombatMap.CenterViewTo(i, difference69, 0);
                                }

                                if (engine.CombatMap.PlaySounds)
                                {
                                    _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                                }

                                int sum61 = TacticalArithmetic.Add(DelphiRandom.Random(6), right: 10, procedure: "TfxHS.NewFrame");
                                j = sum61;
                                Point3D? pathX = Path[0];
                                int random2 = PresentationRandom.Draw(160);
                                int sum62 = TacticalArithmetic.Add(pathX.X, right: random2, procedure: "TfxHS.NewFrame");
                                int difference70 = TacticalArithmetic.Subtract(sum62, right: 80, procedure: "TfxHS.NewFrame");
                                k = difference70;
                                Point3D? pathY = Path[0];
                                int random3 = PresentationRandom.Draw(80);
                                int sum63 = TacticalArithmetic.Add(pathY.Y, right: random3, procedure: "TfxHS.NewFrame");
                                int difference71 = TacticalArithmetic.Subtract(sum63, right: 40, procedure: "TfxHS.NewFrame");
                                x = difference71;
                                {
                                    i = 1;
                                    int difference72 = TacticalArithmetic.Subtract(j, right: 1, procedure: "TfxHS.NewFrame");
                                    int last = difference72;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.Frost);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum64 = TacticalArithmetic.Add(PresentationRandom.Draw(50), right: 25, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum64 / 10);
                                        gravity = (float)0.5;
                                        int sum65 = TacticalArithmetic.Add(DelphiRandom.Random(50), right: 100, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)sum65 / 10);
                                        z = 0;
                                        Point3DList path35 = effect.Path;
                                        int product7 = TacticalArithmetic.Multiply(i, right: 360, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(k, x, angle: product7 / j, ref z, speed, ref vz, gravity, list: path35);
                                        effect.Path = path35;
                                    }
                                }

                                int sum66 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 50, procedure: "TfxHS.NewFrame");
                                j = sum66;
                                {
                                    i = 0;
                                    int last = j;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.Frost);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum67 = TacticalArithmetic.Add(PresentationRandom.Draw(50), right: 50, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum67 / 10);
                                        gravity = (float)0.1;
                                        int sum68 = TacticalArithmetic.Add(DelphiRandom.Random(5), right: 5, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)sum68 / 10);
                                        z = 0;
                                        Point3DList path36 = effect.Path;
                                        EffectPaths.MakeArcPath(angle: PresentationRandom.Draw(360), x: k, y: x, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path36);
                                        effect.Path = path36;
                                    }
                                }

                                break;
                            case 200:
                                Frame = -1;
                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.MindDecay:
                        switch (Frame)
                        {
                            case >= 0 and <= 49:
                                if (Frame % 2 > 0)
                                {
                                    i = 0;
                                    int last = Frame;
                                    for (; i <= last; i += 1)
                                    {
                                        j = 0;
                                        int limit = i / 25;
                                        for (; j <= limit; j += 1)
                                        {
                                            effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                            effect.AbilityIndex = AbilityIndex;
                                            effect.SpellIndex = SpellIndex;
                                            int random = PresentationRandom.Draw(360);
                                            Point3D? pathX = Path[0];
                                            Point3D? pathY = Path[0];
                                            int random2 = PresentationRandom.Draw(2);
                                            Point3DList path37 = effect.Path;
                                            int sum70 = TacticalArithmetic.Add(pathX.X, right: 100, procedure: "TfxHS.NewFrame");
                                            int difference73 = TacticalArithmetic.Subtract(sum70, right: i, procedure: "TfxHS.NewFrame");
                                            int difference74 = TacticalArithmetic.Subtract(pathY.Y, right: 200, procedure: "TfxHS.NewFrame");
                                            int difference75 = TacticalArithmetic.Subtract(difference74, right: 50, procedure: "TfxHS.NewFrame");
                                            int sum71 = TacticalArithmetic.Add(difference75, right: i, procedure: "TfxHS.NewFrame");
                                            int sum69 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 10, procedure: "TfxHS.NewFrame");
                                            EffectPaths.MakeSwarmPath(sum69, radius: i / 2, phase: 45, angle: random, difference73, sum71, direction: (SwarmDirection)random2, list: path37);
                                            effect.Path = path37;
                                        }
                                    }
                                }

                                break;
                            case >= 50 and <= 149:
                                if (Frame % 2 > 0)
                                {
                                    i = 0;
                                    for (; i <= 50; i += 1)
                                    {
                                        j = 0;
                                        int last = i / 25;
                                        for (; j <= last; j += 1)
                                        {
                                            effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                            effect.AbilityIndex = AbilityIndex;
                                            effect.SpellIndex = SpellIndex;
                                            int random = PresentationRandom.Draw(360);
                                            Point3D? pathX = Path[0];
                                            Point3D? pathY = Path[0];
                                            int random2 = PresentationRandom.Draw(2);
                                            Point3DList path38 = effect.Path;
                                            int sum73 = TacticalArithmetic.Add(pathX.X, right: 100, procedure: "TfxHS.NewFrame");
                                            int difference76 = TacticalArithmetic.Subtract(sum73, right: i, procedure: "TfxHS.NewFrame");
                                            int difference77 = TacticalArithmetic.Subtract(pathY.Y, right: 200, procedure: "TfxHS.NewFrame");
                                            int difference78 = TacticalArithmetic.Subtract(difference77, right: 50, procedure: "TfxHS.NewFrame");
                                            int sum74 = TacticalArithmetic.Add(difference78, right: i, procedure: "TfxHS.NewFrame");
                                            int sum72 = TacticalArithmetic.Add(DelphiRandom.Random(10), right: 10, procedure: "TfxHS.NewFrame");
                                            EffectPaths.MakeSwarmPath(sum72, radius: i / 2, phase: 45, angle: random, difference76, sum74, direction: (SwarmDirection)random2, list: path38);
                                            effect.Path = path38;
                                        }
                                    }
                                }

                                if (Frame % 5 == 0 && Frame < 85)
                                {
                                    if (!GateSwitches.EmulateOriginalBugs)
                                    {
                                        // The comets strike their units in the order of their path lengths, and each strike rolls. The
                                        // lengths follow the seed of the map, which this event alone moves (deviations.md section 230).
                                        // The frame gives each comet a path of its own.
                                        DelphiRandom.RandSeed = engine.StrategicMap.DefendersSeed ^ Frame;
                                    }

                                    effect = engine.CombatMap.AddEffect(BattleEffectType.DecayComet);
                                    effect.AbilityIndex = AbilityIndex;
                                    effect.SpellIndex = SpellIndex;
                                    Point3D? pathY = Path[0];
                                    int random = DelphiRandom.Random(50);
                                    int random2 = DelphiRandom.Random(5);
                                    Point3D? pathX = Path[0];
                                    int random3 = DelphiRandom.Random(50);
                                    Point3D? path = Path[0];
                                    int random4 = DelphiRandom.Random(50);
                                    Point3D? path2 = Path[0];
                                    int random5 = DelphiRandom.Random(50);
                                    Point3DList path39 = effect.Path;
                                    int sum79 = TacticalArithmetic.Add(pathY.Y, right: random, procedure: "TfxHS.NewFrame");
                                    int difference81 = TacticalArithmetic.Subtract(sum79, right: 25, procedure: "TfxHS.NewFrame");
                                    int sum80 = TacticalArithmetic.Add(random2, right: 5, procedure: "TfxHS.NewFrame");
                                    int sum78 = TacticalArithmetic.Add(pathX.X, right: random3, procedure: "TfxHS.NewFrame");
                                    int difference80 = TacticalArithmetic.Subtract(sum78, right: 25, procedure: "TfxHS.NewFrame");
                                    int sum77 = TacticalArithmetic.Add(path.Y, right: random4, procedure: "TfxHS.NewFrame");
                                    int difference79 = TacticalArithmetic.Subtract(sum77, right: 225, procedure: "TfxHS.NewFrame");
                                    int sum75 = TacticalArithmetic.Add(path2.X, right: random5, procedure: "TfxHS.NewFrame");
                                    int sum76 = TacticalArithmetic.Add(sum75, right: 25, procedure: "TfxHS.NewFrame");
                                    EffectPaths.MakeArcPathXY(sum76.TruncateToInt16(), difference79.TruncateToInt16(), difference80.TruncateToInt16(), difference81.TruncateToInt16(), stepSize: sum80.TruncateToInt16(), height: 100, list: path39);
                                    effect.Path = path39;
                                    i = 0;
                                    for (; i <= 10; i += 1)
                                    {
                                        // The speed and the angle place the start of the next arc, and with it its length.
                                        int sum81 = TacticalArithmetic.Add(DelphiRandom.Random(50), right: 50, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum81 / 10);
                                        gravity = (float)1.5;
                                        int sum82 = TacticalArithmetic.Add(DelphiRandom.Random(25), right: 25, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)sum82 / 10);
                                        z = 0;
                                        int count7 = effect.Path.Count;
                                        int difference82 = TacticalArithmetic.Subtract(count7, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? path3 = effect.Path[difference82];
                                        int count8 = effect.Path.Count;
                                        int difference83 = TacticalArithmetic.Subtract(count8, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? pathZ = effect.Path[difference83];
                                        int count9 = effect.Path.Count;
                                        int difference84 = TacticalArithmetic.Subtract(count9, right: 1, procedure: "TfxHS.NewFrame");
                                        Point3D? path4 = effect.Path[difference84];
                                        Point3DList path40 = effect.Path;
                                        int difference85 = TacticalArithmetic.Subtract(path3.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(angle: DelphiRandom.Random(360), x: path4.X, y: difference85, z: ref z, speed: speed, vz: ref vz, gravity: gravity, list: path40);
                                        effect.Path = path40;
                                    }

                                    int difference86 = TacticalArithmetic.Subtract(Frame, right: 50, procedure: "TfxHS.NewFrame");
                                    HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: difference86 / 5, ref j, ref k);
                                    // { Original swaps the converted hex coordinates. }
                                    HexGeometry.HexToPixel(j, k, out x, out y);
                                    TacticalBattleUnitHexSprite? unitHexSprite = engine.CombatMap.MapContainer.MapLevels[0].Field[j, k].FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
                                    // The effect that strikes the ring around it has a target.
                                    effect.Target = unitHexSprite is not null && unitHexSprite.Unit.Side != Target!.Side
                                        ? unitHexSprite.Unit
                                        : null;

                                    if (effect.Target is not null)
                                    {
                                        int random6 = DelphiRandom.Random(3);
                                        Point3DList path41 = effect.Path;
                                        int difference91 = TacticalArithmetic.Subtract(y, right: 8, procedure: "TfxHS.NewFrame");
                                        int sum84 = TacticalArithmetic.Add(random6, right: 6, procedure: "TfxHS.NewFrame");
                                        int difference88 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                        int difference89 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                        int difference90 = TacticalArithmetic.Subtract(effect.Path[difference88].Y, right: effect.Path[difference89].Z, procedure: "TfxHS.NewFrame");
                                        int difference87 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                        int sum83 = TacticalArithmetic.Add(x, right: 16, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPathXY(effect.Path[difference87].X.TruncateToInt16(), difference90.TruncateToInt16(), sum83.TruncateToInt16(), difference91.TruncateToInt16(), stepSize: sum84.TruncateToInt16(), height: 100, list: path41);
                                        effect.Path = path41;
                                        i = 0;
                                        int sum85 = TacticalArithmetic.Add(DelphiRandom.Random(3), right: 5, procedure: "TfxHS.NewFrame");
                                        int last = sum85;
                                        for (; i <= last; i += 1)
                                        {
                                            Point3DList path42 = effect.Path;
                                            int difference97 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference98 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference99 = TacticalArithmetic.Subtract(effect.Path[difference97].Y, right: effect.Path[difference98].Z, procedure: "TfxHS.NewFrame");
                                            int difference100 = TacticalArithmetic.Subtract(difference99, right: 6, procedure: "TfxHS.NewFrame");
                                            int difference96 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference93 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference94 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference95 = TacticalArithmetic.Subtract(effect.Path[difference93].Y, right: effect.Path[difference94].Z, procedure: "TfxHS.NewFrame");
                                            int difference92 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            EffectPaths.MakeLinePath(effect.Path[difference92].X, difference95, effect.Path[difference96].X, difference100, steps: 3, list: path42);
                                            effect.Path = path42;
                                            Point3DList path43 = effect.Path;
                                            int difference106 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference107 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference108 = TacticalArithmetic.Subtract(effect.Path[difference106].Y, right: effect.Path[difference107].Z, procedure: "TfxHS.NewFrame");
                                            int sum86 = TacticalArithmetic.Add(difference108, right: 6, procedure: "TfxHS.NewFrame");
                                            int difference105 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference102 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference103 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            int difference104 = TacticalArithmetic.Subtract(effect.Path[difference102].Y, right: effect.Path[difference103].Z, procedure: "TfxHS.NewFrame");
                                            int difference101 = TacticalArithmetic.Subtract(effect.Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                                            EffectPaths.MakeLinePath(effect.Path[difference101].X, difference104, effect.Path[difference105].X, sum86, steps: 3, list: path43);
                                            effect.Path = path43;
                                        }
                                    }
                                }

                                break;
                            case 200:
                                Frame = -1;
                                Target = null;
                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.Chain:
                        Point3DList newPath = new();
                        i = 0;
                        j = 0;
                        k = 0;
                        while (true)
                        {
                            int count7 = Path.Count;
                            if (!(i < count7))
                            {
                                break;
                            }

                            if (Path[i].Z > 0)
                            {
                                if (Path[i].Z > 1)
                                {
                                    k = Path[i].Z;
                                }

                                Point3D? pathY = Path[i];
                                Point3D? pathX = Path[i];
                                Point3D? path = Path[j];
                                EffectPaths.MakeLightningPath(Path[j].X, path.Y, pathX.X, pathY.Y, list: newPath);
                                switch (k)
                                {
                                    case -1:
                                        int newPathCount = newPath.Count;
                                        int difference109 = TacticalArithmetic.Subtract(newPathCount, right: 1, procedure: "TfxHS.NewFrame");
                                        newPath[difference109].Z = 16;
                                        int difference110 = TacticalArithmetic.Subtract(newPath.Count, right: 1, procedure: "TfxHS.NewFrame");
                                        Frame = difference110;
                                        k = 0;
                                        break;
                                    case >= 2 and <= 16:
                                        int count8 = newPath.Count;
                                        int difference111 = TacticalArithmetic.Subtract(count8, right: 1, procedure: "TfxHS.NewFrame");
                                        int difference112 = TacticalArithmetic.Subtract(k, right: 1, procedure: "TfxHS.NewFrame");
                                        newPath[difference111].Z = difference112;
                                        int difference113 = TacticalArithmetic.Subtract(newPath.Count, right: 1, procedure: "TfxHS.NewFrame");
                                        Frame = difference113;
                                        k = k == 2 ? -1 : 0;

                                        break;
                                    default:
                                        break;
                                }

                                j = i;
                            }

                            TacticalArithmetic.AddTo(ref i, amount: 1, procedure: "TfxHS.NewFrame");
                        }

                        Path.Dispose();
                        Path = newPath;
                        int count22 = Path.Count;
                        int difference114 = TacticalArithmetic.Subtract(count22, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference114)
                        {
                            int difference115 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference115;
                            if (Path[Frame].Z <= 1)
                            {
                                Done = true;
                            }
                        }

                        if (Path[Frame].Z == 15)
                        {
                            if (engine.CombatMap.PlaySounds)
                            {
                                _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                            }

                            Point3D? pathY = Path[Frame];
                            Point3D? pathZ = Path[Frame];
                            int difference116 = TacticalArithmetic.Subtract(pathY.Y, right: pathZ.Z, procedure: "TfxHS.NewFrame");
                            HexGeometry.PixelToHex(Path[Frame].X, vertical: difference116, out i, out j);
                            engine.CombatMap.MakeVisible(i, j, 0, radius: 3);
                        }

                        break;
                    case BattleEffectType.Touch:
                    case BattleEffectType.Effect:
                        if (Frame == 0 && engine.CombatMap.PlaySounds && AbilityIndex == AbilityId.SelfDestruct)
                        {
                            _ = engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary.Play(0);
                        }

                        sequence = AbilityIndex == AbilityId.SpellCasting
                            ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastImages.GetImageSequence(0)
                            : engine.GamePack.AbilityControl[AbilityIndex].ImageSequences.GetImageSequence(0);

                        if (sequence is not null)
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            int difference117 = TacticalArithmetic.Subtract(totalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                            if (Frame >= difference117)
                            {
                                if (engine.CombatMap.PlaySounds)
                                {
                                    _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                                }

                                int difference118 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference118;
                                Done = true;
                            }
                        }
                        else
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.SacredWrath:
                        sequence = AbilityIndex == AbilityId.SpellCasting
                            ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastImages.GetImageSequence(1)
                            : engine.GamePack.AbilityControl[AbilityIndex].ImageSequences.GetImageSequence(1);

                        if (sequence is null)
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.FBExplosion:
                        sequence = engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastImages.GetImageSequence(1);
                        if (sequence is not null)
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            int difference119 = TacticalArithmetic.Subtract(totalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                            if (Frame >= difference119)
                            {
                                int difference120 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference120;
                                Done = true;
                            }
                        }
                        else
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.ScreenNESW:
                        if (Frame == 0)
                        {
                            if (Path[0].X == 0)
                            {
                                Point3DList path44 = Path;
                                path44[0].X = 100;
                                Path = path44;
                                int random = DelphiRandom.Random(50);
                                Point3DList path45 = Path;
                                path45[0].Y = random;
                                Path = path45;
                            }
                            else
                            {
                                int random = DelphiRandom.Random(50);
                                Point3DList path46 = Path;
                                int sum87 = TacticalArithmetic.Add(random, right: 50, procedure: "TfxHS.NewFrame");
                                path46[0].X = sum87;
                                Path = path46;
                                Point3DList path47 = Path;
                                path47[0].Y = 0;
                                Path = path47;
                            }
                        }
                        else
                        {
                            Point3D? pathX = Path[0];
                            {
                                int held2 = pathX.X;
                                pathX.X = unchecked(held2 - 3);
                                _ = TacticalArithmetic.Subtract(held2, right: 3, procedure: "TfxHS.NewFrame");
                            }
                            Point3D? pathY = Path[0];
                            {
                                int held3 = pathY.Y;
                                pathY.Y = unchecked(held3 + 3);
                                _ = TacticalArithmetic.Add(held3, right: 3, procedure: "TfxHS.NewFrame");
                            }
                            if (Path[0].X < 0)
                            {
                                Frame = -1;
                            }
                            else
                            {
                                if (Path[0].Y > 100)
                                {
                                    Frame = -1;
                                }
                            }
                        }

                        break;
                    case BattleEffectType.DamLightning:
                    case BattleEffectType.DamFire:
                    case BattleEffectType.DamPoison:
                    case BattleEffectType.DamMagic:
                    case BattleEffectType.DamHoly:
                    case BattleEffectType.DamDeath:
                    case BattleEffectType.DamCold:
                    case BattleEffectType.GeyserWater:
                    case BattleEffectType.Frost:
                    case BattleEffectType.SacFire:
                        int count23 = Path.Count;
                        int difference121 = TacticalArithmetic.Subtract(count23, right: 1, procedure: "TfxHS.NewFrame");
                        if (Frame >= difference121)
                        {
                            int difference122 = TacticalArithmetic.Subtract(Path.Count, right: 1, procedure: "TfxHS.NewFrame");
                            Frame = difference122;
                            Done = true;
                        }

                        break;
                    case BattleEffectType.WallSmoke:
                        sequence = engine.GamePack.ImageSequences.GetImageSequence(5);
                        if (sequence is null)
                        {
                            Frame = -1;
                        }
                        else
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            if (Frame >= totalSequenceFrames)
                            {
                                int difference123 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference123;
                                Done = true;
                            }
                        }

                        break;
                    case BattleEffectType.HitGround:
                        sequence = engine.GamePack.ImageSequences.GetImageSequence(9);
                        if (sequence is null)
                        {
                            Frame = -1;
                        }
                        else
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            if (Frame >= totalSequenceFrames)
                            {
                                int difference124 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference124;
                                Done = true;
                            }
                        }

                        break;
                    case BattleEffectType.HitWater:
                        sequence = engine.GamePack.ImageSequences.GetImageSequence(10);
                        if (sequence is null)
                        {
                            Frame = -1;
                        }
                        else
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            if (Frame >= totalSequenceFrames)
                            {
                                int difference125 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference125;
                                Done = true;
                            }
                        }

                        break;
                    case BattleEffectType.Blood:
                        Point3D? pathZ2 = Path[0];
                        sequence = engine.GamePack.ImageSequences.GetImageSequence(pathZ2.Z);
                        if (sequence is null)
                        {
                            Frame = -1;
                        }
                        else
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            int difference126 = TacticalArithmetic.Subtract(totalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                            if (Frame >= difference126)
                            {
                                int difference127 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference127;
                                Done = true;
                            }
                        }

                        break;
                    case BattleEffectType.Tremors:
                        switch (Frame)
                        {
                            case 0:
                                Point3D xyz = new();
                                Path.Add(xyz);
                                Point3DList path48 = Path;
                                path48[0].X = engine.CombatMap.ViewPixelX;
                                Path = path48;
                                Point3DList path49 = Path;
                                path49[0].Y = engine.CombatMap.ViewPixelY;
                                Path = path49;
                                break;
                            case >= 1 and <= 29:
                                Point3D? pathY = Path[0];
                                int random = PresentationRandom.Draw(Frame / 3);
                                Point3D? pathX = Path[0];
                                int random2 = PresentationRandom.Draw(Frame / 3);
                                int sum89 = TacticalArithmetic.Add(pathY.Y, right: random, procedure: "TfxHS.NewFrame");
                                int difference129 = TacticalArithmetic.Subtract(sum89, right: Frame / 6, procedure: "TfxHS.NewFrame");
                                int sum88 = TacticalArithmetic.Add(pathX.X, right: random2, procedure: "TfxHS.NewFrame");
                                int difference128 = TacticalArithmetic.Subtract(sum88, right: Frame / 6, procedure: "TfxHS.NewFrame");
                                engine.CombatMap.ChangeViewTo(difference128, difference129, mapLevel: engine.CombatMap.ViewMapLevel);
                                break;
                            case >= 30 and <= 89:
                                Point3D? path = Path[0];
                                int random3 = PresentationRandom.Draw(10);
                                Point3D? path2 = Path[0];
                                int random4 = PresentationRandom.Draw(10);
                                int sum91 = TacticalArithmetic.Add(path.Y, right: random3, procedure: "TfxHS.NewFrame");
                                int difference131 = TacticalArithmetic.Subtract(sum91, right: 5, procedure: "TfxHS.NewFrame");
                                int sum90 = TacticalArithmetic.Add(path2.X, right: random4, procedure: "TfxHS.NewFrame");
                                int difference130 = TacticalArithmetic.Subtract(sum90, right: 5, procedure: "TfxHS.NewFrame");
                                engine.CombatMap.ChangeViewTo(difference130, difference131, mapLevel: engine.CombatMap.ViewMapLevel);
                                break;
                            case >= 90 and <= 119:
                                Point3D? path3 = Path[0];
                                int difference132 = TacticalArithmetic.Subtract(119, right: Frame, procedure: "TfxHS.NewFrame");
                                int random5 = PresentationRandom.Draw(difference132 / 3);
                                Point3D? path4 = Path[0];
                                int difference133 = TacticalArithmetic.Subtract(119, right: Frame, procedure: "TfxHS.NewFrame");
                                int random6 = PresentationRandom.Draw(difference133 / 3);
                                int sum93 = TacticalArithmetic.Add(path3.Y, right: random5, procedure: "TfxHS.NewFrame");
                                int difference136 = TacticalArithmetic.Subtract(119, right: Frame, procedure: "TfxHS.NewFrame");
                                int difference137 = TacticalArithmetic.Subtract(sum93, right: difference136 / 6, procedure: "TfxHS.NewFrame");
                                int sum92 = TacticalArithmetic.Add(path4.X, right: random6, procedure: "TfxHS.NewFrame");
                                int difference134 = TacticalArithmetic.Subtract(119, right: Frame, procedure: "TfxHS.NewFrame");
                                int difference135 = TacticalArithmetic.Subtract(sum92, right: difference134 / 6, procedure: "TfxHS.NewFrame");
                                engine.CombatMap.ChangeViewTo(difference135, difference137, mapLevel: engine.CombatMap.ViewMapLevel);
                                break;
                            case 120:
                                Frame = -1;
                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.Cloud:
                        switch (Frame)
                        {
                            case 250:
                                Frame = -1;
                                break;
                            case >= 1 and <= 149:
                                MakeCloud(Frame, radius: Frame);
                                break;
                            case >= 150 and <= 199:
                                MakeCloud(150, radius: 150);
                                break;
                            case >= 200 and <= 249:
                                int difference138 = TacticalArithmetic.Subtract(250, right: Frame, procedure: "TfxHS.NewFrame");
                                int product8 = TacticalArithmetic.Multiply(difference138, right: 3, procedure: "TfxHS.NewFrame");
                                MakeCloud(product8, radius: 150);
                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.CloudPuff:
                        sequence = AbilityIndex == AbilityId.SpellCasting
                            ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastImages.GetImageSequence(0)
                            : engine.GamePack.AbilityControl[AbilityIndex].ImageSequences.GetImageSequence(0);

                        if (sequence is not null)
                        {
                            int totalSequenceFrames = sequence.TotalSequenceFrames;
                            int difference139 = TacticalArithmetic.Subtract(totalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                            if (Frame >= difference139)
                            {
                                int difference140 = TacticalArithmetic.Subtract(sequence.TotalSequenceFrames, right: 1, procedure: "TfxHS.NewFrame");
                                Frame = difference140;
                                Done = true;
                            }
                        }
                        else
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.HighPrayer:
                        switch (Frame)
                        {
                            case 0:
                            case 5:
                            case 10:
                            case 15:
                            case 20:
                            case 25:
                            case 30:
                            case 35:
                            case 40:
                            case 45:
                            case 50:
                            case 55:
                            case 60:
                            case 65:
                            case 70:
                            case 75:
                            case 80:
                            case 85:
                            case 90:
                            case 95:
                                {
                                    i = 0;
                                    int difference141 = TacticalArithmetic.Subtract(engine.CombatMap.Combat.CombatData.GetCount(), right: 1, procedure: "TfxHS.NewFrame");
                                    int last = difference141;
                                    for (; i <= last; i += 1)
                                    {
                                        // The effect names one unit of the side that it helps.
                                        CombatMap engineCombatMap = engine.CombatMap;
                                        if (engineCombatMap.Combat.CombatData.GetObjects(i) is CombatUnit && engineCombatMap.Combat.CombatData.GetObjects(i).GetEnabled() && engineCombatMap.Combat.CombatData.GetObjects(i).CombatPlayer == Target!.CombatPlayer)
                                        {
                                            effect = engineCombatMap.AddEffect(BattleEffectType.GeyserWater);
                                            int hexY = engineCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i).UnitHexSprite.HexY;
                                            HexGeometry.HexToPixel(engineCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i).UnitHexSprite.HexX, hexY, out j, out k);
                                            int sum94 = TacticalArithmetic.Add(PresentationRandom.Draw(20), right: j, procedure: "TfxHS.NewFrame");
                                            int sum95 = TacticalArithmetic.Add(sum94, right: 6, procedure: "TfxHS.NewFrame");
                                            j = sum95;
                                            int sum96 = TacticalArithmetic.Add(PresentationRandom.Draw(20), right: k, procedure: "TfxHS.NewFrame");
                                            int sum97 = TacticalArithmetic.Add(sum96, right: 6, procedure: "TfxHS.NewFrame");
                                            k = sum97;
                                            Point3DList path50 = effect.Path;
                                            int difference142 = TacticalArithmetic.Subtract(k, right: 100, procedure: "TfxHS.NewFrame");
                                            EffectPaths.MakeLinePath(j, difference142, j, k, steps: 50, list: path50);
                                            effect.Path = path50;
                                            effect.AbilityIndex = AbilityIndex;
                                            effect.SpellIndex = SpellIndex;
                                        }
                                    }
                                }

                                break;
                            case 100:
                                {
                                    i = 0;
                                    CombatMap subtractCombatMap = engine.CombatMap;
                                    int difference143 = TacticalArithmetic.Subtract(subtractCombatMap.Combat.CombatData.GetCount(), right: 1, procedure: "TfxHS.NewFrame");
                                    int last = difference143;
                                    for (; i <= last; i += 1)
                                    {
                                        // The effect names one unit of the side that it helps.
                                        if (subtractCombatMap.Combat.CombatData.GetObjects(i) is CombatUnit && subtractCombatMap.Combat.CombatData.GetObjects(i).GetEnabled() && subtractCombatMap.Combat.CombatData.GetObjects(i).CombatPlayer == Target!.CombatPlayer)
                                        {
                                            effect = subtractCombatMap.AddEffect(BattleEffectType.PrayerGlow);
                                            int hexY = subtractCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i).UnitHexSprite.HexY;
                                            HexGeometry.HexToPixel(subtractCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i).UnitHexSprite.HexX, hexY, out j, out k);
                                            Point3D xyz = new();
                                            effect.Path.Add(xyz);
                                            Point3DList path51 = effect.Path;
                                            int sum98 = TacticalArithmetic.Add(j, right: 16, procedure: "TfxHS.NewFrame");
                                            path51[0].X = sum98;
                                            effect.Path = path51;
                                            Point3DList path52 = effect.Path;
                                            int sum99 = TacticalArithmetic.Add(k, right: 16, procedure: "TfxHS.NewFrame");
                                            path52[0].Y = sum99;
                                            effect.Path = path52;
                                            effect.AbilityIndex = AbilityIndex;
                                            effect.SpellIndex = SpellIndex;
                                            effect.Target = subtractCombatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i);
                                        }
                                    }
                                }

                                Frame = -1;
                                Target = null;
                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.Resurrect:
                        if (Frame is 100)
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.DecayLeg:
                        int count24 = Path.Count;
                        if (Frame >= count24)
                        {
                            Frame = -1;
                        }

                        break;
                    case BattleEffectType.Geyser:
                        switch (Frame)
                        {
                            case 150:
                                Frame = -1;
                                if (Target is not null && Target.GetEnabled())
                                {
                                    if (engine.CombatMap.PlaySounds)
                                    {
                                        _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(1);
                                    }

                                    Target.UnitHexSprite.OffsetY = 0;
                                    Target.UnitHexSprite.Busy = false;
                                }

                                if (Target is not null && Target.Troop.GetMoveTypes().Contains(MoveTypes.Flying))
                                {
                                    Target = null;
                                }

                                break;
                            case >= 0 and <= 99:
                                if (engine.CombatMap.PlaySounds && Frame % 30 == 29)
                                {
                                    _ = (AbilityIndex == AbilityId.SpellCasting ? engine.GamePack.SpellControl[SpellId.FromRawOrNull(SpellIndex)].CastSounds : engine.GamePack.AbilityControl[AbilityIndex].SfxLibrary).Play(0);
                                }

                                if (Target is not null && Target.GetEnabled())
                                {
                                    int random = PresentationRandom.Draw(2);
                                    int product9 = TacticalArithmetic.Multiply(Frame, right: 3, procedure: "TfxHS.NewFrame");
                                    int difference144 = TacticalArithmetic.Subtract(0, right: product9 / 2, procedure: "TfxHS.NewFrame");
                                    int sum100 = TacticalArithmetic.Add(random, right: difference144, procedure: "TfxHS.NewFrame");
                                    int difference145 = TacticalArithmetic.Subtract(sum100, right: 1, procedure: "TfxHS.NewFrame");
                                    Target.UnitHexSprite.OffsetY = difference145;
                                    Target.UnitHexSprite.Busy = true;
                                }

                                int sum101 = TacticalArithmetic.Add(DelphiRandom.Random(6), right: 20, procedure: "TfxHS.NewFrame");
                                j = sum101;
                                {
                                    i = 1;
                                    int difference146 = TacticalArithmetic.Subtract(j, right: 1, procedure: "TfxHS.NewFrame");
                                    int last = difference146;
                                    for (; i <= last; i += 1)
                                    {
                                        effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                                        effect.AbilityIndex = AbilityIndex;
                                        effect.SpellIndex = SpellIndex;
                                        int sum102 = TacticalArithmetic.Add(PresentationRandom.Draw(10), right: 10, procedure: "TfxHS.NewFrame");
                                        speed = (float)((double)sum102 / 10);
                                        gravity = (float)0.5;
                                        int product10 = TacticalArithmetic.Multiply(Frame, right: 3, procedure: "TfxHS.NewFrame");
                                        vz = (float)((double)(DelphiRandom.Random(50) + (product10 * 0.5)) / 10);
                                        z = 0;
                                        Point3D? path = Path[0];
                                        Point3DList path53 = effect.Path;
                                        int product11 = TacticalArithmetic.Multiply(i, right: 360, procedure: "TfxHS.NewFrame");
                                        EffectPaths.MakeArcPath(Path[0].X, path.Y, angle: product11 / j, ref z, speed, ref vz, gravity, list: path53);
                                        effect.Path = path53;
                                    }
                                }

                                break;
                            case >= 125 and <= 149:
                                if (Target is not null && Target.GetEnabled())
                                {
                                    int difference147 = TacticalArithmetic.Subtract(Frame, right: 150, procedure: "TfxHS.NewFrame");
                                    int product12 = TacticalArithmetic.Multiply(difference147, right: 6, procedure: "TfxHS.NewFrame");
                                    Target.UnitHexSprite.OffsetY = product12;
                                    int sum103 = TacticalArithmetic.Add(Frame % 6, right: 1, procedure: "TfxHS.NewFrame");
                                    Target.UnitHexSprite.SetDirection(sum103.TruncateToByte());
                                }

                                break;
                            default:
                                break;
                        }

                        break;
                    case BattleEffectType.SWComet:
                        break;
                    case BattleEffectType.None:
                    case BattleEffectType.Dispel:
                    case BattleEffectType.BreathDam:
                    default:
                        Frame = -1;
                        break;
                }
            }

            if (Frame == -1)
            {
                Done = true;
            }
        }
        catch (Exception error)
        {
            // A checked overflow keeps its warning and the effect keeps running (deviations.md section 130).
            // Any other failure finishes the effect. NewFrame draws the rules random stream.
            if (error is TacticalArithmeticOverflowException)
            {
                HostLog.Warning(RtlHost.Logger, text: error.Message);
            }
            else
            {
                Done = true;
                InputFault.MarkStateUnknown();
                if (!DrawFault.Record(error, itemKind: nameof(BattleEffectSprite)))
                {
                    throw;
                }
            }
        }
    }
}

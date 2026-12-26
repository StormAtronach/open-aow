// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.Magic.Spells;
using Aow.Rtl;
using static Aow.Rtl.DelphiRounding;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.Draw;

// { Interface declaration run owned by P2. }
// FFinished, Frame, FX, FY, Layer, Path, EffectType
public sealed class WorldEffectHexSprite(CustomNode? owner) : FixedVisibleHexSprite(owner)
{

    public bool Done { get; private set; }
    public int Frame { get; set; } = -1;
    public int X { get; set; }
    public int Y { get; set; }
    public int Layer { get; set; }

    public Point3DList Path { get; private set; } = new Point3DList();

    public WorldEffectType EffectType { get; set; }

    // Army.PAS:5334
    public override void Dispose()
    {
        Path.Dispose();
        base.Dispose();
    }

    // Army.PAS:5353
    public override int GetShowPriority() => 1_811_939_328;

    // Army.PAS:5524
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        LockedSurface lockedSurfaceValue = lockedSurface;
        ImageSequence? sequence;
        int frame;
        void ShowGlobal(bool shadow, bool inverse)
        {
            int count = Path.Count;
            int brightness = 100 - (Frame * 100 / count) - FrameFixtureInputs.ShimmerOffset(this, Frame);
            if (brightness < 0)
            {
                brightness = 0;
            }

            if (shadow)
            {
                brightness += 20;
            }

            if (brightness > 100)
            {
                brightness = 100;
            }

            while (sequence is not null)
            {
                // { Original uses the instance address as the animation phase. }
                frame = sequence.GetUnloopedFrameIndex(FrameFixtureInputs.PhaseModulo(this, divisor: 3));
                if (frame != -1)
                {
                    if (shadow)
                    {
                        if (ImageDraw.Optional(sequence.ImageLibrary, index: frame) is { } drawnImage)
                        {
                            Point3D point = Path[Frame];
                            Point3D fPathItem = Path[Frame];
                            Point3D xyz = Path[Frame];
                            drawnImage.ShowBlended(xyz.X + (lockedSurfaceValue.Width * X / 100) + sequence.OffsetX, point.Y + (lockedSurfaceValue.Height * Y / 100) + sequence.OffsetY - fPathItem.Z, lockedSurface: lockedSurfaceValue, table: GraphicsState.ShadowBlendTable.LookupTables[brightness]);
                        }
                    }
                    else
                    {
                        if (inverse)
                        {
                            if (ImageDraw.Optional(sequence.ImageLibrary, index: frame) is { } drawnImage)
                            {
                                Point3D item = Path[Frame];
                                Point3D fPathItem = Path[Frame];
                                Point3D item2 = Path[Frame];
                                drawnImage.ShowBlended(item2.X + (lockedSurfaceValue.Width * X / 100) + sequence.OffsetX, item.Y + (lockedSurfaceValue.Height * Y / 100) + sequence.OffsetY - fPathItem.Z, lockedSurface: lockedSurfaceValue, table: GraphicsState.IntensityBlendTable.LookupTables[100 - brightness]);
                            }
                        }
                        else
                        {
                            if (ImageDraw.Optional(sequence.ImageLibrary, index: frame) is { } drawnImage)
                            {
                                Point3D item = Path[Frame];
                                Point3D fPathItem = Path[Frame];
                                Point3D item2 = Path[Frame];
                                drawnImage.ShowBlended(item2.X + (lockedSurfaceValue.Width * X / 100) + sequence.OffsetX, item.Y + (lockedSurfaceValue.Height * Y / 100) + sequence.OffsetY - fPathItem.Z, lockedSurface: lockedSurfaceValue, table: GraphicsState.IntensityBlendTable.LookupTables[brightness]);
                            }
                        }
                    }
                }

                sequence = sequence.Next;
            }
        }

        void ShowLocal(bool shadow)
        {
            int count = Path.Count;
            int brightness = 100 - (Frame * 100 / count) - FrameFixtureInputs.ShimmerOffset(this, Frame);
            if (brightness < 0)
            {
                brightness = 0;
            }

            if (shadow)
            {
                brightness += 20;
            }

            if (brightness > 100)
            {
                brightness = 100;
            }

            while (sequence is not null)
            {
                frame = sequence.GetUnloopedFrameIndex(FrameFixtureInputs.PhaseModulo(this, divisor: 3));
                if (frame != -1)
                {
                    if (shadow)
                    {
                        if (ImageDraw.Optional(sequence.ImageLibrary, index: frame) is { } drawnImage)
                        {
                            Point3D item = Path[Frame];
                            Point3D fPathItem = Path[Frame];
                            Point3D item2 = Path[Frame];
                            drawnImage.ShowBlended(item2.X + sequence.OffsetX - pixelXSurface, item.Y + sequence.OffsetY - fPathItem.Z - pixelYSurface, lockedSurface: lockedSurfaceValue, table: GraphicsState.ShadowBlendTable.LookupTables[brightness]);
                        }
                    }
                    else
                    {
                        if (ImageDraw.Optional(sequence.ImageLibrary, index: frame) is { } drawnImage)
                        {
                            Point3D item = Path[Frame];
                            Point3D fPathItem = Path[Frame];
                            Point3D item2 = Path[Frame];
                            drawnImage.ShowBlended(item2.X + sequence.OffsetX - pixelXSurface, item.Y + sequence.OffsetY - fPathItem.Z - pixelYSurface, lockedSurface: lockedSurfaceValue, table: GraphicsState.IntensityBlendTable.LookupTables[brightness]);
                        }
                    }
                }

                sequence = sequence.Next;
            }
        }

        try
        {
            if (Frame >= 0)
            {
                GameEngine engine = GetEngine();
                switch (EffectType)
                {
                    case WorldEffectType.EMParticle:
                        sequence = engine.GamePack.SpellControl[SpellId.EarthMastery].CastImages.GetImageSequence(0);
                        ShowGlobal(false, inverse: false);
                        break;
                    case WorldEffectType.WMParticle:
                        sequence = engine.GamePack.SpellControl[SpellId.WaterMastery].CastImages.GetImageSequence(0);
                        ShowGlobal(false, inverse: false);
                        break;
                    case WorldEffectType.WMLParticle:
                        if (engine.StrategicMap.ViewMapLevel == Layer)
                        {
                            sequence = engine.GamePack.SpellControl[SpellId.Crusade].CastImages.GetImageSequence(1);
                            ShowLocal(false);
                        }

                        break;
                    case WorldEffectType.HatredParticle:
                        sequence = engine.GamePack.SpellControl[SpellId.Hatred].CastImages.GetImageSequence(0);
                        ShowGlobal(true, inverse: false);
                        break;
                    case WorldEffectType.TranqParticle:
                        sequence = engine.GamePack.SpellControl[SpellId.Harmony].CastImages.GetImageSequence(0);
                        ShowGlobal(false, inverse: false);
                        break;
                    case WorldEffectType.SWParticle:
                        sequence = engine.GamePack.SpellControl[SpellId.SpellWard].CastImages.GetImageSequence(1);
                        ShowGlobal(false, inverse: true);
                        break;
                    case WorldEffectType.SWBeamParticle:
                        sequence = engine.GamePack.SpellControl[SpellId.SpellWard].CastImages.GetImageSequence(1);
                        ShowGlobal(false, inverse: false);
                        break;
                    case WorldEffectType.Hatred:
                    case WorldEffectType.Crusade:
                    case WorldEffectType.WaterMastery:
                    case WorldEffectType.SpellWard:
                    case WorldEffectType.EarthMastery:
                    case WorldEffectType.Tranquility:
                    default:
                        break;
                }
            }
        }
        catch (Exception error)
        {
            if (!DrawFault.Record(error, itemKind: nameof(WorldEffectHexSprite)))
            {
                throw;
            }
        }
    }

    // Army.PAS:5340
    public override void Activate()
    {
        base.Activate();
        GetEngine().StrategicMap.FrameStarted += NewFrame;
        Frame = -1;
    }

    // Army.PAS:5347
    public override void Deactivate()
    {
        // The map can be gone before the effect goes. Then nothing calls the effect any more.
        FindEngine()?.StrategicMapOrNull?.FrameStarted -= NewFrame;
        base.Deactivate();
    }

    // Army.PAS:5358
    public void NewFrame(object? sender, EventArgs e)
    {
        try
        {
            Frame += 1;
            WorldEffectHexSprite effect;
            int count2;
            int radiusX;
            int radiusY;
            float gravity;
            float vz;
            float speed;
            float z;
            GameEngine engine = GetEngine();
            switch (EffectType)
            {
                case WorldEffectType.Hatred:
                    switch (Frame)
                    {
                        case >= 0 and <= 89:
                            if (Frame % 3 == 0)
                            {
                                radiusX = 200;
                                radiusY = 200;
                                for (int i = 0; i <= 29; i++)
                                {
                                    effect = engine.StrategicMap.AddEffect(WorldEffectType.HatredParticle);
                                    effect.X = 50;
                                    effect.Y = 50;
                                    radiusX = -radiusX;
                                    double pi = Math.PI;
                                    double sin = Math.Sin((double)(((i * 6) + (Frame * 4)) * pi) / 180);
                                    int random = PresentationRandom.Draw(10);
                                    int random2 = PresentationRandom.Draw(12);
                                    double mathPI = Math.PI;
                                    Point3DList path = effect.Path;
                                    EffectPaths.MakeLinePath(0, 0, Round((double)Math.Cos((double)((random2 + ((i * 12) + (Frame * 4))) * mathPI) / 180) * (radiusX + PresentationRandom.Draw(10))), Round((double)sin * (radiusY + random)) / 2, steps: 75, list: path);
                                    effect.Path = path;
                                }
                            }

                            break;
                        case 90:
                            Frame = -1;
                            break;
                        default:
                            break;
                    }

                    break;
                case WorldEffectType.Tranquility:
                    switch (Frame)
                    {
                        case >= 0 and <= 89:
                            if (Frame % 3 == 0)
                            {
                                radiusX = 200;
                                radiusY = 200;
                                for (int i = 0; i <= 29; i++)
                                {
                                    effect = engine.StrategicMap.AddEffect(WorldEffectType.TranqParticle);
                                    effect.X = 50;
                                    effect.Y = 50;
                                    radiusX = -radiusX;
                                    double pi = Math.PI;
                                    double sin = Math.Sin((double)(((i * 6) + (Frame * 4)) * pi) / 180);
                                    int random = PresentationRandom.Draw(10);
                                    int random2 = PresentationRandom.Draw(12);
                                    double mathPI = Math.PI;
                                    Point3DList path2 = effect.Path;
                                    EffectPaths.MakeLinePath(0, 0, Round((double)Math.Cos((double)((random2 + ((i * 12) + (Frame * 4))) * mathPI) / 180) * (radiusX + PresentationRandom.Draw(10))), Round((double)sin * (radiusY + random)) / 2, steps: 75, list: path2);
                                    effect.Path = path2;
                                }
                            }

                            break;
                        case 90:
                            Frame = -1;
                            break;
                        default:
                            break;
                    }

                    break;
                case WorldEffectType.Crusade:
                    switch (Frame)
                    {
                        case >= 0 and <= 74:
                            if (Frame % 3 == 0)
                            {
                                radiusX = 150;
                                radiusY = 150;
                                for (int i = 0; i <= 59; i++)
                                {
                                    effect = engine.StrategicMap.AddEffect(WorldEffectType.WMLParticle);
                                    effect.Layer = Layer;
                                    radiusX = -radiusX;
                                    double pi = Math.PI;
                                    double sin = Math.Sin((double)(((i * 6) + (Frame * 4)) * pi) / 180);
                                    int random = PresentationRandom.Draw(10);
                                    double mathPI = Math.PI;
                                    double cos = Math.Cos((double)(((i * 6) + (Frame * 4)) * mathPI) / 180);
                                    int random2 = PresentationRandom.Draw(10);
                                    Point3DList path3 = effect.Path;
                                    EffectPaths.MakeLinePath(X, Y, X + Round((double)cos * (radiusX + random2)), Y + (Round((double)sin * (radiusY + random)) / 2), steps: 50, list: path3);
                                    effect.Path = path3;
                                }
                            }

                            break;
                        case 75:
                            Frame = -1;
                            break;
                        default:
                            break;
                    }

                    break;
                case WorldEffectType.WaterMastery:
                    switch (Frame)
                    {
                        case >= 0 and <= 199:
                            if (Frame % 5 == 0)
                            {
                                _ = engine.GamePack.SpellControl[SpellId.WaterMastery].CastSounds.Play(1);
                                count2 = PresentationRandom.Draw(10) + 100;
                                for (int j = 0; j <= count2; j++)
                                {
                                    effect = engine.StrategicMap.AddEffect(WorldEffectType.WMParticle);
                                    effect.X = 50;
                                    effect.Y = 50;
                                    speed = (float)((PresentationRandom.Draw(50) + 50) * 0.1);
                                    gravity = (float)0.1;
                                    vz = (float)((PresentationRandom.Draw(5) + 5) * 0.1);
                                    z = 0;
                                    Point3DList path4 = effect.Path;
                                    EffectPaths.MakeArcPath(0, 0, angle: PresentationRandom.Draw(360), ref z, speed, ref vz, gravity, list: path4);
                                    effect.Path = path4;
                                }
                            }

                            {
                                for (int j = 0; j <= 1; j++)
                                {
                                    count2 = PresentationRandom.Draw(3) + 7;
                                    for (int i = 1; i <= count2 - 1; i++)
                                    {
                                        effect = engine.StrategicMap.AddEffect(WorldEffectType.WMParticle);
                                        double pi = Math.PI;
                                        effect.X = 50 + (Round((double)Math.Cos((double)((double)(Frame * 360 * 0.005) * pi) / 180) * Frame) / 4);
                                        double mathPI = Math.PI;
                                        effect.Y = 50 + (Round((double)Math.Sin((double)((double)(Frame * 360 * 0.005) * mathPI) / 180) * Frame) / 8);
                                        if (j == 1)
                                        {
                                            effect.X = 100 - effect.X;
                                            effect.Y = 100 - effect.Y;
                                        }

                                        speed = (float)((PresentationRandom.Draw(10) + 30) * 0.1);
                                        gravity = (float)0.5;
                                        vz = (float)((PresentationRandom.Draw(50) + (Frame / 2)) * 0.1);
                                        z = 0;
                                        Point3DList path5 = effect.Path;
                                        EffectPaths.MakeArcPath(0, 0, angle: i * 360 / count2, ref z, speed, ref vz, gravity, list: path5);
                                        effect.Path = path5;
                                    }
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
                case WorldEffectType.SpellWard:
                    switch (Frame)
                    {
                        case >= 0 and <= 14:
                            radiusX = 200;
                            radiusY = 200;
                            {
                                for (int i = 0; i <= 29; i++)
                                {
                                    effect = engine.StrategicMap.AddEffect(WorldEffectType.SWParticle);
                                    effect.X = 50;
                                    effect.Y = 50;
                                    radiusX = -radiusX;
                                    double pi = Math.PI;
                                    double sin = Math.Sin((double)(((i * 12) + (Frame * 5)) * pi) / 180);
                                    int random = PresentationRandom.Draw(10);
                                    double mathPI = Math.PI;
                                    Point3DList path6 = effect.Path;
                                    EffectPaths.MakeArcPathXY(Round((double)Math.Cos((double)(((i * 12) + (Frame * 5)) * mathPI) / 180) * (radiusX + PresentationRandom.Draw(10))).TruncateToInt16(), (Round((double)sin * (radiusY + random)) / 2).TruncateToInt16(), 0, -150, stepSize: 10, height: 100, list: path6);
                                    effect.Path = path6;
                                    for (int j = 0, last = effect.Path.Count - 1; j <= last; j++)
                                    {
                                        Point3D point = effect.Path[j];
                                        Point3DList path7 = effect.Path;
                                        path7[j].Z = -point.Z;
                                        effect.Path = path7;
                                    }
                                }
                            }

                            break;
                        default:
                            break;
                    }

                    switch (Frame)
                    {
                        case >= 15 and <= 44:
                            if (Frame % 5 == 0)
                            {
                                count2 = PresentationRandom.Draw(10) + 100;
                                for (int j = 0; j <= count2; j++)
                                {
                                    effect = engine.StrategicMap.AddEffect(WorldEffectType.SWBeamParticle);
                                    effect.X = 50;
                                    effect.Y = 50;
                                    speed = (float)((PresentationRandom.Draw(50) + 50) * 0.1);
                                    gravity = (float)0.1;
                                    vz = (float)((PresentationRandom.Draw(5) + 5) * 0.1);
                                    z = 0;
                                    Point3DList path8 = effect.Path;
                                    EffectPaths.MakeArcPath(0, -150, angle: PresentationRandom.Draw(360), ref z, speed, ref vz, gravity, list: path8);
                                    effect.Path = path8;
                                }
                            }

                            break;
                        case 120:
                            Frame = -1;
                            break;
                        default:
                            break;
                    }

                    break;
                case WorldEffectType.EarthMastery:
                    switch (Frame)
                    {
                        case >= 0 and <= 49:
                            {
                                for (int i = 0; i <= 29; i++)
                                {
                                    effect = engine.StrategicMap.AddEffect(WorldEffectType.EMParticle);
                                    radiusX = PresentationRandom.Draw(12);
                                    double pi = Math.PI;
                                    effect.X = Round((double)Math.Cos((double)(((i * 12) + radiusX) * pi) / 180) * Frame) + 50;
                                    double mathPI = Math.PI;
                                    effect.Y = (Round((double)Math.Sin((double)(((i * 12) + radiusX) * mathPI) / 180) * Frame) / 2) + 50;
                                    Point3DList path9 = effect.Path;
                                    EffectPaths.MakeLinePath(0, 0, 0, (Frame * 3) - 200, steps: 30, list: path9);
                                    effect.Path = path9;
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
                case WorldEffectType.WMParticle:
                case WorldEffectType.WMLParticle:
                case WorldEffectType.HatredParticle:
                case WorldEffectType.SWParticle:
                case WorldEffectType.SWBeamParticle:
                case WorldEffectType.EMParticle:
                case WorldEffectType.TranqParticle:
                    int count = Path.Count;
                    if (Frame >= count - 1)
                    {
                        Frame = Path.Count - 1;
                        Done = true;
                    }

                    break;
                default:
                    break;
            }

            if (Frame == -1)
            {
                Done = true;
            }
        }
        catch (Exception error)
        {
            // The dialog text is "Error during NewFrame" and the caption names the effect (deviations.md section 130).
            string caption = $"Error - WorldfxHS {((int)EffectType).ToString(CultureInfo.InvariantCulture)}";
            HostLog.CaughtFailureAtSite(Logger, error: error, text: caption);
            _ = MessageBox(0, text: "Error during NewFrame", caption: caption, flags: 0);
        }
    }
}

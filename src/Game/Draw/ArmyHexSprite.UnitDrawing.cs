#nullable disable warnings

using Aow.Game.Audio;
using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Draw;

public partial class ArmyHexSprite
{
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        GameEngine engine = GetEngine();
        if (Owner.FogCount != 0 || !engine.StrategicMap.FogEnabled)
        {
            if (Direction >= UnitGraphicsResource.Sequences.Count)
            {
                Assert(false, message: "Invalid Unit Index", file: @"D:\AoWDev\AoWE\inc\Army.PAS", line: 67_561);
            }

            HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
            pixelXSurface = pixelX - pixelXSurface;
            pixelYSurface = pixelY - pixelYSurface;
            ImageSequence? sequence;
            if (MoveStep != -1)
            {
                int deltaX = default;
                int deltaY = default;
                HexGeometry.HexNumberToPixel(Direction, ref deltaX, ref deltaY);
                if ((Status & 0b0001_0000) == 0)
                {
                    double part = (double)MoveStep / MoveSteps;
                    pixelXSurface += Round((double)part * deltaX);
                    pixelYSurface += Round((double)part * deltaY);
                }

                sequence = (Status & 0b1000) == 0
                    ? Direction == 0 ? UnitGraphicsResource.Sequences.List[9] : UnitGraphicsResource.Sequences.List[Direction + 5]
                    : Direction == 0 ? UnitGraphicsResource.Sequences.List[3] : UnitGraphicsResource.Sequences.List[Direction - 1];
            }
            else
            {
                sequence = Direction == 0 ? UnitGraphicsResource.Sequences.List[3] : UnitGraphicsResource.Sequences.List[Direction - 1];
            }

            int frame;
            if (!Army.Status.Contains(ArmyStatuses.Concealed))
            {
                StrategicMap strategicMap = engine.StrategicMap;
                if (strategicMap.Status.Contains(HexSpriteMapStatuses.Editting) || strategicMap.SeatedPlayer != Army.Player || Army.Units.Count != Army.ConcealedUnitsCount())
                {
                    while (sequence is not null)
                    {
                        frame = sequence.GetFrameIndex(engine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                        if (frame != -1)
                        {
                            ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(pixelXSurface + sequence.OffsetX, pixelYSurface + sequence.OffsetY + _unitYOffset, lockedSurface);
                        }

                        sequence = sequence.Next;
                    }

                    ShowEnchantments(pixelXSurface, pixelYSurface + _unitYOffset, lockedSurface);
                    if (!Army.Status.Contains(ArmyStatuses.Selected) || (engine.StrategicMap.Frame & 0b0110) != 0b0110)
                    {
                        if (FlagId == 32)
                        {
                            int count = Army.Units.Count;
                            ImageDraw.Required(engine.GamePack.FlagControl.Flags, index: count + 39).Show(pixelXSurface - 5, pixelYSurface - 12, lockedSurface);
                        }
                        else
                        {
                            int count = Army.Units.Count;
                            ImageDraw.Required(engine.GamePack.RaceResources.GetRaceResource(FlagId).ImageLibrary, index: count + 29).Show(pixelXSurface - 5, pixelYSurface - 12, lockedSurface);
                            if (Army.Status.Contains(ArmyStatuses.ShowCrown))
                            {
                                ImageDraw.Required(engine.GamePack.FlagControl.Flags, index: FlagId + 80).Show(pixelXSurface - 5, pixelYSurface - 14, lockedSurface);
                            }
                        }
                    }
                }
                else
                {
                    while (sequence is not null)
                    {
                        frame = sequence.GetFrameIndex(engine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                        if (frame != -1)
                        {
                            ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(pixelXSurface + sequence.OffsetX, pixelYSurface + sequence.OffsetY + _unitYOffset, lockedSurface);
                        }

                        sequence = sequence.Next;
                    }

                    ShowEnchantments(pixelXSurface, pixelYSurface + _unitYOffset, lockedSurface);
                    if (Army.Status.Contains(ArmyStatuses.Selected))
                    {
                        if ((engine.StrategicMap.Frame & 0b0110) != 0b0110)
                        {
                            if (FlagId != 32)
                            {
                                int count = Army.Units.Count;
                                ImageDraw.Required(engine.GamePack.RaceResources.GetRaceResource(FlagId).ImageLibrary, index: count + 29).ShowBlended(pixelXSurface - 5, pixelYSurface - 12, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[50]);
                                if (Army.Status.Contains(ArmyStatuses.ShowCrown))
                                {
                                    ImageDraw.Required(engine.GamePack.FlagControl.Flags, index: FlagId + 80).Show(pixelXSurface - 5, pixelYSurface - 14, lockedSurface);
                                }
                            }
                            else
                            {
                                int count = Army.Units.Count;
                                ImageDraw.Required(engine.GamePack.FlagControl.Flags, index: count + 39).ShowBlended(pixelXSurface - 5, pixelYSurface - 12, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[50]);
                            }
                        }
                    }
                    else
                    {
                        if (FlagId != 32)
                        {
                            int count = Army.Units.Count;
                            ImageDraw.Required(engine.GamePack.RaceResources.GetRaceResource(FlagId).ImageLibrary, index: count + 29).ShowBlended(pixelXSurface - 5, pixelYSurface - 12, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[Math.Abs(((engine.StrategicMap.Frame << 2) % 60) - 30) + 40]);
                            if (Army.Status.Contains(ArmyStatuses.ShowCrown))
                            {
                                ImageDraw.Required(engine.GamePack.FlagControl.Flags, index: FlagId + 80).Show(pixelXSurface - 5, pixelYSurface - 14, lockedSurface);
                            }
                        }
                        else
                        {
                            int count = Army.Units.Count;
                            ImageDraw.Required(engine.GamePack.FlagControl.Flags, index: count + 39).ShowBlended(pixelXSurface - 5, pixelYSurface - 12, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[Math.Abs(((engine.StrategicMap.Frame << 2) % 60) - 30) + 40]);
                        }
                    }
                }
            }
            else
            {
                if (!Army.Status.Contains(ArmyStatuses.FullyConcealed))
                {
                    while (sequence is not null)
                    {
                        frame = sequence.GetFrameIndex(engine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                        if (frame != -1)
                        {
                            ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(pixelXSurface + sequence.OffsetX, pixelYSurface + sequence.OffsetY + _unitYOffset, lockedSurface);
                        }

                        sequence = sequence.Next;
                    }

                    if (!Army.Status.Contains(ArmyStatuses.Selected) || (engine.StrategicMap.Frame & 0b0110) != 0b0110)
                    {
                        if (FlagId == 32)
                        {
                            int count = Army.Units.Count;
                            int concealedUnitsCount = Army.ConcealedUnitsCount();
                            ImageDraw.Required(engine.GamePack.FlagControl.Flags, index: count - concealedUnitsCount + 39).Show(pixelXSurface - 5, pixelYSurface - 12, lockedSurface);
                        }
                        else
                        {
                            int count = Army.Units.Count;
                            int concealedUnitsCount = Army.ConcealedUnitsCount();
                            ImageDraw.Required(engine.GamePack.RaceResources.GetRaceResource(FlagId).ImageLibrary, index: count - concealedUnitsCount + 29).Show(pixelXSurface - 5, pixelYSurface - 12, lockedSurface);
                            if (Army.Status.Contains(ArmyStatuses.ShowCrown))
                            {
                                ImageDraw.Required(engine.GamePack.FlagControl.Flags, index: FlagId + 80).Show(pixelXSurface - 5, pixelYSurface - 14, lockedSurface);
                            }
                        }
                    }
                }
            }
        }
    }

    public override void ShowShadow(int x, int y, in LockedSurface lockedSurface)
    {
        GameEngine engine = GetEngine();
        if ((Owner.FogCount != 0 || !engine.StrategicMap.FogEnabled) && !Army.Status.Contains(ArmyStatuses.FullyConcealed))
        {
            HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
            x = pixelX - x;
            y = pixelY - y;
            if (MoveStep != -1)
            {
                int deltaX = default;
                int deltaY = default;
                HexGeometry.HexNumberToPixel(Direction, ref deltaX, ref deltaY);
                if ((Status & 0b0001_0000) == 0)
                {
                    int moveSteps = GetMoveSteps();
                    float part = (float)((double)MoveStep / moveSteps);
                    x += Round((double)part * deltaX);
                    y += Round((double)part * deltaY);
                }
            }

            ImageSequence? sequence = Direction == 0
                ? UnitGraphicsResource.Sequences.GetImageSequence(27)
                : UnitGraphicsResource.Sequences.GetImageSequence(Direction + 23);

            while (sequence is not null)
            {
                int frame = sequence.GetFrameIndex(engine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(x + sequence.OffsetX, y + sequence.OffsetY, lockedSurface);
                sequence = sequence.Next;
            }
        }
    }

    public void PlayMoveSfx()
    {
        if (MoveStep != -1 && (Status & 0b1000) == 0)
        {
            ImageSequence? sequence = Direction == 0 ? UnitGraphicsResource.Sequences.List[9] : UnitGraphicsResource.Sequences.List[Direction + 5];

            if (sequence is not null)
            {
                GameEngine engine = GetEngine();
                if (HeadlessHooks.MoveSfxOpportunity is { } moveSfxOpportunity)
                {
                    try
                    {
                        StrategicMap currentMap = engine.StrategicMap;
                        moveSfxOpportunity(
                            PlayerIdExtensions.ToOriginal(currentMap.SeatedPlayer),
                            viewHexX: currentMap.ViewHexX,
                            viewHexY: currentMap.ViewHexY,
                            viewWidthHex: currentMap.ViewWidthHex,
                            viewHeightHex: currentMap.ViewHeightHex,
                            viewMapLevel: currentMap.ViewMapLevel);
                    }
                    catch (Exception error)
                    {
                        HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                    }
                }

                int frame = sequence.GetFrameIndex(engine.StrategicMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                if (sequence.SpeedCount == sequence.SequenceSpeed)
                {
                    int sfxId = frame % 100;
                    SfxSequence? sfxSequence = UnitGraphicsResource.SfxLibraries[1].Find(sfxId);
                    int childCount = sfxSequence?.Count ?? 0;
                    _ = sfxSequence?.Play();
                    if (HeadlessHooks.MoveSfxPlayed is { } moveSfxPlayed)
                    {
                        try
                        {
                            // The draw is SoundRandom.Pick inside Play, and it runs only for a sequence that holds children.
                            // Headless audio returns no sample after that draw, so the hook reports the child count.
                            moveSfxPlayed(sfxId, childCount: childCount);
                        }
                        catch (Exception error)
                        {
                            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                        }
                    }
                }
            }
        }
    }
}

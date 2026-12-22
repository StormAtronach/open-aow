#nullable disable warnings
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Host;

using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Magic.Abilities;

public partial class Troop
{
    public virtual int Show(int X, int Y, in LockedSurface lockedSurface, in UnitShowInfo info)
    {
        int result = 0;
        int resourceIndex = UnitGraphicsResourceIndex;
        _ = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(resourceIndex).AddRef();
        if (info.Animation != UnitAnimation.None)
        {
            GamePack gamePack = GetEngine().GamePack;
            ImageSequence? sequence = gamePack.UnitGraphicsResources.GetUnitGraphicsResource(resourceIndex).Sequences.List[((int)info.Animation * 6) + info.Direction - 1];
            if (sequence is not null)
            {
                int frame;
                if (!info.Looped)
                {
                    int totalFrames = sequence.TotalSequenceFrames;
                    frame = sequence.GetUnloopedFrameIndex(info.Frame);
                    if (frame >= 0)
                    {
                        ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(X + sequence.OffsetX + 16, Y + sequence.OffsetY + 20, lockedSurface);
                    }
                    else
                    {
                        gamePack.UnitGraphicsResources.GetUnitGraphicsResource(resourceIndex).Show(info.Direction, X + sequence.OffsetX + 16, Y + sequence.OffsetY + 20, lockedSurface);
                    }

                    if (totalFrames - info.Frame > result)
                    {
                        result = totalFrames - info.Frame;
                    }
                }
                else
                {
                    frame = sequence.GetFrameIndex(info.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                    if (frame >= 0)
                    {
                        ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(X + sequence.OffsetX + 16, Y + sequence.OffsetY + 20, lockedSurface);
                    }

                    result = 1;
                }

                sequence = sequence.Next;
                while (sequence is not null)
                {
                    frame = sequence.GetFrameIndex(info.Frame, offset: 0);
                    if (frame >= 0)
                    {
                        ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(X + sequence.OffsetX + 16, Y + sequence.OffsetY + 20, lockedSurface);
                    }

                    sequence = sequence.Next;
                }
            }
            else
            {
                result = -1;
            }
        }
        else
        {
            result = -1;
        }

        if (GetAbilityEnabled(AbilityId.Poisoned))
        {
            if (info.Looped)
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Poisoned].ImageSequences.ShowLooped(0, X + 32, Y + 32, GetEngine().StrategicMap.Frame, lockedSurface);
            }
            else
            {
                _ = GetEngine().GamePack.AbilityControl[AbilityId.Poisoned].ImageSequences.Show(0, X + 32, Y + 32, frame: 4, lockedSurface);
            }
        }

        if (GetAbilityEnabled(AbilityId.Vertigo))
        {
            if (info.Looped)
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Vertigo].ImageSequences.ShowLooped(0, X + 32, Y + 32, GetEngine().StrategicMap.Frame, lockedSurface);
            }
            else
            {
                _ = GetEngine().GamePack.AbilityControl[AbilityId.Vertigo].ImageSequences.Show(0, X + 32, Y + 32, frame: 4, lockedSurface);
            }
        }

        if (GetAbilityEnabled(AbilityId.Cursed))
        {
            if (info.Looped)
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Cursed].ImageSequences.ShowLooped(0, X + 32, Y + 32, GetEngine().StrategicMap.Frame, lockedSurface);
            }
            else
            {
                _ = GetEngine().GamePack.AbilityControl[AbilityId.Cursed].ImageSequences.Show(0, X + 32, Y + 32, frame: 4, lockedSurface);
            }
        }

        if (info.Overlays.Contains(UnitOverlayModes.HitPoints))
        {
            int hitPointsToHitPercent = HitChance.HitPointsToHitPercent(hits: GetHits(), hitPoints: GetHitPoints()).TruncateToByte();
            HitChance.ShowHitPercent(X, Y, surface: lockedSurface, percent: hitPointsToHitPercent, engine: GetEngine()!);
        }

        if (info.Overlays.Contains(UnitOverlayModes.Combat))
        {
            if (GetHitPoints() == 0)
            {
                ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 4).Show(X + 18, Y + 10, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Seduced))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Seduced].ImageSequences.ShowLooped(0, X + 32, Y + 40, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Dominated))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Dominated].ImageSequences.ShowLooped(0, X + 32, Y + 40, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Charmed))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Charmed].ImageSequences.ShowLooped(0, X + 32, Y + 40, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Webbed))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Webbed].ImageSequences.ShowLooped(0, X + 32, Y + 40, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Stunned))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Stunned].ImageSequences.ShowLooped(0, X + 32, Y + 35, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Frozen))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Frozen].ImageSequences.ShowLooped(0, X + 32, Y + 32, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Entangled))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Entangled].ImageSequences.ShowLooped(0, X + 32, Y + 35, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Burning))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Burning].ImageSequences.ShowLooped(0, X + 32, Y + 35, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.Possessed))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.Possessed].ImageSequences.ShowLooped(0, X + 32, Y + 40, GetEngine().StrategicMap.Frame, lockedSurface);
            }

            if (GetAbilityEnabled(AbilityId.TurnedUndead))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.TurnedUndead].ImageSequences.ShowLooped(0, X + 32, Y + 40, GetEngine().StrategicMap.Frame, lockedSurface);
            }
        }

        if (UnitStatus.Contains(UnitStatuses.Enchanted))
        {
            if (info.Looped)
            {
                GetEngine().GamePack.ImageSequences.ShowLooped(70, X + 32, Y + 40, GetEngine().StrategicMap.Frame, lockedSurface);
            }
            else
            {
                _ = GetEngine().GamePack.ImageSequences.Show(70, X + 32, Y + 40, frame: 5, lockedSurface);
            }
        }

        _ = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(resourceIndex).Release();
        return result;
    }
}

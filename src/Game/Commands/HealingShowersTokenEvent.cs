// Translated from GlobalTargetSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;
using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl.Host;

using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Commands;

// animation
public class HealingShowersTokenEvent(CustomNode? owner) : GlobalTargetSpellTokenEvent(owner)
{

    // GlobalTargetSpells.pas:2138
    public new const int ClassId = 135_975;

    // The first run of Process creates it. The end step tests it.
    private Animation? _animation = null;

    public override void Dispose()
    {
        EndPicture(ref _animation);
        base.Dispose();
    }

    // GlobalTargetSpells.pas:2190
    public override bool Process(Troop source, int executeCount)
    {
        _ = base.Process(source, executeCount);
        if (executeCount == 0)
        {
            _ = GetEngine().StrategicMap.ValidateTerrainObservation(source.Player, Location.X, Location.Y, L: Location.MapLevel, radius: 2);
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (source.Player == strategicMap.SeatedPlayer || strategicMap.WatchingTerrain(Location.X, Location.Y, L: Location.MapLevel, radius: 2))
            {
                _ = GetEngine().GamePack.SpellControl[SpellId.HealingShowers].CastSounds.Play(0);
            }

            // The original constructs a plain animation and stores it on the event. The later shower uses an image sequence.
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            _animation = new Animation(null, show: ShowAnimation)
            {
                Holder = CreationHolder(),
                AnimationLevel = 27
,
                AnimationMap = engineStrategicMap,
                Tag = (engineStrategicMap.ViewWidth & 0xFFFF) | (engineStrategicMap.ViewHeight << 16)
            };
            _animation.Activate();
            GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastingDone(source, mana: EventMana);
        }

        if (executeCount == 50)
        {
            bool playSound = false;
            _ = GetEngine().StrategicMap.ChangeTerrain(null, Location.X, Location.Y, L: Location.MapLevel, radius: 1, changeTerrainProc: ChangeTerrain, terrainChangedProc: null);
            MapLevel level = GetEngine().StrategicMap.MapContainer.MapLevels[Location.MapLevel];
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, Location.X, Location.Y, radius: 0);
            while (walk.Radius <= 1)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && level.Height > walk.Y)
                {
                    if (!level.GetField(walk.X, walk.Y).GetMagicShieldActive())
                    {
                        ArmyHexSprite? armyHexSprite = level.GetField(walk.X, walk.Y).GetArmyHexSprite();
                        if (armyHexSprite is not null)
                        {
                            bool isHealed = false;
                            for (int i = 0, last = armyHexSprite.Army.Units.Count - 1; i <= last; i++)
                            {
                                Troop? troopObject = armyHexSprite.Army.Units.GetUnit(i);
                                if (troopObject.GetHitPoints() < troopObject.GetHits())
                                {
                                    troopObject.SetHitPoints((sbyte)(troopObject.GetHitPoints() + 5));
                                    isHealed = true;
                                }

                                if (troopObject.GetAbilityEnabled(AbilityId.Poisoned))
                                {
                                    _ = troopObject.RemoveAbility(AbilityId.Poisoned);
                                    isHealed = true;
                                }
                            }

                            armyHexSprite.Army.Update();
                            if (isHealed)
                            {
                                int hexY = armyHexSprite.HexY;
                                int hexX = armyHexSprite.HexX;
                                StrategicMap visibleForPlayerStrategicMap = GetEngine().StrategicMap;
                                bool isVisible = visibleForPlayerStrategicMap.VisibleForPlayer(hexX, hexY, armyHexSprite.HexLevel, player: visibleForPlayerStrategicMap.SeatedPlayer);
                                if (isVisible)
                                {
                                    bool shouldPlaySound = playSound || (byte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player) == (byte)PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.SeatedPlayer);
                                    if (!shouldPlaySound)
                                    {
                                        shouldPlaySound = GetEngine().StrategicMap.Watching(hexX, hexY, L: armyHexSprite.HexLevel, radius: 1);
                                    }

                                    playSound = shouldPlaySound;
                                }

                                // GlobalTargetSpells.pas THealingShowersTE.Process places the animation for every
                                // healed army. Port mode gates it on visibility so a fogged hex does not reveal
                                // hidden units (docs/specs/deviations.md section 82).
                                if (isVisible || GateSwitches.EmulateOriginalBugs)
                                {
                                    ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
                                    animation.SetImageSequence(GetEngine().GamePack.AbilityControl[AbilityId.Healing].ImageSequences.ImageSequences[0]);
                                    animation.AnimationLevel = 27;
                                    int armyHexY = armyHexSprite.HexY;
                                    int armyHexX = armyHexSprite.HexX;
                                    _ = GetEngine().StrategicMap.PlaceHex(animation, armyHexX, armyHexY, L: armyHexSprite.HexLevel);
                                }
                            }
                        }

                        HexSprite? cloud = level.GetField(walk.X, walk.Y).FindOwnedChild<HexSprite>(World.Terrain.Fire.ClassId);
                        cloud?.Dispose();
                    }
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            if (playSound)
            {
                _ = GetEngine().GamePack.AbilityControl[AbilityId.Healing].SfxLibrary.Play(0);
            }
        }
        if (executeCount == 80)
        {
            EndPicture(ref _animation);
            return false;
        }
        else
        {
            return true;
        }
    }

    // GlobalTargetSpells.pas:2141
    public void ShowAnimation(Animation animation, int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.ViewMapLevel == Location.MapLevel)
        {
            HexGeometry.HexToPixel(Location.X, Location.Y, out int pixelX, out int pixelY);
            pixelX -= pixelXSurface;
            pixelY -= pixelYSurface;
            int count = GetEngine().Registry.GetDetailLevel() switch
            {
                DetailLevel.Low => 50,
                DetailLevel.High => 160,
                DetailLevel.Normal or _ => 100,
            };
            PresentationRandom.Seed = strategicMap.InitialRandomSeed;
            for (int i = 0; i <= count; i++)
            {
                int x = PresentationRandom.Draw(100) - 50;
                int y = PresentationRandom.Draw(100) - 50;
                int speed = PresentationRandom.Draw(5) + 5;
                int random = PresentationRandom.Draw(30);
                int frame = animation.FrameCounter - random;
                if (frame is >= 0 and < 50)
                {
                    frame %= 30;
                    x -= Round(frame * 4 * (speed * 0.2));
                    y += Round(frame * 20 * (speed * 0.2));
                    if (y < 500)
                    {
                        for (int dropIndex = 0; dropIndex <= 10; dropIndex++)
                        {
                            int xShift = x - Round(dropIndex * 2 * 0.1);
                            int yShift = y + Round(dropIndex * 10 * 0.1);
                            _ = GetEngine().GamePack.SpellControl[SpellId.HealingShowers].CastImages.Show(0, pixelX + xShift + 120, pixelY + yShift - 500 + 30, frame: 0, lockedSurface);
                        }
                    }
                }
            }
        }
    }

    // GlobalTargetSpells.pas:2181
    public void ChangeTerrain(MapField mapField, ref sbyte terrainType, in sbyte overlayType)
    {
        switch (terrainType)
        {
            case (sbyte)TerrainType.Wasteland:
                terrainType = 4;
                break;
            case (sbyte)TerrainType.Desert:
                terrainType = 4;
                break;
            case (sbyte)TerrainType.Steppe:
                terrainType = 1;
                break;
            default:
                break;
        }
    }
}

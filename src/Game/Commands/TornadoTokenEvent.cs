// Translated from GlobalTargetSpells.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using static Aow.Rtl.DelphiFormat;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Commands;

// angle, animation, selected army identity
public class TornadoTokenEvent(CustomNode? owner) : GlobalTargetSpellTokenEvent(owner)
{

    // GlobalTargetSpells.pas:1559
    public new const int ClassId = 135_972;

    private int _angle;
    // The first run of Process creates it. The end step tests it. ShowAnimation uses ! because that
    // run stored the animation.
    private Animation? _animation = null;

    public ArmyId? ArmyId { get; set; }

    // GlobalTargetSpells.pas:1553
    public override void Dispose()
    {
        ArmyId?.Dispose();
        base.Dispose();
    }

    // GlobalTargetSpells.pas:1593
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        ArmyId = persister.Created("ArmyId", objectValue: ArmyId);
    }

    // GlobalTargetSpells.pas:1660
    public override bool Process(Troop source, int executeCount)
    {
        if (executeCount == 0)
        {
            _angle = 0;
            GamePack gamePack = GetEngine().GamePack;
            Spell? spell = gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))];
            gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastingDone(source, mana: spell.BaseManaCost);
            _ = GetEngine().StrategicMap.ValidateObservation(source.Player, Location.X, Location.Y, Location.MapLevel, radius: 2);
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (source.Player == strategicMap.SeatedPlayer || strategicMap.Watching(Location.X, Location.Y, L: Location.MapLevel, radius: 2))
            {
                _ = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastSounds.Play(0);
            }

            // The original constructs a plain animation and stores it on the event. The later warp uses an image sequence.
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            _animation = new Animation(null, show: ShowAnimation)
            {
                Holder = CreationHolder(),
                AnimationLevel = 27
,
                AnimationMap = engineStrategicMap,
                Tag = (engineStrategicMap.ViewWidth & 0xFFFF) | (engineStrategicMap.ViewHeight << 16)
            };
            _animation!.Activate();
        }
        if (executeCount == 80)
        {
            MapField mapField = GetEngine().StrategicMap.MapContainer.GetField(Location.X, Location.Y, Location.MapLevel);
            if (ArmyId is not null && !mapField.GetMagicShieldActive())
            {
                int selection = default;
                ArmyHexSprite? armyHexSprite = default;
                _ = ArmyId.RetrieveArmy(ref armyHexSprite, ref selection);
                bool isExposed = !(mapField.OverlayType == OverlayType.DenseVegetation || mapField.FindNoneTransparentHexSprite(typeof(Structure)) is not null);
                Troop? troopObject;
                // Validate found the army by this id, and no other event runs until this one ends.
                for (int unitIndex = 0, last = armyHexSprite!.Army.Units.Count - 1; unitIndex <= last; unitIndex++)
                {
                    if ((selection & (1 << unitIndex)) != 0)
                    {
                        troopObject = armyHexSprite.Army.Units.GetUnit(unitIndex);
                        int chance = troopObject.UnitLevel switch
                        {
                            1 => 90,
                            2 => 70,
                            3 => 50,
                            4 => 30,
                            _ => 30,
                        };
                        if (!isExposed)
                        {
                            chance /= 2;
                        }

                        if (chance < GetEngine().StrategicMap.Random(100))
                        {
                            selection &= ~(1 << unitIndex);
                        }
                    }
                }

                if (armyHexSprite.Army.Transporter(255) is not null)
                {
                    selection = armyHexSprite.Army.Transporter(selection) is not null ? 255 : 0;
                }

                if (selection != 0)
                {
                    ArmyEventLog log = RefCountedInitialization.Run(
                        () => new ArmyEventLog(null, holder: CreationHolder()),
                        initialize: built =>
                        {
                            built.Player = source.Player;
                            string tornado = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TornadoText);
                            built.ArmyText = Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CastFormat), args: [tornado]);
                            string tornadoText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TornadoText);
                            _ = built.ArmyMessages.Add(tornadoText);
                            built.ArmyIcon = 2;
                            built.ArmyView.Setup(armyHexSprite.Army, selection);
                        });
                    RefCountedInitialization.HandOffAndRelease(log, handOff: () => EventLog.DistributeLocationEventLog(y: armyHexSprite.HexY, x: armyHexSprite.HexX, log: log, player: PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(EventPlayerIndex)), level: armyHexSprite.HexLevel, execute: true));
                    MapCoordinate location = GetEngine().GamePack.SpellControl.GetSpell<Tornado>(SpellId.Tornado).CalculateWarpLocation(armyHexSprite, selection);
                    if (location != MapCoordinate.None)
                    {
                        StrategicMap watchingStrategicMap = GetEngine().StrategicMap;
                        if (source.Player == watchingStrategicMap.SeatedPlayer || watchingStrategicMap.Watching(Location.X, Location.Y, L: Location.MapLevel, radius: 2))
                        {
                            _ = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastSounds.Play(1);
                        }

                        ImageSequenceAnimation animation;
                        StrategicMap visibleForPlayerStrategicMap = GetEngine().StrategicMap;
                        if (visibleForPlayerStrategicMap.SeatedPlayer == source.Player || visibleForPlayerStrategicMap.VisibleForPlayer(Location.X, Location.Y, Location.MapLevel, player: visibleForPlayerStrategicMap.SeatedPlayer))
                        {
                            GamePack engineGamePack = GetEngine().GamePack;
                            if (engineGamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.GetImageSequence(1) is not null)
                            {
                                animation = new ImageSequenceAnimation(null) { Holder = CreationHolder() };
                                animation.SetImageSequence(engineGamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.ImageSequences[1]);
                                _ = GetEngine().StrategicMap.PlaceHex(animation, Location.X, Location.Y, L: Location.MapLevel);
                            }
                        }

                        StrategicMap seatedPlayerStrategicMap = GetEngine().StrategicMap;
                        if (seatedPlayerStrategicMap.SeatedPlayer == source.Player || seatedPlayerStrategicMap.VisibleForPlayer(location.X, location.Y, location.MapLevel, player: seatedPlayerStrategicMap.SeatedPlayer))
                        {
                            GamePack setImageSequenceGamePack = GetEngine().GamePack;
                            if (setImageSequenceGamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.GetImageSequence(1) is not null)
                            {
                                animation = new ImageSequenceAnimation(null) { Holder = CreationHolder() };
                                animation.SetImageSequence(setImageSequenceGamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.ImageSequences[1]);
                                _ = GetEngine().StrategicMap.PlaceHex(animation, location.X, location.Y, L: location.MapLevel);
                            }
                        }

                        UnitUserList movedUnits = new(null)
                        {
                            Holder = CreationHolder()
                        };
                        byte ownerPlayerNumber = (byte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player);
                        mapField = GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(location);
                        if (armyHexSprite.Army.ValidateSelection(255) != selection)
                        {
                            for (int unitIndex = armyHexSprite.Army.Units.Count - 1; unitIndex >= 0; unitIndex--)
                            {
                                if ((selection & (1 << unitIndex)) != 0)
                                {
                                    troopObject = armyHexSprite.Army.Units.GetUnit(unitIndex);
                                    _ = movedUnits.AddUnit(troopObject);
                                    ArmyHexSprite? placed = troopObject.Place(location.X, location.Y, L: location.MapLevel, player: PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player)), mode: UnitPlaceModes.None);
                                    placed?.Army.UpdateExploration();
                                }
                            }
                        }
                        else
                        {
                            _ = movedUnits.AddUnits(armyHexSprite.Army.Units);
                            _ = armyHexSprite.MoveTo(mapField, moveCost: 0);
                        }

                        if (ownerPlayerNumber == 0)
                        {
                            int unitsToIndependentRelation = UnitList.UnitsToIndependentRelation(movedUnits, defaultRelation: 5);
                            HuntAIGroup group = GetEngine().StrategicMap.AIGroupManager.CreateGroup<HuntAIGroup>(PlayerId.Independent, relation: unitsToIndependentRelation);
                            RefCountedInitialization.HandOffAndRelease(group, handOff: () =>
                            {
                                _ = group.AddUnits(movedUnits.Units);
                                group.TargetUnitIds.Add(source.UnitId);
                            });
                        }

                        movedUnits.Dispose();
                    }
                }
            }

            _animation?.Dispose();
            return false;
        }
        else
        {
            return true;
        }
    }

    // GlobalTargetSpells.pas:1599
    public void ShowAnimation(Animation animation, int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.ViewMapLevel == Location.MapLevel)
        {
            HexGeometry.HexToPixel(Location.X, Location.Y, out int pixelX, out int pixelY);
            pixelX -= pixelXSurface;
            pixelY -= pixelYSurface;
            _angle = _angle + 20 + (_animation!.FrameCounter / 5);
            PresentationRandom.Seed = strategicMap.InitialRandomSeed;
            for (int particleIndex = 0; particleIndex <= 200; particleIndex++)
            {
                int direction = PresentationRandom.Draw(360);
                if (animation.FrameCounter >= particleIndex >>> 2 && animation.FrameCounter <= (particleIndex >>> 4) + 68)
                {
                    int radius = Round((double)((double)2.997 - Math.Log((double)(particleIndex * 19 * 0.005) + 1)) * 35) + 7;
                    int height = 200 - particleIndex - 16;
                    int xShift = Round((double)((double)Math.Sin((double)(_animation!.FrameCounter * 0.1) + (particleIndex * 0.02)) * (200 - particleIndex)) * 0.25) + 16;
                    double pi = Math.PI;
                    float angle = (float)((double)((direction + _angle) * pi) / 180);
                    int last = GetEngine().AnimationDetail == 0
                        ? 1
                        : GetEngine().AnimationDetail == 1 ? (200 - particleIndex) >>> 5 : (200 - particleIndex) >>> 4;

                    for (int count = last; count >= 0; count--)
                    {
                        int x = Round((double)Math.Cos(angle) * radius) + xShift;
                        int y = Round((double)((double)Math.Sin(angle) * radius) * 0.5) + height;
                        _ = GetEngine().GamePack.SpellControl[SpellId.Tornado].CastImages.Show(0, pixelX + x, pixelY - y, frame: 0, lockedSurface);
                        angle = (float)((double)0.035 + angle);
                    }
                }
            }
        }
    }

    // GlobalTargetSpells.pas:1562
    public override bool Validate(Hero source) => base.Validate(source) && (ArmyId is null || ArmyId.Valid());
}

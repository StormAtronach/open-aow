// Translated from GlobalTargetSpells.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Commands;

// angle, animation, selected army identity
public class VortexTokenEvent(CustomNode? owner) : GlobalTargetSpellTokenEvent(owner)
{

    // GlobalTargetSpells.pas:1905
    public new const int ClassId = 135_973;

    private int _angle;
    [SuppressMessage("Style", "IDE0032:Use auto property", Justification = "Construction snapshots record this field, and an auto property changes the recorded name.")]
    private Animation? _animation;

    public ArmyId? ArmyId { get; set; }

    // Test fixture writer for animation setup without Process creation.
    internal Animation? CurrentAnimation
    {
        get => _animation;
        set => _animation = value;
    }

    // GlobalTargetSpells.pas:1899
    public override void Dispose()
    {
        ArmyId?.Dispose();
        base.Dispose();
    }

    // GlobalTargetSpells.pas:1939
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        ArmyId = persister.Created("ArmyId", objectValue: ArmyId);
    }

    // GlobalTargetSpells.pas:1991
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

            Animation animation = new(null, show: ShowAnimation) { Holder = CreationHolder() };
            _animation = animation;
            animation.AnimationLevel = 27;
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            animation.AnimationMap = engineStrategicMap;
            animation.Tag = (engineStrategicMap.ViewWidth & 0xFFFF) | (engineStrategicMap.ViewHeight << 16);
            animation.Activate();
        }
        if (executeCount == 80)
        {
            int selection = default;
            ArmyHexSprite? armyHexSprite = default;
            if (ArmyId is not null && ArmyId.RetrieveArmy(ref armyHexSprite, ref selection))
            {
                ArmyEventLog log = RefCountedInitialization.Run(
                    () => new ArmyEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: s_vortexDamageText);
                        built.Player = source.Player;
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: releaseLog =>
                {
                    string vortex = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.VortexText);
                    _ = log.ArmyMessages.Add(vortex);
                    log.ArmyIcon = 2;
                    // RetrieveArmy returned true, so it set the army.
                    log.ArmyView.Setup(armyHexSprite!.Army, selection: 255);
                    using (armyHexSprite.Army.BeginUpdate())
                    {
                        bool isDamaged = false;
                        for (int i = 0, last = armyHexSprite.Army.Units.Count - 1; i <= last; i++)
                        {
                            Troop? troopObject = armyHexSprite.Army.Units.GetUnit(i);
                            int damage;
                            if (!troopObject.GetMoveTypes().Contains(MoveTypes.Flying))
                            {
                                damage = troopObject.GetAbilityEnabled(AbilityId.Swimming) ? 7 : troopObject.GetAbilityEnabled(AbilityId.Sailing) ? 10 : 0;

                                damage = troopObject.ExecuteDamageRole(8, damage, damageTypes: DamageTypes.Physical);
                                if (damage > troopObject.GetHitPoints())
                                {
                                    damage = troopObject.GetHitPoints();
                                }

                                if (damage > 0)
                                {
                                    troopObject.SetHitPoints((sbyte)(troopObject.GetHitPoints() - damage));
                                    isDamaged = true;
                                }
                            }
                            else
                            {
                                damage = 0;
                            }

                            log.DamageValues.Add(damage.TruncateToByte());
                            log.DamageTypes.Add(7);
                        }

                        if (isDamaged)
                        {
                            log.ValidateGameOver();
                            EventLog.DistributeLocationEventLog(y: armyHexSprite.HexY, x: armyHexSprite.HexX, log: log, player: armyHexSprite.Army.Player, level: armyHexSprite.HexLevel, execute: true);
                        }

                        releaseLog();
                        armyHexSprite.Army.Validate();
                        armyHexSprite.Army.ValidateTerrain(terrainType: armyHexSprite.Owner.TerrainNumber, overlayType: armyHexSprite.Owner.OverlayType.ToOriginal(), source.Player);
                    }
                });
            }

            _animation?.Dispose();
            return false;
        }
        else
        {
            return true;
        }
    }

    // GlobalTargetSpells.pas:1945
    public void ShowAnimation(Animation animation, int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.ViewMapLevel == Location.MapLevel)
        {
            HexGeometry.HexToPixel(Location.X, Location.Y, out int pixelX, out int pixelY);
            pixelX -= pixelXSurface;
            pixelY -= pixelYSurface;
            // The animation that calls this is the one that Process created.
            _angle = _angle + 20 + (_animation!.FrameCounter / 5);
            PresentationRandom.Seed = strategicMap.InitialRandomSeed;
            for (int particleIndex = 0; particleIndex <= 200; particleIndex++)
            {
                int direction = PresentationRandom.Draw(360);
                if (animation.FrameCounter >= (200 - particleIndex) >>> 2 && animation.FrameCounter <= (particleIndex >>> 4) + 68)
                {
                    // GlobalTargetSpells.pas:1965. AoWEPACK.dpl 0x557A1398 holds 25.0f (0x41C80000).
                    int radius = Round((double)((double)2.997 - Math.Log((double)(particleIndex * 19 * 0.005) + 1)) * 25) + 18;
                    int height = -16;
                    int xShift = 16;
                    double pi = Math.PI;
                    float angle = (float)((double)(-(direction + _angle) * pi) / 180);
                    int count = GetEngine().AnimationDetail == 0
                        ? 1
                        : GetEngine().AnimationDetail == 1 ? (200 - particleIndex) >>> 5 : (200 - particleIndex) >>> 4;

                    for (int j = count; j >= 0; j--)
                    {
                        int x = Round((double)Math.Cos(angle) * radius) + xShift;
                        int y = Round((double)((double)Math.Sin(angle) * radius) / 1.75) + height;
                        _ = GetEngine().GamePack.SpellControl[SpellId.Vortex].CastImages.Show(0, pixelX + x, pixelY - y, frame: 0, lockedSurface);
                        angle = (float)((double)0.035 + angle);
                    }
                }
            }
        }
    }

    // GlobalTargetSpells.pas:1908
    public override bool Validate(Hero source) => base.Validate(source) && (ArmyId is null || ArmyId.Valid());

    private static readonly string s_vortexDamageText = "Vortex Damage";
}

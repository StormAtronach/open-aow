// Translated from GlobalSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw.Animations;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

// inherited name, spell ID, mana, sphere, level, type, sounds, images
public class AnimateHero : Spell
{
    // GlobalSpells.pas:1080
    public AnimateHero(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.AnimateHero)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_animateHeroText);
        SpellType = SpellType.Global;
        BaseManaCost = 0;
        SpellLevel = 2;
        MagicSphere = MagicSphere.Cosmos;
    }

    // GlobalSpells.pas:1091
    public override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
    {
        int x;
        int y;
        int layer;
        if (executeCount == 0)
        {
            MapCoordinate coordinate51 = source.GetLocation();
            x = coordinate51.X;
            y = coordinate51.Y;
            layer = coordinate51.MapLevel;
            _ = GetEngine().StrategicMap.ValidateObservation(source.Player, x, y, layer, radius: 0);
            TwinkleAnimation animation = new(null) { Holder = CreationHolder() };
            animation.Setup(CastImages.GetImageSequence(0), mode: TwinkleModes.Rotate, count: 50, radius: 64, duration: 50, startDelay: 30);
            _ = GetEngine().StrategicMap.PlaceHex(animation, x, y, L: layer);
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (source.Player == strategicMap.SeatedPlayer || strategicMap.Watching(x, y, L: layer, radius: 0))
            {
                _ = CastSounds.Play(0);
            }
        }
        if (executeCount == 20)
        {
            // The last free hex can go between the activation and the arrival.
            string noRoom = "";
            if (!HeroArrival.CanReturn(this, source, messageText: ref noRoom))
            {
                HeroArrival.ShowNoRoom(this, source);
                return false;
            }

            HeroList heroes = HeroArrival.ListDeadHeroes(this, source, withRoomOnly: true);
            if (heroes.Count != 0)
            {
                MapCoordinate coordinate52 = source.GetLocation();
                x = coordinate52.X;
                y = coordinate52.Y;
                layer = coordinate52.MapLevel;
                int count = heroes.Count;
                Hero hero = heroes.GetHero(GetEngine().StrategicMap.Random(count));
                hero.Animate();
                if (hero.Place(x, y, L: layer, player: PlayerId.Independent, mode: HeroArrival.PlaceMode) is not { } army)
                {
                    // The list holds only heroes with a free hex. A hex that refuses the new army leaves the hero dead.
                    hero.Killed();
                    HeroArrival.ShowNoRoom(this, source);
                    heroes.Dispose();
                    return false;
                }

                LocationTextEventLog log = RefCountedInitialization.Run(
                    () => new LocationTextEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.Player = source.Player;
                        built.Text = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_animatedFormat), args: [hero.HeroName]);
                        built.SetLocation(level: army.HexLevel, y: army.HexY, x: army.HexX);
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => EventLog.DistributeLocationEventLog(y: army.HexY, level: army.HexLevel, x: army.HexX, log: log, player: source.Player, execute: false));
                if (hero.OfferToJoin(source.Player))
                {
                    HeroEmergeEventLog emergeLog = new(null, holder: CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(emergeLog, handOff: () =>
                    {
                        emergeLog.Setup(hero, source.Player, mode: HeroEmergeEventLog.HeroJoinMode.Resurrected);
                        _ = emergeLog.Execute(true, trigger: ExecuteTrigger.Event, done: null);
                    });
                }
                else
                {
                    ArmyInfoEventLog infoLog = new(null, holder: CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(infoLog, handOff: () =>
                    {
                        int indexOf = army.Army.Units.IndexOf(hero);
                        infoLog.ArmyView.Setup(army.Army, selection: (1 << indexOf).TruncateToByte());
                        infoLog.Selection = 255;
                        infoLog.Player = source.Player;
                        string noJoinAnimate = AbilityRules.TranslateResourceString(GetEngine(), S: s_noJoinAnimateText);
                        infoLog.Messages.Text = noJoinAnimate;
                        infoLog.Triggers = ExecuteTriggers.Event;
                        _ = infoLog.Execute(true, trigger: ExecuteTrigger.Event, done: null);
                    });
                }
            }
            else
            {
                if (source.Player == GetEngine().StrategicMap.SeatedPlayer)
                {
                    string noHeroAnswersYourCall = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NoHeroAnswersYourCallText);
                    GetEngine().StrategicMap.ShowMessage(noHeroAnswersYourCall);
                    _ = GetEngine().GamePack.SpellControl[SpellId].CastSounds.Play(0);
                }
            }

            CastingDone(source, mana: eventValue.EventMana);
            heroes.Dispose();
            return false;
        }
        else
        {
            return true;
        }
    }

    // The original starts the spell without a hex that can take the hero (deviations.md section 140).
    public override bool CanActivate(Troop source, ref string messageText)
        => base.CanActivate(source, ref messageText) && HeroArrival.CanReturn(this, source, ref messageText);

    // GlobalSpells.pas:1166
    public override bool Activate(Troop source)
    {
        string reason = "";
        _ = base.Activate(source);
        if (CanActivate(source, messageText: ref reason) && !GetEngine().StrategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl eventValueControl = null!;
            SpellTokenEvent eventValue = RefCountedInitialization.Run(
                () => new SpellTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: BaseManaCost);
                    eventValueControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_animateHeroText = "Animate Hero";
    private static readonly string s_noJoinAnimateText = "Who dares to call me! Do you really think I would serve you?!";
    private static readonly string s_animatedFormat = "%s animated";
}

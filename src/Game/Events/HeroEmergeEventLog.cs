#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;

using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Events;

// UnitId. _emergeDay. Text. Mode. LocationName
public partial class HeroEmergeEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{
    public new const int ClassId = 131_832;

    public int UnitId { get; set; }

    private int _emergeDay;
    private string _text = "";
    private HeroJoinMode _mode;

    public string LocationName { get; set; } = "";

    // Hero.PAS:188
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        UnitId = persister.Int32("UnitId", value: UnitId);
        _emergeDay = persister.Int32("EmergeDay", value: _emergeDay);
        _text = persister.String("Text", value: _text);
        LocationName = persister.String("LocationName", value: LocationName);
        _mode = persister.Enum("Mode", value: _mode);
    }

    // Hero.PAS:198
    public override string GetText() => _text;

    // Hero.PAS:254
    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent? done)
    {
        HeroJoinEventLog? log = CreateHeroJoinEventLog();
        bool result = false;
        if (log is not null)
        {
            RefCountedInitialization.HandOffAndRelease(log, handOff: () => result = log.Execute(immediate, trigger, done));
        }
        else
        {
            Hero hero = GetEngine().StrategicMap.UnitControl.FindUnit<Hero>(UnitId);
            if (hero is not null)
            {
                if (hero.Player == Player)
                {
                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_alreadyJoinedFormat), arguments: [hero.HeroName]);
                    GetEngine().StrategicMap.ShowWarning(format);
                }
                else
                {
                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_doesNotWantToJoinAnymoreFormat), arguments: [hero.HeroName]);
                    GetEngine().StrategicMap.ShowWarning(format);
                }
            }

            return false;
        }

        return result;
    }

    // Hero.PAS:203
    public override void ViewLocation()
    {
        Troop? troop = GetEngine().StrategicMap.UnitControl.FindUnit(UnitId);
        if (troop is not null)
        {
            MapCoordinate location = troop.GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            if (x != -1)
            {
                CenterViewTo(x, y, mapLevel);
            }
        }
    }

    // Hero.PAS:175
    public void Setup(Hero hero, PlayerId? player, HeroJoinMode mode)
    {
        Player = player;
        UnitId = hero.UnitId;
        _emergeDay = GetEngine().StrategicMap.Day;
        _mode = mode;
        string name = hero.HeroName;
        if (!IsEmpty(hero.GetNickname()))
        {
            _ = $"{name} {hero.GetNickname()}";
        }

        // { Original builds Name but formats the message from FHeroName instead. }
        _text = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_offersToJoinFormat), arguments: [hero.HeroName]);
    }

    // Hero.PAS:214
    public HeroJoinEventLog? CreateHeroJoinEventLog()
    {
        Hero hero = GetEngine().StrategicMap.UnitControl.FindUnit<Hero>(UnitId);
        HeroJoinEventLog result;
        if (hero is not null && hero.Player == PlayerId.Independent && hero.OfferToJoin(Player) && hero.ArmyOwner is { } army)
        {
            result = RefCountedInitialization.Run(
                () => new HeroJoinEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.JoinIndex = Id;
                    switch (_mode)
                    {
                        case HeroJoinMode.Emerged:
                            built.SetupJoinArmy(army, Player, built.JoinMode);
                            built.FirstUnitId = hero.UnitId;
                            string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_heroEmergedOfferFormat), arguments: [hero.HeroName, LocationName, built.Gold]);
                            built.JoinMessage.Text = format;
                            break;
                        case HeroJoinMode.Resurrected:
                            built.SetupJoinArmy(army, Player, built.JoinMode);
                            built.FirstUnitId = hero.UnitId;
                            string formattedText = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_heroResurrectedOfferFormat), arguments: [hero.HeroName, built.Gold]);
                            built.JoinMessage.Text = formattedText;
                            break;
                        default:
                            break;
                    }
                });
        }
        else
        {
            return null;
        }

        return result;
    }

    // Hero.PAS:242
    public bool ExecuteAI()
    {
        HeroJoinEventLog? log = CreateHeroJoinEventLog();
        bool result = false;
        if (log is not null)
        {
            RefCountedInitialization.HandOffAndRelease(log, handOff: () => result = log.ExecuteAI());
        }
        else
        {
            return false;
        }

        return result;
    }

    private static readonly string s_offersToJoinFormat = "%s offers to join!";
    private static readonly string s_alreadyJoinedFormat = "%s already joined";
    private static readonly string s_doesNotWantToJoinAnymoreFormat = "%s doesn't want to join anymore";
    private static readonly string s_heroEmergedOfferFormat = "%0:s emerged at %1:s and offers to join you for %d gold";
    private static readonly string s_heroResurrectedOfferFormat = "%s was resurrected and offers to join you for %d gold";

    public enum HeroJoinMode : byte
    {
        Emerged = 0, Resurrected = 1
    }
}

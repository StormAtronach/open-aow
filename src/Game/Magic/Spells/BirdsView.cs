// Translated from GlobalSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

// inherited name, spell ID, mana, sphere, level, spell type
public class BirdsView : Spell
{
    // GlobalSpells.pas:489
    public BirdsView(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.BirdsView)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_birdsViewText);
        SpellType = SpellType.Global;
        BaseManaCost = 5;
        SpellLevel = 1;
        MagicSphere = MagicSphere.Air;
    }

    // GlobalSpells.pas:505
    public override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
    {
        _ = base.ExecuteTokenEvent(eventValue, source, executeCount);
        CastingDone(source, mana: eventValue.EventMana);
        MapCoordinate coordinate53 = source.GetLocation();
        int x = coordinate53.X;
        int y = coordinate53.Y;
        int layer = coordinate53.MapLevel;
        if (GetEngine().StrategicMap.SeatedPlayer == source.Player)
        {
            BirdsViewHexSprite birdsViewHexSprite = new(null) { Holder = CreationHolder() };
            birdsViewHexSprite.StartAnimation(x, y, layer, radius: 14);
        }

        _ = GetEngine().StrategicMap.ExploreArea(x, y, layer, source.Player, range: 14);
        return false;
    }

    // GlobalSpells.pas:500
    public override bool Enabled => GetEngine().StrategicMap.ExplorationEnabled;

    // GlobalSpells.pas:518
    public override bool CanActivate(Troop source, ref string messageText)
    {
        bool result = base.CanActivate(source, ref messageText);
        if (result)
        {
            MapCoordinate coordinate54 = source.GetLocation();
            _ = coordinate54.X;
            _ = coordinate54.Y;
            int layer = coordinate54.MapLevel;
            if (layer != 0)
            {
                messageText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotCastSpellInUndergroundText);
                return false;
            }
        }

        return result;
    }

    // GlobalSpells.pas:534
    public override bool Activate(Troop source)
    {
        string reason = "";
        _ = base.Activate(source);
        if (CanActivate(source, messageText: ref reason) && !GetEngine().StrategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            SpellTokenEvent eventValue = RefCountedInitialization.Run(
                () => new SpellTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: BaseManaCost);
                    tokenControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => tokenControl.AddEvent(eventValue));
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_birdsViewText = "Bird's View";
}

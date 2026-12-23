// Translated from GlobalTargetSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Commands;

public class WatcherTokenEvent(CustomNode? owner) : GlobalTargetSpellTokenEvent(owner)
{

    // GlobalTargetSpells.pas:1476
    public new const int ClassId = 135_963;

    // GlobalTargetSpells.pas:1479
    public override bool Process(Troop source, int executeCount)
    {
        _ = base.Process(source, executeCount);
        PlayDefaultEffects(Location.X, Location.Y, mapLevel: Location.MapLevel);
        WatcherHexSprite watcherSprite = new(null) { Holder = CreationHolder() };
        watcherSprite.Enchantment.PlayerIndex = source.Player;
        Spell? watcherSpell = GetEngine().GamePack.SpellControl[SpellId.Watcher];
        watcherSprite.Enchantment.EnchantmentManaUpkeep = watcherSpell.ManaUpkeep;
        _ = GetEngine().StrategicMap.PlaceHex(watcherSprite, Location.X, Location.Y, L: Location.MapLevel);
        if ((byte)PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.SeatedPlayer) == (byte)PlayerIdExtensions.ToOriginal(EventPlayerIndex))
        {
            watcherSprite.StartAnimation(Location.X, Location.Y, layer: Location.MapLevel);
        }

        GamePack gamePack = GetEngine().GamePack;
        Spell? eventSpell = gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))];
        gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastingDone(source, mana: eventSpell.BaseManaCost);
        return false;
    }
}

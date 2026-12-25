#nullable disable warnings
// Translated from AoWTC.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Units;

namespace Aow.Game.Draw;

public sealed class TacticalBattleItemHexSprite(CustomNode? owner) : ItemHexSprite(owner)
{

    // AoWTC.pas:2586
    public override void Deactivate()
    {
        Items.SetChangedHandler(null);
        GameEngine engine = GetEngine();
        CombatMap combatMap = engine.CombatMap;
        if (combatMap.Combat.ExplorationSite == 1)
        {
            // The items return to the list that the site gave to its combat. Null stays null.
            ItemList? items = combatMap.Combat.Items;
            for (int i = Items.GetCount() - 1; i >= 0; i--)
            {
                Items.GetItem(i).SetOwner(items);
            }
        }
        else
        {
            CombatMap engineCombatMap = engine.CombatMap;
            ItemHexSprite itemHexSprite = engine.StrategicMap.MapContainer.GetField(engineCombatMap.Combat.CombatData.Location.X, engineCombatMap.Combat.CombatData.Location.Y, engineCombatMap.Combat.CombatData.Location.MapLevel).FindOwnedChild<ItemHexSprite>(ClassId);
            if (itemHexSprite is null)
            {
                itemHexSprite = new ItemHexSprite(null) { Holder = CreationHolder() };
                CombatMap placeHexCombatMap = engine.CombatMap;
                _ = engine.StrategicMap.PlaceHex(itemHexSprite, placeHexCombatMap.Combat.CombatData.Location.X, placeHexCombatMap.Combat.CombatData.Location.Y, L: placeHexCombatMap.Combat.CombatData.Location.MapLevel);
            }

            for (int i = Items.GetCount() - 1; i >= 0; i--)
            {
                Items.GetItem(i).SetOwner(itemHexSprite.Items);
            }
        }

        base.Deactivate();
    }
}

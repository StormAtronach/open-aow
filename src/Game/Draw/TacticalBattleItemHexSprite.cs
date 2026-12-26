// Translated from AoWTC.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Draw;

public sealed class TacticalBattleItemHexSprite(CustomNode? owner) : ItemHexSprite(owner)
{

    // AoWTC.pas:2586
    public override void Deactivate()
    {
        ItemsOrNull?.SetChangedHandler(null);
        // After the battle no place is known for the items. A second disposal has no items.
        if (ItemsOrNull is not null && FindEngine() is { CombatMapOrNull.CombatOrNull: { } combat } engine)
        {
            ReturnItems(engine, combat);
        }

        base.Deactivate();
    }

    private void ReturnItems(GameEngine engine, TacticalBattle combat)
    {
        if (combat.ExplorationSite == 1)
        {
            // The items return to the list that the site gave to its combat. Null stays null.
            ItemList? items = combat.Items;
            for (int i = Items.GetCount() - 1; i >= 0; i--)
            {
                // The list has an item at every index below its count.
                Items.GetItem(i)!.SetOwner(items);
            }
        }
        else
        {
            MapCoordinate location = combat.CombatData.Location;
            ItemHexSprite? itemHexSprite = engine.StrategicMap.MapContainer.GetField(location.X, location.Y, location.MapLevel).FindOwnedChild<ItemHexSprite>(ClassId);
            if (itemHexSprite is null)
            {
                itemHexSprite = new ItemHexSprite(null) { Holder = CreationHolder() };
                _ = engine.StrategicMap.PlaceHex(itemHexSprite, location.X, location.Y, L: location.MapLevel);
            }

            for (int i = Items.GetCount() - 1; i >= 0; i--)
            {
                // The list has an item at every index below its count.
                Items.GetItem(i)!.SetOwner(itemHexSprite.Items);
            }
        }
    }
}

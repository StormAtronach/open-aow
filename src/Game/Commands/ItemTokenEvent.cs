// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Commands;

// item ID, action, hero ID
public class ItemTokenEvent(CustomNode? owner) : TokenEvent(owner)
{
    public new const int ClassId = 131_698;

    public int ItemId { get; set; }

    private int _action;

    // 0 = use
    public int HeroId { get; set; }

    // Army.PAS:4185
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        ItemId = persister.Int32("ItemId", value: ItemId);
        _action = persister.RawByte("Action", value: _action.TruncateToByte());
        HeroId = persister.Int32("HeroId", value: HeroId);
    }

    // Army.PAS:4193
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        _ = base.Execute(executor);
        bool done = false;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Item? item = strategicMap.ItemControl.FindItem(ItemId);
        if (item is not null)
        {
            switch (_action)
            {
                case 0:
                    Hero? hero = strategicMap.HeroControl.FindId(HeroId);
                    done = hero is { HasLeftGame: false } && item.ExecuteUse(hero);

                    break;
                default:
                    break;
            }
        }

        return done ? ExecuteResult.Done : ExecuteResult.DoneHalt;
    }
}

// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Combat;

public sealed class CombatPartyList(CustomNode? owner) : OwningNode(owner), IChildList<CombatParty>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only a CombatParty, so the cast never fails.
    public CombatParty this[int index] => GetChild<CombatParty>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is CombatParty;

    int IChildSink<CombatParty>.AddChild(CombatParty child) => AddChild(child);

    // Combat2.pas:70
    public override ControlStyles GetControlStyle() => ControlStyles.SaveLoad | ControlStyles.ArrayMode;

    public override void MainPersist(IPersister persister)
    {
        base.MainPersist(persister);
        if (persister.Loading)
        {
            for (int i = 0; i < Count; i++)
            {
                if (GetChild(i) is CombatParty party)
                {
                    PersistNarrowing.RequireFit(persister, name: $"Children[{i}].Position", value: party.Position, fits: party.Position == i, targetType: $"slot {i}");
                }
            }
        }
    }

    // Combat2.pas:73
    public CombatParty CreateParty(Battle combat, byte position, byte combatPlayerIndex, int x, int y, int mapLevel, Army? army)
    {
        CombatParty party;
        if (GetParty(position) is null)
        {
            party = new CombatParty(null)
            {
                Holder = CreationHolder(),
                PlayerIndex = combatPlayerIndex,
                Position = position,
                Location = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel)
            };
            party.SetArrayOwner(this, index: position);
            party.Army.SetMapCoordinate(x.TruncateToSByte(), y.TruncateToSByte(), mapLevel.TruncateToSByte());
            CombatPlayer combatPlayer = combat.CombatData.Players.GetPlayers((sbyte)combatPlayerIndex);
            party.Army.SetPlayer(PlayerId.FromOriginal(combatPlayer.Player));
            if (army is not null)
            {
                party.Army.AssignSettings(army);
            }

            party.Army.Activate();
        }
        else
        {
            throw new InvalidOperationException("CombatParty already exists!");
        }

        return party;
    }

    // Combat2.pas:96
    public CombatParty? GetParty(byte position) => position < Count ? this[position] : null;

    // Combat2.pas:99
    public void Activate(Battle combat)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            if (GetChild(i) is not null)
            {
                this[i].Activate(combat);
            }
        }
    }

    // Combat2.pas:107
    public void Deactivate(Battle combat)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            if (GetChild(i) is not null)
            {
                this[i].Deactivate(combat);
            }
        }
    }
}

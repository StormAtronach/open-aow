using Aow.Game.Session;

namespace Aow.Game.Saves;

/// <summary>TDiplomaticAction: the 9.6-7 diplomatic proposals, keyed by the one-byte Kind.</summary>
public sealed class DiplomaticProposalCases : KindCases
{
    public override IEnumerable<string> Members => ["Kind", "Gold", "Mana"];

    public override IReadOnlyDictionary<string, long> Written(long key, IReadOnlyDictionary<string, long> stored)
    {
        DiplomaticProposal proposal = DiplomaticProposal.FromFields((byte)key, gold: (int)stored.GetValueOrDefault("Gold"), mana: (int)stored.GetValueOrDefault("Mana"));
        (byte kind, int gold, int mana) = proposal.ToFields();
        return new Dictionary<string, long> { ["Kind"] = kind, ["Gold"] = gold, ["Mana"] = mana };
    }
}

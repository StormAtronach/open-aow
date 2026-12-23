#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

namespace Aow.Game.Session;

// Kind 0: the source declares war on the target.
public sealed record DeclareWar : DiplomaticProposal
{
    public const byte Kind = 0;

    public override (byte Kind, int Gold, int Mana) ToFields() => (Kind, 0, 0);

    public override ProposalView View => ProposalView.Notice;

    public override int Icon => 9;

    public override string Name(DiplomaticAction action) => AbilityRules.TranslateResourceString(action.GetEngine(), S: GameText.DeclareWarText);

    public override string LogText(DiplomaticAction action) => AbilityRules.TranslateResourceString(action.GetEngine(), S: GameTables.WarText);

    public override int MiddleIcon(DiplomaticAction action) => 0x15;

    public override void DefaultMessage(DiplomaticMessageText text, DiplomaticActionReaction reaction, DiplomaticRelation relation)
        => text.Proposing(relation == DiplomaticRelation.Unknown ? 151 : 100);

    public override void Sent(DiplomaticAction action)
    {
        action.ApplyRelationModifiers();
        StrategicMap strategicMap = action.GetEngine().StrategicMap;
        strategicMap.Players.GetPlayers(action.Target).PlayerSeen(PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(action.Source)));
        strategicMap.Players.SetDiplomaticRelation(action.Source, otherPlayer: action.Target, relation: DiplomaticRelation.War);
        if (action.Source == action.GetEngine().StrategicMap.SeatedPlayer)
        {
            string warDeclared = AbilityRules.TranslateResourceString(action.GetEngine(), S: s_warDeclaredText);
            action.GetEngine().StrategicMap.ShowMessage(warDeclared);
        }

        Broadcast(action, excludedPlayerNumber: -1, viewer: action.Target);
    }

    public override void AnswerAI(DiplomaticAction action, PlayerId? player, DiplomaticRelation relation, List<byte> idealPeace, List<byte> idealWar)
        => action.UpdateAIDiplomaticActionsLog(player);

    public override int RelationModifier(DiplomaticAction action, PlayerId? player, int raceIndex)
    {
        return player == action.Source && Relation(action.Source, second: action.Target, engine: action.GetEngine()!) != DiplomaticRelation.War
? RaceModifier(modifier: Relation(action.Source, second: action.Target, engine: action.GetEngine()!) == DiplomaticRelation.Alliance
                ? -60
                : -20, other: action.Target, raceIndex: raceIndex, engine: action.GetEngine()!)
            : player == action.Target && Relation(action.Source, second: action.Target, engine: action.GetEngine()!) != DiplomaticRelation.War && action.GetEngine().StrategicMap.Players.GetPlayers(action.Source).PlayerRace == raceIndex
            ? -20
            : 0;
    }

    private static readonly string s_warDeclaredText = "War declared";
}

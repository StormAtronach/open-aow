#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Rtl;

namespace Aow.Game.Session;

public partial class DiplomaticAction
{
    // Replaces the message with the default text of the kind for Reaction (Player.PAS:1188,
    // Diplomacy.pas:826, 950).
    public void RetrieveDefaultMessage(PlayerId? source, int target, PlayerId? other, DiplomaticActionReaction reaction)
    {
        using DelphiStringList text = new();
        RetrieveDefaultDiplomaticActionMessage(source, target: PlayerId.FromOriginal(target), otherPlayerNumber: PlayerIdExtensions.ToOriginal(other), Proposal, reaction, text, engine: GetEngine());
        Proposal = Proposal with { Message = DiplomaticProposal.Lines(text) };
    }

    // Moves every race's relation to source and target by the proposal's modifiers (Diplomacy.pas:826, 992).
    public void ApplyRelationModifiers()
    {
        GetEngine().StrategicMap.LockRelationsChanged();
        for (int raceIndex = 0, last = GetEngine().StrategicMap.Races.Count - 1; raceIndex <= last; raceIndex++)
        {
            int sourceRelationValue = GetEngine().StrategicMap.Races.GetRace(raceIndex).GetPlayerRelationValue(Source);
            int sourceRelationModifier = GetRelationModifier(Source, race: raceIndex.TruncateToSByte());
            GetEngine().StrategicMap.Races.GetRace(raceIndex).SetPlayerRelationValue(Source, value: sourceRelationModifier + sourceRelationValue);
            int targetRelationValue = GetEngine().StrategicMap.Races.GetRace(raceIndex).GetPlayerRelationValue(Target);
            int targetRelationModifier = GetRelationModifier(Target, race: raceIndex.TruncateToSByte());
            GetEngine().StrategicMap.Races.GetRace(raceIndex).SetPlayerRelationValue(Target, value: targetRelationModifier + targetRelationValue);
        }

        GetEngine().StrategicMap.UnlockRelationsChanged();
    }
}

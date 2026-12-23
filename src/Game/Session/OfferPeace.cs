#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;
using Aow.Rtl.Host;

namespace Aow.Game.Session;

// Kind 1: the source offers the target peace.
public sealed record OfferPeace(int Gold = 0, int Mana = 0) : OfferProposal(Gold, Mana)
{
    public const byte Kind = 1;

    public override (byte Kind, int Gold, int Mana) ToFields() => (Kind, Gold, Mana);

    public override int Icon => 8;

    public override string Name(DiplomaticAction action) => AbilityRules.TranslateResourceString(action.GetEngine(), S: OfferPeaceText);

    public override string LogText(DiplomaticAction action)
    {
        string subject = AbilityRules.TranslateResourceString(action.GetEngine(), S: PeaceOfferText);
        return Outcome(accepted: action.Source == action.GetEngine().StrategicMap.SeatedPlayer ? AcceptedLine(subject, engine: action.GetEngine()) : AbilityRules.TranslateResourceString(action.GetEngine(), S: GameTables.PeaceText), action: action, proposed: subject, subject: subject, otherwise: "");
    }

    public override string LoggedSample => "SFX\\EVENTS\\MESSAGE2.WAV";

    public override void DefaultMessage(DiplomaticMessageText text, DiplomaticActionReaction reaction, DiplomaticRelation relation)
        => text.Exchange(reaction, proposedTextNumber: relation == DiplomaticRelation.Unknown ? 103 : 154, acceptedTextNumber: 127, rejectedTextNumber: 130);

    public override void Sent(DiplomaticAction action) => Deliver(action);

    public override bool LapsesUnanswered(DiplomaticAction action)
        => Relation(action.Source, second: action.Target, engine: action.GetEngine()!) != DiplomaticRelation.Peace;

    public override void Accepted(DiplomaticAction action)
    {
        action.GetEngine().StrategicMap.Players.SetDiplomaticRelation(action.Source, otherPlayer: action.Target, relation: DiplomaticRelation.Peace);
        Broadcast(action, excludedPlayerNumber: -1, viewer: action.Source);
        RemoveTargetLog(action);
    }

    public override DiplomaticActionReaction RejectReaction(DiplomaticAction action)
        => Relation(action.Source, second: action.Target, engine: action.GetEngine()!) != DiplomaticRelation.Peace ? DiplomaticActionReaction.Reject : DiplomaticActionReaction.Ignore;

    public override void AnswerAI(DiplomaticAction action, PlayerId? player, DiplomaticRelation relation, List<byte> idealPeace, List<byte> idealWar)
    {
        string errorText = "";
        int sourcePlayerNumber = PlayerIdExtensions.ToOriginal(action.Source);
        int targetPlayerNumber = PlayerIdExtensions.ToOriginal(action.Target);
        DiplomaticAction lastAction = action.GetEngine().StrategicMap.Players.GetPlayers(targetPlayerNumber).DiplomaticActions.FindLastAction(Kind, reaction: DiplomaticActionReaction.None, source: PlayerId.FromOriginal(targetPlayerNumber), target: PlayerId.FromOriginal(sourcePlayerNumber), otherPlayerNumber: -1);
        if (idealPeace.IndexOf((byte)sourcePlayerNumber) != -1 || (lastAction is not null && action.GetEngine().StrategicMap.Day - lastAction.Day <= 1))
        {
            _ = action.GetEngine().StrategicMap.Players.GetPlayers(targetPlayerNumber).AIControl.CanOfferPeace(PlayerId.FromOriginal((byte)sourcePlayerNumber))
                ? action.Accept(errorText)
                : action.Reject(errorText);
        }
        else
        {
            if (action.GetEngine().StrategicMap.Players.GetPlayers(targetPlayerNumber).AIControl.CanOfferPeace(PlayerId.FromOriginal((byte)sourcePlayerNumber)))
            {
                StrategicMap strategicMap = action.GetEngine().StrategicMap;
                if (strategicMap.Players.GetDiplomaticRelationCount(PlayerId.FromOriginal((sbyte)(byte)sourcePlayerNumber), relations: DiplomaticRelations.Peace | DiplomaticRelations.Alliance) + 1 < strategicMap.Players.GetDiplomaticRelationCount(PlayerId.FromOriginal((sbyte)(byte)sourcePlayerNumber), relations: DiplomaticRelations.War))
                {
                    lastAction = strategicMap.Players.GetPlayers(targetPlayerNumber).DiplomaticActions.FindLastAction(Kind, reaction: DiplomaticActionReaction.Reject, source: PlayerId.FromOriginal(sourcePlayerNumber), target: PlayerId.FromOriginal(targetPlayerNumber), otherPlayerNumber: -1);
                    if (lastAction is null || action.GetEngine().StrategicMap.Day - lastAction.Day > 8)
                    {
                        // Port mode counts gold and mana. The original counts gold twice
                        // (deviations.md section 98).
                        _ = action.GetEngine().StrategicMap.Random(3) == 1 && action.GetEngine().StrategicMap.Random(250) + 100 < action.EscrowGold + (GateSwitches.EmulateOriginalBugs ? action.EscrowGold : action.EscrowMana)
                            ? action.Accept(errorText)
                            : action.Reject(errorText);
                    }
                    else
                    {
                        _ = action.Reject(errorText);
                    }
                }
                else
                {
                    _ = action.Reject(errorText);
                }
            }
            else
            {
                _ = action.Reject(errorText);
            }
        }
    }

    public override void RefusedAI(DiplomaticAction action)
    {
        DiplomaticRelation diplomaticRelation = Relation(action.Source, second: action.Target, engine: action.GetEngine()!);
        if (diplomaticRelation is not (DiplomaticRelation.Peace or DiplomaticRelation.War))
        {
            DiplomaticAction warDeclaration = action.GetEngine().StrategicMap.Players.GetPlayers(action.Source).CreateDiplomaticAction(new DeclareWar(), action.Target, other: null);
            if (warDeclaration is not null)
            {
                RefCountedInitialization.HandOffAndRelease(warDeclaration, handOff: () =>
                {
                    string errorText = "";
                    _ = warDeclaration.Send(ref errorText);
                });
            }
        }
    }

    public override int RelationModifier(DiplomaticAction action, PlayerId? player, int raceIndex)
    {
        if (Relation(action.Source, second: action.Target, engine: action.GetEngine()!) != DiplomaticRelation.Peace)
        {
            if (player == action.Source)
            {
                return RaceModifier(action.Target, raceIndex: raceIndex, modifier: 10, engine: action.GetEngine()!);
            }

            if (player == action.Target)
            {
                return RaceModifier(action.Source, raceIndex: raceIndex, modifier: 10, engine: action.GetEngine()!);
            }
        }

        return 0;
    }

    internal static string OfferPeaceText { get; } = "Offer peace";
    internal static string PeaceOfferText { get; } = "Peace offer";
}

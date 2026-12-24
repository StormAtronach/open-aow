using System.Collections.Immutable;
using Aow.Game.Combat;
using Aow.Game.Session;
using Aow.Rtl;

namespace Aow.Game.Magic.Abilities;

internal static class CombatAbilityTables
{
    internal static ImmutableArray<AbilityId> CommandingPriorityAbilityIds { get; } = [AbilityId.Seduce, AbilityId.Dominate, AbilityId.Charm];

    internal static ImmutableArray<AbilityId> CommandingStrengthAbilityIds { get; } = [AbilityId.Seduce, AbilityId.Dominate, AbilityId.Charm];

    internal static CombatSideIndex GetCombatSide(int attackerPlayerNumber, int attackerRelation, PlayerId? defender, int defenderRelation, sbyte playerNumber, int relation, GameEngine engine)
    {
        return playerNumber != 0 && attackerPlayerNumber == 0 && defender == PlayerId.Independent ? CombatSideIndex.Neutral
            : playerNumber == attackerPlayerNumber && (playerNumber != 0 || attackerRelation == relation)
                ? CombatSideIndex.Attacker
                : playerNumber == PlayerIdExtensions.ToOriginal(defender) && (playerNumber != 0 || defenderRelation == relation)
                    ? CombatSideIndex.Defender
                    : playerNumber == 0
                        ? attackerPlayerNumber != 0 && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)attackerPlayerNumber), independentRelation: attackerRelation.TruncateToSByte(), otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: relation, engine: engine) == DiplomaticRelation.Peace && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(defender)), independentRelation: defenderRelation, otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: relation, engine: engine) != DiplomaticRelation.Peace
                            ? CombatSideIndex.Attacker
                            : defender != PlayerId.Independent && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(defender)), independentRelation: defenderRelation, otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: relation, engine: engine) == DiplomaticRelation.Peace && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)attackerPlayerNumber), independentRelation: attackerRelation.TruncateToSByte(), otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: relation, engine: engine) != DiplomaticRelation.Peace
                                ? CombatSideIndex.Defender
                                : CombatSideIndex.Neutral
                        : attackerPlayerNumber != 0 && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)attackerPlayerNumber), independentRelation: attackerRelation.TruncateToSByte(), otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: relation, engine: engine) == DiplomaticRelation.Alliance && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(defender)), independentRelation: defenderRelation, otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: relation, engine: engine) != DiplomaticRelation.Alliance
                            ? CombatSideIndex.Attacker
                            : defender != PlayerId.Independent && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(defender)), independentRelation: defenderRelation, otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: relation, engine: engine) == DiplomaticRelation.Alliance && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)attackerPlayerNumber), independentRelation: attackerRelation.TruncateToSByte(), otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: relation, engine: engine) != DiplomaticRelation.Alliance
                                ? CombatSideIndex.Defender
                                : CombatSideIndex.Neutral;
    }
}

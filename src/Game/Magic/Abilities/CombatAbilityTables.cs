using System.Collections.Immutable;
using Aow.Game.Combat;
using Aow.Game.Session;
using Aow.Rtl;

namespace Aow.Game.Magic.Abilities;

internal static class CombatAbilityTables
{
    internal static ImmutableArray<AbilityId> CommandingPriorityAbilityIds { get; } = [AbilityId.Seduce, AbilityId.Dominate, AbilityId.Charm];

    internal static ImmutableArray<AbilityId> CommandingStrengthAbilityIds { get; } = [AbilityId.Seduce, AbilityId.Dominate, AbilityId.Charm];

    internal static CombatSideIndex GetCombatSide(int attacker, int attackerRelation, PlayerId? defender, int defenderRelation, sbyte player, int relation, GameEngine engine)
    {
        return player != 0 && attacker == 0 && defender == PlayerId.Independent ? CombatSideIndex.Neutral
            : player == attacker && (player != 0 || attackerRelation == relation)
                ? CombatSideIndex.Attacker
                : player == PlayerIdExtensions.ToOriginal(defender) && (player != 0 || defenderRelation == relation)
                    ? CombatSideIndex.Defender
                    : player == 0
                        ? attacker != 0 && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)attacker), independentRelation: attackerRelation.TruncateToSByte(), otherPlayer: PlayerId.FromOriginal(player), otherIndependentRelation: relation, engine: engine) == DiplomaticRelation.Peace && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(defender)), independentRelation: defenderRelation, otherPlayer: PlayerId.FromOriginal(player), otherIndependentRelation: relation, engine: engine) != DiplomaticRelation.Peace
                            ? CombatSideIndex.Attacker
                            : defender != PlayerId.Independent && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(defender)), independentRelation: defenderRelation, otherPlayer: PlayerId.FromOriginal(player), otherIndependentRelation: relation, engine: engine) == DiplomaticRelation.Peace && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)attacker), independentRelation: attackerRelation.TruncateToSByte(), otherPlayer: PlayerId.FromOriginal(player), otherIndependentRelation: relation, engine: engine) != DiplomaticRelation.Peace
                                ? CombatSideIndex.Defender
                                : CombatSideIndex.Neutral
                        : attacker != 0 && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)attacker), independentRelation: attackerRelation.TruncateToSByte(), otherPlayer: PlayerId.FromOriginal(player), otherIndependentRelation: relation, engine: engine) == DiplomaticRelation.Alliance && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(defender)), independentRelation: defenderRelation, otherPlayer: PlayerId.FromOriginal(player), otherIndependentRelation: relation, engine: engine) != DiplomaticRelation.Alliance
                            ? CombatSideIndex.Attacker
                            : defender != PlayerId.Independent && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(defender)), independentRelation: defenderRelation, otherPlayer: PlayerId.FromOriginal(player), otherIndependentRelation: relation, engine: engine) == DiplomaticRelation.Alliance && AbilityRules.DiplomaticRelation(PlayerId.FromOriginal((sbyte)attacker), independentRelation: attackerRelation.TruncateToSByte(), otherPlayer: PlayerId.FromOriginal(player), otherIndependentRelation: relation, engine: engine) != DiplomaticRelation.Alliance
                                ? CombatSideIndex.Defender
                                : CombatSideIndex.Neutral;
    }
}

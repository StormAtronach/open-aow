
using Aow.Game.Combat;
using Aow.Game.Session;
using Aow.Game.Units;

using Aow.Game.World.Map;

namespace Aow.Game.Magic.Abilities;

internal static class RosterTables
{

    internal static int GetUnitIndexAIPriority(int unitIndex, PlayerId? player, int relation, GameEngine engine)
    {
        GamePack gamePack = engine.GamePack;
        UnitResource? resource = gamePack.UnitResources.GetUnitResourceOrNull(unitIndex);
        int result;
        if (resource is not null && resource.GetTransportCapacity() == 0)
        {
            int relationValue;
            if (player != PlayerId.Independent)
            {
                if (resource.Race != -1)
                {
                    relationValue = engine.StrategicMap.Races.GetRace(resource.Race).GetPlayerRelationValue(player);
                }
                else
                {
                    Player relationPlayer = engine.StrategicMap.Players.GetPlayers(player);
                    Alignment alignment = gamePack.RaceResources.GetRaceResource(relationPlayer.PlayerRace).Alignment;
                    relationValue = AlignmentTables.AlignmentStatusValues[(int)resource.Alignment][(int)alignment];
                }
            }
            else
            {
                Alignment independentAlignment = AbilityRules.IndependentRelationToAlignment(relation, engine: engine);
                relationValue = AlignmentTables.AlignmentStatusValues[(int)resource.Alignment][(int)independentAlignment];
            }

            if (relationValue >= 50)
            {
                Unit unit = new(null)
                {
                    Holder = engine
                };
                unit.SetUnitResource(resource);
                HypotheticalUnit defaultUnit = new(null) { Holder = engine };
                defaultUnit.MakeDefaultLevelUnit(1);
                if (unit.GetCombatValue(defaultUnit, mode: 0) > 0)
                {
                    result = (unit.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall) / 100) + (resource.Level * 100) + (resource.Moves * 10) + (relationValue / 2);
                    if (resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.ShootJavelin) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.ShootBlackJavelin))
                    {
                        result += 100;
                    }

                    if (resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.PhysicalImmunity))
                    {
                        result += 150;
                    }

                    StrategicMap? strategicMap = engine.StrategicMapOrNull;
                    if (strategicMap is not null && strategicMap.Day > 20 && (resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.MagicStrike) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.HolyStrike) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.DeathStrike) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.MagicBolts) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.BlackBreath) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.DivineBreath)))
                    {
                        result += 100;
                    }

                    if (resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.Flying) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.WallClimbing) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.PassWall) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.HurlBoulder) || resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.FireCannon) || (resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.WallCrushing) && resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.Strike)))
                    {
                        result += 100;
                    }

                    if (resource.Abilities[(int)Unit.Rank.None].GetAbilitySetAt(AbilityId.SelfDestruct))
                    {
                        result /= 2;
                    }
                }
                else
                {
                    result = -1;
                }

                defaultUnit.Dispose();
                unit.Dispose();
            }
            else
            {
                return -1;
            }
        }
        else
        {
            return -1;
        }

        return result;
    }

    internal static HeroTypes AllHeroTypes { get; } = HeroTypes.Hero | HeroTypes.Leader | HeroTypes.HeroLeader | HeroTypes.Merchant;

}

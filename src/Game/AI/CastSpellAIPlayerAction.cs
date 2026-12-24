// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

using Aow.Game.Magic.Spells;

using Aow.Game.Session;

namespace Aow.Game.AI;

public class CastSpellAIPlayerAction : AIPlayerAction, IAIPlayerActionClass
{
    // Spells.PAS:1543
    // state, casting heroes, idle heroes, pending hero IDs, candidate actions
    public CastSpellAIPlayerAction(CustomNode? owner) : base(owner)
    {
        _castingHeroes = [];
        _idleHeroes = [];
        _pendingHeroes = [];
        _castSpellActions = new AICastSpellActionList(null) { Holder = CreationHolder() };
    }

    private int _state;
    private readonly List<int> _castingHeroes;
    private readonly List<int> _idleHeroes;
    private readonly List<int> _pendingHeroes;
    private readonly AICastSpellActionList _castSpellActions;

    // Spells.PAS:1551
    public override void Dispose()
    {
        _castSpellActions.Dispose();
        base.Dispose();
    }

    // Spells.PAS:1561
    public override bool Activate()
    {
        bool result = base.Activate();
        Player player = Control.Player;
        if (player.PlayerIndex != PlayerId.Independent)
        {
            _state = 0;
            for (int i = 0, last = player.Heroes.GetCount() - 1; i <= last; i++)
            {
                Hero hero = player.Heroes.GetHero(i);
                if (hero.GetAbilityEnabled(AbilityId.SpellCasting) && hero.Owner is not null)
                {
                    (hero.CastingSpellId is null ? _idleHeroes : _castingHeroes).Add(hero.UnitId);
                }
            }
        }

        return result;
    }

    // Spells.PAS:1678
    public override bool Process()
    {
        Player player = Control.Player;
        if (player.PlayerIndex != PlayerId.Independent)
        {
            while (_state != -1 && GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 0 && !player.GetBusy())
            {
                ProcessStates();
            }

            return _state != -1;
        }
        else
        {
            return false;
        }
    }

    // Spells.PAS:1581
    public void PrefetchCastSpellActions(Hero hero)
    {
        SpellList spells = new();
        Control.Player.MagicControl.ListSpells(spells, spellTypes: SpellTypes.Unit | SpellTypes.Global);
        for (int i = 0, last = spells.GetCount() - 1; i <= last; i++)
        {
            // The magic control lists only spells.
            if (hero.CastingTurns(spells[i]!) < 8)
            {
                spells[i]!.AIPrefetchCastSpellActions(hero, actions: _castSpellActions);
            }
        }
    }

    // Spells.PAS:1593
    public int CastingHeroesMax()
    {
        Player player = Control.Player;
        return (player.MagicControl.Mana / 250) + 1;
    }

    // Spells.PAS:1600
    public void ProcessStates()
    {
        Hero? hero;
        bool done;
        switch (_state)
        {
            case 0:
                if (_castingHeroes.Count != 0)
                {
                    _pendingHeroes.Clear();
                    _pendingHeroes.AddRange(_castingHeroes);
                    _state += 1;
                }
                else
                {
                    _state = 2;
                }

                break;
            case 1:
                if (_pendingHeroes.Count != 0)
                {
                    done = false;
                    int heroId = _pendingHeroes[0];
                    hero = GetEngine().StrategicMap.UnitControl.FindUnit<Hero>(heroId);
                    if (hero is not null && hero.Owner is not null && (((byte)hero.UnitStatus) & 16) == 0)
                    {
                        if (hero.CastingSpellId is not null)
                        {
                            done = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(hero.CastingSpellId))].AIExecuteCastSpellAction(hero);
                        }

                        if (!done)
                        {
                            _idleHeroes.Add(hero.UnitId);
                            _ = _castingHeroes.Remove(hero.UnitId);
                            _ = hero.ExecuteCancelCasting();
                        }
                    }

                    _pendingHeroes.RemoveAt(0);
                }
                else
                {
                    _state += 1;
                }

                break;
            case 2:
                int castingHeroesMax = CastingHeroesMax();
                if (_castingHeroes.Count < castingHeroesMax && _idleHeroes.Count != 0)
                {
                    _pendingHeroes.Clear();
                    _pendingHeroes.AddRange(_idleHeroes);
                    _castSpellActions.Clear();
                    _state += 1;
                }
                else
                {
                    _state = -1;
                }

                break;
            case 3:
                if (_pendingHeroes.Count != 0)
                {
                    int heroId = _pendingHeroes[0];
                    hero = GetEngine().StrategicMap.UnitControl.FindUnit<Hero>(heroId);
                    if (hero is not null && (((byte)hero.UnitStatus) & 16) == 0)
                    {
                        PrefetchCastSpellActions(hero);
                    }

                    _pendingHeroes.RemoveAt(0);
                }
                else
                {
                    _state += 1;
                }

                break;
            case 4:
                if (_castSpellActions.GetCount() != 0)
                {
                    _castSpellActions.SortOnPriority();
                    done = false;
                    while (!done && _castSpellActions.GetCount() != 0)
                    {
                        int candidateCount = 0;
                        while (true)
                        {
                            bool isNearBest = candidateCount < _castSpellActions.GetCount();
                            if (isNearBest)
                            {
                                AICastSpellAction action = _castSpellActions.GetCastSpellActions(candidateCount);
                                AICastSpellAction bestAction = _castSpellActions.GetCastSpellActions(0);
                                isNearBest = action.Priority >= bestAction.Priority * 0.75;
                            }

                            if (!isNearBest)
                            {
                                break;
                            }

                            candidateCount += 1;
                        }

                        int index = GetEngine().StrategicMap.Random(candidateCount);
                        AICastSpellAction chosenAction = _castSpellActions.GetCastSpellActions(index);
                        hero = GetEngine().StrategicMap.UnitControl.FindUnit<Hero>(chosenAction.SourceUnitId);
                        if (hero is not null && (((byte)hero.UnitStatus) & 16) == 0)
                        {
                            AICastSpellAction action = _castSpellActions.GetCastSpellActions(index);
                            if (GetEngine().GamePack.SpellControl[action.SpellId].AIExecuteCastSpellAction(hero))
                            {
                                _castingHeroes.Add(hero.UnitId);
                                _ = _idleHeroes.Remove(hero.UnitId);
                                done = true;
                            }
                        }

                        _castSpellActions.GetCastSpellActions(index).Dispose();
                    }

                    _state = done ? 2 : -1;
                }
                else
                {
                    _state = -1;
                }

                break;
            default:
                break;
        }
    }

    // Spells.PAS:1559
    public static new int Priority => 23;

}

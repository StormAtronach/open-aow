// Translated from CitySpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

using Aow.Game.World.Structures;

namespace Aow.Game.Magic.Spells;

// enchantment ID, enchantment setting, AI priority, AI budget, AI cast situations
public class CityEnchantmentSpell(CustomNode? owner, EngineObject holder, SpellId spellId) : CityTargetSpell(owner, holder: holder, spellId: spellId)
{
    public CityEnchantmentId EnchantmentId { get; protected init; }
    public int EnchantmentDispelMana { get; protected init; }
    public int AIPriority { get; protected init; } = -1;
    public int AIBudget { get; protected init; }
    public CityEnchantmentCastSpellSituations AICastSituation { get; protected init; }

    // CitySpells.pas:576
    protected override bool ExecuteTokenEvent(CityTargetSpellTokenEvent eventValue, Troop source, int executeCount)
    {
        City targetCity = eventValue.GetSelectedCity();
        CityEnchantment enchantment = new(null)
        {
            Holder = CreationHolder(),
            CityEnchantmentId = EnchantmentId,
            EnchantmentManaUpkeep = ManaUpkeep
        };
        MapCoordinate mapCoordinate = targetCity.Owner.MapCoordinate;
        enchantment.EnchantmentLocation = mapCoordinate;
        enchantment.DispelMana = EnchantmentDispelMana;
        enchantment.PlayerIndex = source.Player;
        targetCity.ActivateEnchantment(enchantment);
        PlayDefaultCityEffects(eventValue.Source, targetCity);
        CastingDone(source, mana: eventValue.EventMana);
        return false;
    }

    // CitySpells.pas:594
    public override void AIPrefetchCastSpellActions(Troop source, AICastSpellActionList actions)
    {
        if (AIPriority != -1)
        {
            MapCoordinate coordinate56 = source.GetLocation();
            int x = coordinate56.X;
            int y = coordinate56.Y;
            int l = coordinate56.MapLevel;
            City? targetCity = GetEngine().StrategicMap.MapContainer.GetField(x, y, l).FindNoneTransparentHexSprite<City>();
            bool condition = targetCity is not null;
            if (condition)
            {
                // The condition says that the city is there.
                condition = AIRequestCastSpellExpense(upkeep: targetCity!.AICityEnchantmentUpkeepPriority(EnchantmentId), source: source, budget: BaseManaCost, mana: ManaUpkeep);
            }

            bool valid = condition;
            // { Original uses mana upkeep for mana and city priority for upkeep. }
            // Valid from here on says that the city is there.
            valid = valid && ValidTargetCity(source, targetCity!);
            string reason = "";
            valid = valid && source.CanCastSpell(SpellId, ref reason);
            if (valid)
            {
                if ((AICastSituation.Contains(CityEnchantmentCastSpellSituations.LeaderInCity) && source is Leader) || (AICastSituation.Contains(CityEnchantmentCastSpellSituations.Hex4City) && targetCity!.Size == 4) || (AICastSituation.Contains(CityEnchantmentCastSpellSituations.Hex3City) && targetCity!.Size == 3))
                {
                    AICastSpellAction action = CreateCastSpellAction();
                    SetupCastSpellAction(source, action);
                    action.Priority = AIPriority;
                    action.SetOwner(actions);
                }
            }
        }
    }

    // CitySpells.pas:623
    public override bool AIExecuteCastSpellAction(Troop source)
    {
        string reason = "";
        MapCoordinate coordinate57 = source.GetLocation();
        int x = coordinate57.X;
        int y = coordinate57.Y;
        int l = coordinate57.MapLevel;
        City? targetCity = GetEngine().StrategicMap.MapContainer.GetField(x, y, l).FindNoneTransparentHexSprite<City>();
        if (targetCity is not null && ValidTargetCity(source, targetCity) && source.CanCastSpell(SpellId, ref reason))
        {
            _ = AICastSpellExpenseMade(source, budget: BaseManaCost, mana: ManaUpkeep, upkeep: AIBudget);
            if (source.CanCastSpellInstantly(SpellId, mana: BaseManaCost, ref reason))
            {
                return TargetSelected(source, x, y, l);
            }
            else
            {
                if (source.GetCastingSpellId() != SpellId)
                {
                    _ = source.ExecuteStartCasting(SpellId);
                    return true;
                }
                else
                {
                    return true;
                }
            }
        }
        else
        {
            return false;
        }
    }

    // CitySpells.pas:570
    public override bool ValidTargetCity(Troop source, City targetCity) => base.ValidTargetCity(source, targetCity) && !targetCity.Enchantments.Contains(EnchantmentId.ToFlag());

    // CitySpells.pas:560
    public override CityTargetSpellTokenEvent CreateTokenEvent()
        => RefCountedInitialization.Run(
            () => new CityEnchantmentSpellTokenEvent(null),
            initialize: built => built.Holder = CreationHolder());

    // CitySpells.pas:565
    public override bool SetupTokenEvent(CityTargetSpellTokenEvent eventValue, Troop source, int X, int Y, int L) => base.SetupTokenEvent(eventValue, source, X, Y, L);
}

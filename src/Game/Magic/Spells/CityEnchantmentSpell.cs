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
    protected override bool ExecuteTokenEvent(CityTargetSpellTokenEvent tokenEvent, Troop source, int executeCount)
    {
        City targetCity = tokenEvent.GetSelectedCity();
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
        PlayDefaultCityEffects(tokenEvent.Source, targetCity);
        CastingDone(source, mana: tokenEvent.EventMana);
        return false;
    }

    // CitySpells.pas:594
    public override void AIPrefetchCastSpellActions(Troop source, AICastSpellActionList actions)
    {
        if (AIPriority != -1)
        {
            MapCoordinate location = source.GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            City? targetCity = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel).FindNoneTransparentHexSprite<City>();
            bool isAffordable = targetCity is not null;
            if (isAffordable)
            {
                // The condition says that the city is there.
                isAffordable = AIRequestCastSpellExpense(upkeep: targetCity!.AICityEnchantmentUpkeepPriority(EnchantmentId), source: source, budget: GetCastingManaWithOriginalSlip(), mana: ManaUpkeep);
            }

            bool canCast = isAffordable;
            // { Original uses mana upkeep for mana and city priority for upkeep. }
            // Valid from here on says that the city is there.
            canCast = canCast && ValidTargetCity(source, targetCity!);
            string reason = "";
            canCast = canCast && source.CanCastSpell(SpellId, ref reason);
            if (canCast)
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
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        City? targetCity = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel).FindNoneTransparentHexSprite<City>();
        if (targetCity is not null && ValidTargetCity(source, targetCity) && source.CanCastSpell(SpellId, ref reason))
        {
            _ = AICastSpellExpenseMade(source, budget: GetCastingManaWithOriginalSlip(), mana: ManaUpkeep, upkeep: AIBudget);
            if (source.CanCastSpellInstantly(SpellId, mana: GetCastingManaWithOriginalSlip(), ref reason))
            {
                return TargetSelected(source, x, y, mapLevel);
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
    public override bool SetupTokenEvent(CityTargetSpellTokenEvent tokenEvent, Troop source, int x, int y, int mapLevel) => base.SetupTokenEvent(tokenEvent, source, x, y, mapLevel);
}

// Translated from SummonSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Magic.Spells;

// AIBasePriority, UnitIndices
public class SummonSpell : Spell
{

    public int AIBasePriority { get; protected init; }
    public UnitIndexList UnitIndices { get; }

    // SummonSpells.pas:249
    public override void Dispose() => base.Dispose();

    // SummonSpells.pas:241
    public SummonSpell(CustomNode? owner, EngineObject holder, SpellId spellId) : base(owner, holder: holder, spellId: spellId)
    {
        UnitIndices = new UnitIndexList();
        SpellType = SpellType.Global;
        AIBasePriority = -1;
    }

    // SummonSpells.pas:288
    public override void AIPrefetchCastSpellActions(Troop source, AICastSpellActionList actions)
    {
        if (AIBasePriority != -1)
        {
            bool canCast = AIRequestCastSpellExpense(upkeep: AIUpkeepPriority, source: source, budget: GetCastingManaWithOriginalSlip(), mana: ManaUpkeep);
            string reason = "";
            canCast = canCast && source.CanCastSpell(SpellId, ref reason);
            if (canCast)
            {
                AICastSpellAction action = CreateCastSpellAction();
                SetupCastSpellAction(source, action);
                action.Priority = AIBasePriority;
                action.SetOwner(actions);
            }
        }
    }

    // SummonSpells.pas:308
    public override bool AIExecuteCastSpellAction(Troop source)
    {
        string reason = "";
        if (source.CanCastSpell(SpellId, ref reason))
        {
            _ = AICastSpellExpenseMade(upkeep: AIUpkeepPriority, source: source, budget: GetCastingManaWithOriginalSlip(), mana: ManaUpkeep);
            if (source.CanCastSpellInstantly(SpellId, mana: GetCastingManaWithOriginalSlip(), ref reason))
            {
                return Activate(source);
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

    // SummonSpells.pas:266
    public override bool Activate(Troop source)
    {
        string reason = "";
        if (CanActivate(source, messageText: ref reason))
        {
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            SummonSpellTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new SummonSpellTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: GetCastingManaWithOriginalSlip());
                    SetupSummonSpellTokenEvent(built);
                    tokenControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenControl.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    // SummonSpells.pas:261
    public virtual void SetupSummonSpellTokenEvent(SummonSpellTokenEvent tokenEvent)
    {
        int random = Random(UnitIndices.Count);
        // A spell without units draws Random(0), which is 0, and reads the list default past the end, -1 unless a load stored another.
        int unitIndex = UnitIndices.GetUnitIndex(random);
        tokenEvent.UnitIndices.Items.Add(unitIndex);
    }

    // SummonSpells.pas:283
    public int AIUpkeepPriority
    {
        get
        {
            // A spell without units reads the list default past the end, -1 unless a load stored another.
            int unitIndex = UnitIndices.GetUnitIndex(0);
            return GetEngine().GamePack.AbilityControl.GetAbility<SummonedAbility>(AbilityId.Summoned).UnitIndexToAIUpkeepPriority(unitIndex);
        }
    }

    // SummonSpells.pas:255
    public int GetDispelResistance(Troop? troop) => SummonedAbility.GetDefaultDispelResistance(troop);
}

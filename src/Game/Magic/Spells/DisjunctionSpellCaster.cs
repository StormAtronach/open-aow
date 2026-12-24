// Translated from GlobalSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Magic.Spells;

// enchantment ID, dispel chance. inherited spell ID, source unit ID, references
public class DisjunctionSpellCaster(CustomNode? owner) : SpellCaster(owner)
{

    public override SpellCasterView InputView => SpellCasterView.Disjunction;

    public int EnchantmentId { get; set; }
    public int DispelChance { get; private set; } = 50;

    // GlobalSpells.pas:868
    public override bool CanCast(ref string reason)
    {
        // FPlayer is on TAbstractUnit. FCastingProgress is on THero, so only that read tests for a hero.
        bool result = base.CanCast(ref reason);
        Troop? source = GetEngine().StrategicMap.UnitControl.FindUnit(CasterSourceId);
        if (result && SelectedEnchantment() is not null)
        {
            // The test above found the enchantment.
            if (!GetEngine().StrategicMap.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.SpellWard) || SelectedEnchantment()!.EnchantmentType == GlobalEnchantmentType.SpellWard)
            {
                // The base test found the caster.
                if (!GetEngine().StrategicMap.Players.GetPlayers(source!.Player).MagicControl.GetCheatEnabled())
                {
                    if (source is Hero hero)
                    {
                        Spell? spell = GetEngine().GamePack.SpellControl[SpellId.Disjunction];
                        int mana = GetMana();
                        if (GetEngine().StrategicMap.Players.GetPlayers(source.Player).MagicControl.Mana + hero.CastingProgress >= spell.GetCastingManaWithOriginalSlip() + mana)
                        {
                            return true;
                        }
                        else
                        {
                            result = false;
                            reason = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NotEnoughManaText);
                        }
                    }
                }
                else
                {
                    return true;
                }
            }
            else
            {
                result = false;
                reason = AbilityRules.TranslateResourceString(GetEngine(), S: CannotDispelWhenSpellWardIsActiveText);
            }
        }
        else
        {
            if (result && !GateSwitches.EmulateOriginalBugs)
            {
                reason = EnchantmentNoLongerActiveText;
            }

            return false;
        }

        return result;
    }

    // GlobalSpells.pas:901
    public override bool Cast()
    {
        string reason = "";
        if (CanCast(ref reason))
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            // CanCast found the caster.
            Troop source = strategicMap.UnitControl.FindUnit(CasterSourceId)!;
            if (!strategicMap.Players.GetPlayers(source.Player).GetBusy())
            {
                // The initialize step below sets it.
                TokenControl eventValueControl = null!;
                DisjunctionTokenEvent eventValue = RefCountedInitialization.Run(
                    () => new DisjunctionTokenEvent(null),
                    initialize: built =>
                    {
                        built.Holder = CreationHolder();
                        Spell? spell = GetEngine().GamePack.SpellControl[SpellId.Disjunction];
                        built.Initialize(CasterSpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: spell.GetCastingManaWithOriginalSlip());
                        built.EnchantmentId = EnchantmentId;
                        built.DispelChance = DispelChance;
                        eventValueControl = strategicMap.TokenManager.GetTokenControl(source.Player);
                    });
                RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
                return true;
            }
            else
            {
                return false;
            }
        }
        else
        {
            GetEngine().StrategicMap.ShowMessage(reason);
        }

        return false;
    }

    // GlobalSpells.pas:812
    public void SetEnchantmentId(int value) => EnchantmentId = value;

    // GlobalSpells.pas:817
    public GlobalEnchantment? SelectedEnchantment()
    {
        int index = GetEngine().StrategicMap.GlobalMagicControl.IndexOfId(EnchantmentId);
        return index != -1 ? GetEngine().StrategicMap.GlobalMagicControl.Enchantments.GetEnchantments(index) : null;
    }

    // GlobalSpells.pas:828
    public int GetMana()
    {
        GlobalEnchantment? enchantment = SelectedEnchantment();
        return enchantment is not null ? Round((double)(enchantment.DispelMana * 0.02) * DispelChance) : -1;
    }

    // GlobalSpells.pas:839
    public void SetDispelChance(int value)
    {
        DispelChance = value;
        if (DispelChance < 1)
        {
            DispelChance = 1;
        }

        if (DispelChance > 75)
        {
            DispelChance = 75;
        }
    }

    // GlobalSpells.pas:846
    public int DispelChanceMax => 75;

    // GlobalSpells.pas:851
    public bool GetEnoughMana()
    {
        // FPlayer is on TAbstractUnit. FCastingProgress is on THero, so only that read tests for a hero.
        Troop? source = Source;
        if (source is not null && SelectedEnchantment() is not null)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (!strategicMap.Players.GetPlayers(source.Player).MagicControl.GetCheatEnabled())
            {
                if (source is Hero hero)
                {
                    int mana2 = strategicMap.Players.GetPlayers(source.Player).MagicControl.Mana + hero.CastingProgress;
                    Spell? spell = GetEngine().GamePack.SpellControl[SpellId.Disjunction];
                    int mana = GetMana();
                    if (mana2 >= spell.GetCastingManaWithOriginalSlip() + mana)
                    {
                        return true;
                    }
                }
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    internal static string CannotDispelWhenSpellWardIsActiveText { get; } = "Cannot dispel when Spell Ward is active";

    internal static string EnchantmentNoLongerActiveText { get; } = "The enchantment can no longer be chosen";

}

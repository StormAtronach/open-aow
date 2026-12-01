#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;
using Aow.Game.Session;
using Aow.Rtl;

namespace Aow.Game.Magic.Abilities.Passive;

// inherited name, ability ID, selection types, ability type, duration mode. duration data
// countdown, player index
public class CrusaderAbility : DurationAbility
{
    // PassiveAb.pas:703
    public CrusaderAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_crusaderText);
        AbilityId = AbilityId.Crusader;
        AbilityType = AbilityType.Handicap;
        DurationMode = DurationMode.Day;
        SelectionTypes = AbilitySelectionTypes.None;
    }

    // PassiveAb.pas:724
    public override void NewTurn(AbilityOwner owner, PlayerId player)
    {
        if (DurationMode == DurationMode.Day)
        {
            DurationAbilityData data = GetData(owner);
            if (data is not null && data.Duration != 0 && data.PlayerIndex == player)
            {
                data.Duration = (data.Duration - 1).TruncateToByte();
            }
        }
    }

    // PassiveAb.pas:713
    public override bool Remove(AbilityOwner owner)
    {
        bool result = base.Remove(owner);
        if (owner is Troop troop)
        {
            if (troop.CanRetire)
            {
                using (troop.PinOperation())
                {
                    troop.Retire();
                    troop.Killed();
                }
            }
            else
            {
                troop.Killed();
            }
        }

        return result;
    }

    // PassiveAb.pas:719
    public override int TotalDuration => 3;

    private static readonly string s_crusaderText = "Crusader";
}

#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

using Aow.Game.Magic.Spells;

using Aow.Game.Session;

using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.AI;

public class ResearchSpellAIPlayerAction(CustomNode owner) : AIPlayerAction(owner), IAIPlayerActionClass
{

    // Spells.PAS:1504
    public override bool Process()
    {
        if (Control.Player.PlayerIndex != PlayerId.Independent && Control.Player.MagicControl.ResearchSpellId is null)
        {
            SpellList spells = new();
            DoubleItemList choices = [];
            Control.Player.MagicControl.ListResearchSpells(spells, spellTypes: SpellTypes.Combat | SpellTypes.Unit | SpellTypes.Global);
            for (int i = 0, last = spells.GetCount() - 1; i <= last; i++)
            {
                int value = (spells[i].CastDuration * 100) + 100;
                Spell spell = spells[i];
                int netPowerToResearch = Control.Player.MagicControl.GetNetPowerToResearch();
                value -= Control.Player.MagicControl.ResearchTurns(netPowerToResearch, points: spell.ResearchCost);
                if (value <= 0)
                {
                    value = 1;
                }

                _ = choices.AddAbility(spells[i].SpellId.Value, value);
            }

            if (choices.Count != 0)
            {
                RandSeed = GetEngine().StrategicMap.Random(16777215);
                int index = choices.RandomChanceItemB(0);
                DoubleItemList.DoubleItem item = choices[index];
                _ = Control.Player.MagicControl.ExecuteResearchSpell(SpellId.FromOriginal(item.First));
            }
        }

        return false;
    }

    // Spells.PAS:1502
    // inherited player control
    public static new int Priority => 22;

}

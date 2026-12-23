// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;

namespace Aow.Game.Commands;

// (mode, player, values)
public class ChangePlayerMagicTokenEvent(CustomNode? owner) : TokenEvent(owner)
{
    public new const int ClassId = 135_445;

    public ChangePlayerMagicTokenEventMode Mode { get; set; }
    public PlayerId? PlayerIndex { get; set; } = PlayerId.Independent;
    public int Value { get; set; }

    // Spells.PAS:2448
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Mode = persister.Enum("Mode", value: Mode);
        PlayerIndex = persister.OptionalPlayer("PlayerIndex", value: PlayerIndex, width: IdWidth.Byte, fallback: 0);
        Value = persister.Int32("Value", value: Value);
        // Delphi TChangePlayerMagicTE.FExtraValue (id 23) is always 0 (omitted) and never read.
        persister.Skip("ExtraValue");
    }

    // Spells.PAS:2456
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        _ = base.Execute(executor);
        bool hasSucceeded = false;
        PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers((sbyte)PlayerIdExtensions.ToOriginal(PlayerIndex)).MagicControl;
        switch (Mode)
        {
            case ChangePlayerMagicTokenEventMode.DispelEnchantment:
                hasSucceeded = magic.ExecuteDispelEnchantment(Value);
                break;
            case ChangePlayerMagicTokenEventMode.ChangePowerSettings:
                hasSucceeded = magic.ExecuteChangePowerSettings(Value);
                break;
            case ChangePlayerMagicTokenEventMode.ResearchSpell:
                hasSucceeded = magic.ExecuteResearchSpell(SpellId.FromRawOrNull(Value));
                break;
            default:
                break;
        }

        return hasSucceeded ? ExecuteResult.Done : ExecuteResult.DoneHalt;
    }
}

public enum ChangePlayerMagicTokenEventMode : byte
{
    DispelEnchantment = 0, ChangePowerSettings = 1, ResearchSpell = 2
}

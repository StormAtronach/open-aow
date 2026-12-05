#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;

namespace Aow.Game.Commands;

// (mode, player, values)
public class ChangePlayerMagicTokenEvent(CustomNode owner) : TokenEvent(owner)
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
    public override ExecuteResult Execute(TokenExecutor tokenEvent)
    {
        _ = base.Execute(tokenEvent);
        bool success = false;
        PlayerMagicControl magic = GetEngine().StrategicMap.Players.GetPlayers((sbyte)PlayerIdExtensions.ToOriginal(PlayerIndex)).MagicControl;
        switch (Mode)
        {
            case ChangePlayerMagicTokenEventMode.DispelEnchantment:
                success = magic.ExecuteDispelEnchantment(Value);
                break;
            case ChangePlayerMagicTokenEventMode.ChangePowerSettings:
                success = magic.ExecuteChangePowerSettings(Value);
                break;
            case ChangePlayerMagicTokenEventMode.ResearchSpell:
                success = magic.ExecuteResearchSpell(SpellId.FromRawOrNull(Value));
                break;
            default:
                break;
        }

        return success ? ExecuteResult.Done : ExecuteResult.DoneHalt;
    }
}

public enum ChangePlayerMagicTokenEventMode : byte
{
    DispelEnchantment = 0, ChangePowerSettings = 1, ResearchSpell = 2
}

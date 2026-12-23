// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Net;
using Aow.Game.Session;

namespace Aow.Game.Commands;

// mode, player, enchantment ID, value
public class ChangeGlobalMagicTokenEvent(CustomNode? owner) : TokenEvent(owner)
{
    public new const int ClassId = 135_446;

    public ChangeGlobalMagicTokenEventMode Mode { get; set; }
    public PlayerId? PlayerIndex { get; set; } = PlayerId.Independent;
    public int EnchantmentId { get; set; }
    public int Value { get; set; }

    // Spells.PAS:2720
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Mode = persister.Enum("Mode", value: Mode);
        PlayerIndex = persister.OptionalPlayer("PlayerIndex", value: PlayerIndex, width: IdWidth.Byte, fallback: 0);
        EnchantmentId = persister.Int32("EnchantmentId", value: EnchantmentId);
        Value = persister.Int32("Value", value: Value);
    }

    // Spells.PAS:2722
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        _ = base.Execute(executor);
        bool hasSucceeded = Mode switch
        {
            ChangeGlobalMagicTokenEventMode.DispelEnchantment => GetEngine().StrategicMap.GlobalMagicControl.ExecuteDispelEnchantment(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(PlayerIndex)), EnchantmentId),
            ChangeGlobalMagicTokenEventMode.RemoveEnchantment => GetEngine().StrategicMap.GlobalMagicControl.ExecuteRemoveEnchantment(PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(PlayerIndex)), EnchantmentId),
            _ => false,
        };
        if (hasSucceeded)
        {
            return ExecuteResult.Done;
        }
        else
        {
            // Original road-construction predicate
            return ExecuteResult.DoneHalt;
        }
    }
}

public enum ChangeGlobalMagicTokenEventMode : byte
{
    DispelEnchantment = 0, RemoveEnchantment = 1
}

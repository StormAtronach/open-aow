// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

using Aow.Game.Session;

namespace Aow.Game.World.Structures;

// (external power control)
public class ExternalPowerSource(CustomNode? owner) : PowerSource(owner)
{
    // The magic control that creates the source sets itself right after.
    public PlayerMagicControl ExternalPowerControl { get; set; } = null!;

    // Spells.PAS:1835
    public override string Name() => AbilityRules.TranslateResourceString(GetEngine(), S: s_externalPowerText);

    // Spells.PAS:1839
    public override int Power() => ExternalPowerControl.ExternalPower;

    private static readonly string s_externalPowerText = "External";
}

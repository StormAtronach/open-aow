namespace Aow.Game.Magic.Abilities;

/// <summary>An ability activation reported by a map event (issue 326).</summary>
public sealed class AbilityActivationEventArgs(AbilityActivation activation) : EventArgs
{
    public AbilityActivation Activation { get; } = activation;
}

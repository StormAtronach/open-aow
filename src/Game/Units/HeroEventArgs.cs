using Aow.Game.Magic.Abilities;
namespace Aow.Game.Units;

/// <summary>The hero reported by HeroControl.HeroChanged (issue 326).</summary>
public sealed class HeroEventArgs(Hero hero) : EventArgs
{
    public Hero Hero { get; } = hero;
}

namespace Aow.Game.Draw.Images;

public partial class CustomImageLibrary
{
    /// <summary>
    /// The engine whose pack or map object resource holds the library. Its map decides whether the
    /// pixels stay loaded after a draw. Null for a library of a screen, which keeps them.
    /// </summary>
    internal GameEngine? GameEngine { get; set; }
}

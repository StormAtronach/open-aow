#nullable disable warnings
// Translated from AoWTC.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Draw;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Combat;

public class CombatMoveControl(GameMap owner) : MoveControl(owner)
{
    // The unit of the move. ProcessMove takes it from the settings, and the sprites on the way ask it for
    // its unit. A move of any other sprite has none, and such a read fails then.
    [AllowNull]
    public TacticalBattleUnitHexSprite UnitHexSprite { get => field!; set; }
    public CombatMoveModes MoveFlags { get; private set; }

    // AoWTC.pas:2716
    public override void ProcessMove(MoveControlSettings settings)
    {
        // An army sprite does not reach this override. Any other sprite is absent.
        UnitHexSprite = settings.ArmyHexSprite is TacticalBattleUnitHexSprite unit ? unit : null;
        // The combat selector and the battle AI pass combat move settings. Another settings object
        // fails. Null stays null and the flag read fails on it.
        MoveFlags = ((CombatMoveControlSettings)settings).MoveFlags;
        base.ProcessMove(settings);
    }
}

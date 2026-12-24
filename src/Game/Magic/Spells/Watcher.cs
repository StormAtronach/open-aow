// Translated from GlobalTargetSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

public class Watcher : GlobalTargetSpell
{
    // GlobalTargetSpells.pas:1498
    public Watcher(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.Watcher)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_watcherText);
        AboveGroundOnly = false;
    }

    // GlobalTargetSpells.pas:1523
    public override void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        base.SetupTargetSelection(source, targetSelection);
        targetSelection.TargetMode = (TargetSelectionModes)(ulong)targetSelection.TargetMode & ~(TargetSelectionModes.FixedLevel | TargetSelectionModes.ValidateDistance);
        targetSelection.HexNumbers.Clear();
    }

    // GlobalTargetSpells.pas:1506
    public override bool TargetSelected(Troop source, int x, int y, int mapLevel)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            WatcherTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new WatcherTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: GetCastingManaWithOriginalSlip());
                    built.SetLocation(x.TruncateToSByte(), y.TruncateToSByte(), layer: mapLevel.TruncateToSByte());
                    tokenControl = strategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenControl.AddEvent(tokenEvent);
                // Original queues through AddEvent
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_watcherText = "Watcher";
}

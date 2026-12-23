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

public class HealingShowers : GlobalTargetSpell
{
    // GlobalTargetSpells.pas:2277
    public HealingShowers(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.HealingShowers)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_healingShowersText);
        BaseManaCost = 5;
        SpellLevel = 3;
        MagicSphere = MagicSphere.Water;
    }

    // GlobalTargetSpells.pas:2295
    public override void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        TargetSelectionControl target = targetSelection;
        base.SetupTargetSelection(source, targetSelection: target);
        target.HexNumbers.Clear();
        for (int i = 0, last = HexGeometry.RadiusToHexNumber(2) - 1; i <= last; i++)
        {
            target.HexNumbers.Add(0);
        }
    }

    // GlobalTargetSpells.pas:2308
    public override bool TargetSelected(Troop source, int X, int Y, int L)
    {
        // The initialize step below sets it.
        TokenControl eventValueControl = null!;
        HealingShowersTokenEvent eventValue = RefCountedInitialization.Run(
            () => new HealingShowersTokenEvent(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
                built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: BaseManaCost);
                built.SetLocation(X.TruncateToSByte(), Y.TruncateToSByte(), layer: L.TruncateToSByte());
                eventValueControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
            });
        RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
        return true;
    }

    // GlobalTargetSpells.pas:2291
    public override bool ValidTargetSelectionMapField(MapField field) => base.ValidTargetSelectionMapField(field);

    // GlobalTargetSpells.pas:2287
    public override bool ValidTargetMapField(MapField field) => base.ValidTargetMapField(field);

    private static readonly string s_healingShowersText = "Healing Showers";
}

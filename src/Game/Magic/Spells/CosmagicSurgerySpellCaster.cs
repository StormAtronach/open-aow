// Translated from UnitSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

// replacement face index, target unit ID
public class CosmagicSurgerySpellCaster(CustomNode? owner) : SpellCaster(owner)
{
    public override SpellCasterView InputView => SpellCasterView.CosmagicSurgery;

    public int FaceIndex { get; set; }
    public int TargetUnitId { get; set; }

    public override bool Valid() => base.Valid() && GetEngine().StrategicMap.UnitControl.FindUnitInPlay(TargetUnitId) is not null;

    // UnitSpells.pas:870
    public override bool CanCast(ref string reason) => base.CanCast(ref reason);

    // UnitSpells.pas:875
    public override bool Cast()
    {
        string reason = "";
        GetEngine().GamePack.SpellControl.GetSpell<UnitSpell>(SpellId.CosmagicSurgery).ResetTargetSelection();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Troop? source = strategicMap.UnitControl.FindUnit(CasterSourceId);
        Troop? target = strategicMap.UnitControl.FindUnit(TargetUnitId);
        if (source is not null && target is not null && CanCast(ref reason) && !strategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl eventValueControl = null!;
            UnitSpellTokenEvent eventValue = RefCountedInitialization.Run(
                () => new UnitSpellTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    Spell? spell = GetEngine().GamePack.SpellControl[SpellId.CosmagicSurgery];
                    built.Initialize(CasterSpellId, source, targets: null, mana: spell.GetCastingManaWithOriginalSlip());
                    built.TargetUnitIds.Add(TargetUnitId);
                    built.SpellData[0] = FaceIndex;
                    built.TargetPlayer = PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(target.Player));
                    eventValueControl = strategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
            return true;
        }
        else
        {
            return false;
        }
    }
}

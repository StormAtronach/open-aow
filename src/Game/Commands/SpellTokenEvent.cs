// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Commands;

// (spell ID, source ID, player, mana)
public class SpellTokenEvent(CustomNode? owner) : TokenEvent(owner)
{
    public new const int ClassId = 135_936;

    public SpellId? EventSpellId { get; protected set; } = null;
    public int EventSourceId { get; set; }
    public PlayerId? EventPlayerIndex { get; protected set; } = PlayerId.Independent;
    public int EventMana { get; protected set; }

    // Spells.PAS:423
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        EventSpellId = persister.OptionalId("EventSpellId", value: EventSpellId, width: IdWidth.Int32, fallback: 0);
        EventSourceId = persister.Int32("EventSourceId", value: EventSourceId);
        EventPlayerIndex = persister.OptionalPlayer("EventPlayerIndex", value: EventPlayerIndex, width: IdWidth.Byte, fallback: 0);
        EventMana = persister.Int32("EventMana", value: EventMana);
    }

    // Spells.PAS:431
    public void Initialize(SpellId spellId, PlayerId? playerIndex, int sourceId, int mana)
    {
        EventSpellId = spellId;
        EventSourceId = sourceId;
        EventPlayerIndex = playerIndex;
        EventMana = mana;
    }

    // Spells.PAS:438
    // The caster is in play while its spell runs: Execute ends the event when the unit is gone.
    public Troop Source => GetEngine().StrategicMap.UnitControl.FindUnit(EventSourceId)!;

    public virtual bool Validate(Hero source)
    {
        string reason = "";
        return (byte)PlayerIdExtensions.ToOriginal(source.Player) == (byte)PlayerIdExtensions.ToOriginal(EventPlayerIndex) && source.CanCastSpellInstantly(SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId)), mana: EventMana, ref reason);
    }

    public virtual bool Process(Troop source, int executeCount) => GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].ExecuteTokenEvent(this, source, executeCount: executeCount);

    public virtual void PlayDefaultCastEffects(int unused1, int unused2)
    {
        MapCoordinate coordinate10 = Source.GetLocation();
        int x = coordinate10.X;
        int y = coordinate10.Y;
        int l = coordinate10.MapLevel;
        Spell spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))];
        spell.PlayDefaultCastEffects(Source.Player, x, y, layer: l.TruncateToSByte());
    }

    public override ExecuteResult Execute(TokenExecutor executor)
    {
        _ = base.Execute(executor);
        // ExecuteCount binds tighter than the null test. A non-hero with a later count still reaches Process.
        Troop? source = GetEngine().StrategicMap.UnitControl.FindUnit(EventSourceId);
        return source is null
            ? ExecuteResult.DoneHalt
            : executor.ExecuteCount == 0 && (source is not Hero hero || !Validate(hero))
            ? ExecuteResult.DoneHalt
            : Process(source, executeCount: executor.ExecuteCount) ? ExecuteResult.Retry : ExecuteResult.Done;
    }
}

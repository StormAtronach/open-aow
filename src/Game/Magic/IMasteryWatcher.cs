using Aow.Engine.Nodes;
using Aow.Game.Session;

namespace Aow.Game.Magic;

/// <summary>
/// Notices about mastery enchantments and sphere casts, owned children only (#349 group E6). A
/// node handles a notice before the nodes below it, and decides whether the walk goes below it,
/// or after them. The defaults pass the walk on and do nothing.
/// </summary>
public interface IMasteryWatcher
{
    /// <summary>Life Mastery ended (0x20020100, GlobalEnchantmentSpells.pas:1436).</summary>
    static EngineNotice ValidateLifeMasteryNotice { get; } = new("ValidateLifeMastery", ownedOnly: true);

    /// <summary>Death Mastery ended (0x20020101, GlobalEnchantmentSpells.pas:1517).</summary>
    static EngineNotice ValidateDeathMasteryNotice { get; } = new("ValidateDeathMastery", ownedOnly: true);

    /// <summary>A player cast a mastery spell of a sphere (0x20020102, GlobalEnchantmentSpells.pas:373).</summary>
    static EngineNotice NotifyMasterySpellCastNotice { get; } = new("NotifyMasterySpellCast", ownedOnly: true);

    /// <summary>Handles the end of Life Mastery before the nodes below this one.</summary>
    NodeWalk ValidateLifeMasteryBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the end of Life Mastery after the nodes below this one.</summary>
    void ValidateLifeMasteryAfterChildren()
    {
    }

    /// <summary>Handles the end of Death Mastery before the nodes below this one.</summary>
    NodeWalk ValidateDeathMasteryBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the end of Death Mastery after the nodes below this one.</summary>
    void ValidateDeathMasteryAfterChildren()
    {
    }

    /// <summary>Handles a mastery cast of <paramref name="sphere"/> by <paramref name="caster"/> before the nodes below this one.</summary>
    NodeWalk NotifyMasterySpellCastBeforeChildren(PlayerId? caster, MagicSphere sphere) => NodeWalk.Continue;

    /// <summary>Handles a mastery cast of <paramref name="sphere"/> by <paramref name="caster"/> after the nodes below this one.</summary>
    void NotifyMasterySpellCastAfterChildren(PlayerId? caster, MagicSphere sphere)
    {
    }

    /// <summary>Tells the nodes below <paramref name="root"/> that Life Mastery ended.</summary>
    static void WalkValidateLifeMasteryBelow(EngineObject root) => EngineWalk.WalkBelow<IMasteryWatcher>(
        root,
        notice: ValidateLifeMasteryNotice,
        before: static receiver => receiver.ValidateLifeMasteryBeforeChildren(),
        after: static receiver => receiver.ValidateLifeMasteryAfterChildren());

    /// <summary>Tells the nodes below <paramref name="root"/> that Death Mastery ended.</summary>
    static void WalkValidateDeathMasteryBelow(EngineObject root) => EngineWalk.WalkBelow<IMasteryWatcher>(
        root,
        notice: ValidateDeathMasteryNotice,
        before: static receiver => receiver.ValidateDeathMasteryBeforeChildren(),
        after: static receiver => receiver.ValidateDeathMasteryAfterChildren());

    /// <summary>Tells the nodes below <paramref name="root"/> that <paramref name="caster"/> cast a mastery spell of <paramref name="sphere"/>.</summary>
    static void WalkNotifyMasterySpellCastBelow(EngineObject root, PlayerId? caster, MagicSphere sphere) => EngineWalk.WalkBelow<IMasteryWatcher>(
        root,
        notice: NotifyMasterySpellCastNotice,
        before: receiver => receiver.NotifyMasterySpellCastBeforeChildren(caster, sphere: sphere),
        after: receiver => receiver.NotifyMasterySpellCastAfterChildren(caster, sphere: sphere));
}

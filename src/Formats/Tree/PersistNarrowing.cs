namespace Aow.Formats.Tree;

/// <summary>Checked conversion from a document number into the narrower type of a model member.</summary>
public static class PersistNarrowing
{
    public static T Narrow<T>(this IPersister persister, string name, long value) where T : struct
        => TreeErrors.Narrow<T>(name, path: persister is MemberPersister member ? member.MemberPath(name) : DocumentNodePath.Root.Member(name), value);

    public static void RequireFit(IPersister persister, string name, long value, bool fits, string targetType)
    {
        if (!fits)
        {
            throw TreeErrors.Range(name, path: persister is MemberPersister member ? member.MemberPath(name) : DocumentNodePath.Root.Member(name), value, targetType);
        }
    }
}

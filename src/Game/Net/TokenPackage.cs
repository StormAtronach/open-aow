// Translated from NetworkE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;

namespace Aow.Game.Net;

// _tokenEvents (stored with id 5)
public sealed class TokenPackage : DataPackage
{
    // NetworkE.pas:1100
    public new const int ClassId = ClassIdTokenPackage;

    // NetworkE.pas:1105
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("TokenEvents", objectValue: TokenEvents);
    }

    // NetworkE.pas:1088
    public TokenPackage(CustomNode? owner) : base(owner)
    {
        try
        {
            TokenEvents = new TokenEventList(null) { Holder = CreationHolder() };
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    // NetworkE.pas:1094
    public override void Dispose()
    {
        // A package whose constructor threw is released half built, so this test is live.
        TokenEvents?.Dispose();
        base.Dispose();
    }

    public TokenEventList TokenEvents { get; }

    private const int ClassIdTokenPackage = 1_360;

}

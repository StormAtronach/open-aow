#nullable disable warnings
// Translated from NetworkE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Commands;
using Aow.Rtl;

namespace Aow.Game.Net;

// FList (stored with id 5), a reference list of token events
public sealed class TokenEventList : EngineObject
{
    // NetworkE.pas:995
    public new const int ClassId = ClassIdTokenEventList;

    internal TokenEventReferenceList List { get; }

    // NetworkE.pas:1000
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("List", objectValue: List);
    }

    // NetworkE.pas:982
    public TokenEventList(CustomNode? owner) : base(owner) => List = new TokenEventReferenceList(null) { Holder = CreationHolder() };

    // NetworkE.pas:1046
    public override void Clear() => List.Clear();

    // NetworkE.pas:1006
    public override void Assign(EngineObject? source, GameEngine? engine)
    {
        List.Clear();
        // Assign's source is EngineObject. This override copies a token event list, and the cast stays.
        AddEvents((TokenEventList?)source);
    }

    // NetworkE.pas:988
    public override void Dispose()
    {
        Clear();
        List?.Dispose();
        base.Dispose();
    }

    // NetworkE.pas:1012
    public int IndexOfTokenCounter(int tokenCounter) => List.Events.FindLastIndex(tokenEvent => tokenEvent.TokenCounter == tokenCounter);

    // NetworkE.pas:1024
    public int FindTokenEvent(int classId)
    {
        int result = 0;
        int count = List.Events.Count;
        while (result != count && List.Events[result].EngineClass.ClassId != classId)
        {
            result += 1;
        }

        return result == count ? -1 : result;
    }

    // NetworkE.pas:1036
    public TokenEvent GetEvent(int index) => List.Events[index];

    // NetworkE.pas:1041
    public int GetCount() => List.Events.Count;

    // NetworkE.pas:1056
    public void SortOnTokenCounter() => List.SortChildren<TokenEvent>(CompareTokenCounter);

    // NetworkE.pas:1061
    public void AddEvents(TokenEventList? events)
    {
        for (int i = 0, last = events.Count - 1; i <= last; i++)
        {
            TokenEvent tokenEvent = events[i];
            _ = List.AddChild(tokenEvent);
        }
    }

    // NetworkE.pas:1069
    public void Add(TokenEvent? tokenEvent) => List.AddChild(tokenEvent);

    // NetworkE.pas:1074
    public void Delete(int index)
    {
        EngineObject? child = List.Children[index];
        _ = List.RemoveChild(child);
    }

    // NetworkE.pas:1080
    // { Inserts without TEReferenceNode.AddChild, so the reference is taken here }
    public void Insert(int index, TokenEvent tokenEvent)
    {
        _ = tokenEvent.AddRef();
        List.InsertChild(index, child: tokenEvent);
    }

    public int Count => GetCount();

    public TokenEvent this[int index] => GetEvent(index);

    private const short ClassIdTokenEventList = 1_362;

    private static int CompareTokenCounter(TokenEvent firstEvent, TokenEvent secondEvent) => firstEvent.TokenCounter - secondEvent.TokenCounter;

}

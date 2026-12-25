// Translated from EventLog.pas.
using System.Runtime.InteropServices;
using Aow.Game.Session;

namespace Aow.Game.Events;

// list of -byte callback records
public sealed class ExecuteEventLogCallbackList : IDisposable
{
    private readonly List<ExecuteEventLogInfo> _list = [];

    // EventLog.pas:283
    public void Dispose() => Clear();

    // EventLog.pas:277
    public ExecuteEventLogCallbackList() => _list = [];

    // EventLog.pas:290
    public void Clear()
    {
        while (_list.Count != 0)
        {
            Delete(_list.Count - 1);
        }
    }

    // EventLog.pas:295
    public int GetCount() => _list.Count;

    // EventLog.pas:300
    public ref ExecuteEventLogInfo GetItem(int index) => ref CollectionsMarshal.AsSpan(_list)[index];

    // EventLog.pas:305
    public void Add(in ExecuteEventLogInfo info) => _list.Add(info);

    internal void InsertFirst(in ExecuteEventLogInfo info) => _list.Insert(0, item: info);

    /// <summary>The place of the entry that has this showing, or -1.</summary>
    internal int FindShowing(EventLogShowing showing) => _list.FindIndex(info => info.Showing == showing);

    /// <summary>Whether the window that gives the turn to this player is open.</summary>
    internal bool HasOpenTurn(PlayerId? player) => _list.Exists(info => info.IsOpen && info.Log is NewTurnEventLog turn && turn.TurnPlayer == player);

    /// <summary>The place of the first entry that opens over a battle and is not open yet, or -1.</summary>
    internal int FindForBattle() => _list.FindIndex(static info => !info.IsOpen && info.Log.ShowsDuringBattle);

    // EventLog.pas:314
    public void Delete(int index)
    {
        if (index < _list.Count)
        {
            _list.RemoveAt(index);
        }
    }
}

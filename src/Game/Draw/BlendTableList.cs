// Translated from GFXE.pas.
namespace Aow.Game.Draw;

// _list
public sealed class BlendTableList : IDisposable
{
    private readonly List<BlendTable> _list;

    // GFXE.pas:9642
    internal int GetCount() => _list.Count;

    // GFXE.pas:9656
    internal BlendTable this[int index] => _list[index];

    // GFXE.pas:9629
    public BlendTableList() => _list = [];

    // GFXE.pas:9635
    public void Dispose()
    {
        Clear();
        _list.Clear();
    }

    // GFXE.pas:9647
    public void Clear()
    {
        while (_list.Count != 0)
        {
            _list.RemoveAt(_list.Count - 1);
        }
    }

    // GFXE.pas:9661
    public void Add(BlendTable table) => _list.Add(table);

    // GFXE.pas:9666
    public void Delete(int index) => _list.RemoveAt(index);

    public int Count => GetCount();

    public sealed class TablesAccessor(BlendTableList target)
    {
        public BlendTable this[int index] => target[index];
    }

    public TablesAccessor Tables => new(this);

}

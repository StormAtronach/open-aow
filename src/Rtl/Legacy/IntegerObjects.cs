namespace Aow.Rtl;

public static class IntegerObjects
{
    // Delphi code stored small integers in TObject slots (TStrings.Objects, a TNotifyEvent sender)
    // with TObject(I) and read them back with Integer(Obj). IntToObject gives one cached box per
    // value, so IndexOfObject finds it again, and ObjectToInt reads the box back. The values are
    // enum values, indices and small ids, so the cache stays bounded and holds no game object.
    internal sealed class IntegerObject(int value)
    {
        public int Value { get; } = value;
    }

    private static readonly Dictionary<int, object> integerObjects = [];

    public static object? IntToObject(int value)
    {
        if (value == 0)
        {
            return null;
        }

        lock (integerObjects)
        {
            if (!integerObjects.TryGetValue(value, out object? box))
            {
                integerObjects.Add(value, box = new IntegerObject(value));
            }

            return box;
        }
    }

    // Integer(Obj): the value of an integer box, 0 for nil, and the address stand-in of an addressed
    // object (issue 417). The slot contract: product code stores integers in object slots through
    // IntToObject and reads them back, and it does not recover an object from the id. A slot that
    // holds any other object breaks the contract, and the read throws rather than invent a number.
    public static int ObjectToInt(object? value)
    {
        return value switch
        {
            null => 0,
            IntegerObject box => box.Value,
            IAddressed addressed => ObjectAddress.Of(addressed),
            _ => throw new NotSupportedException($"A {value.GetType().Name} in an integer slot has no address stand-in (issue 417)."),
        };
    }
}

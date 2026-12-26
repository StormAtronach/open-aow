// Translated from Engine.pas.
using System.Globalization;
using Aow.Formats.Tree;

using Aow.Rtl;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Engine.Nodes;

// _editors, editor names with ids
public sealed class ResourceEditSettings(CustomNode owner) : ControlStyleObject(owner)
{

    // Engine.pas:8662
    public new const int ClassId = 1_026;

    // Engine.pas:8677
    internal int GetUniqueEditId()
    {
        int result = 1;
        int index = 0;
        bool found = Editors.Count == 0;
        while (!found)
        {
            if (result != ObjectToInt(Editors.Objects[index]))
            {
                index += 1;
                found = index == Editors.Count;
            }
            else
            {
                index = 0;
                result += 1;
            }
        }

        return result;
    }

    // Engine.pas:8656
    public override void Dispose() => base.Dispose();

    // Engine.pas:8667
    public string GetUniqueEditorName(string name, DelphiRandomGenerator generator)
    {
        string uniqueName = name;
        while (Editors.IndexOf(uniqueName) != -1)
        {
            uniqueName = name + generator.Next(268435455).ToString(CultureInfo.InvariantCulture);
        }

        return uniqueName;
    }

    // Engine.pas:8700
    public int GetEditId(string name)
    {
        int index = Editors.IndexOf(name);
        int result;
        if (index != -1)
        {
            return ObjectToInt(Editors.Objects[index]);
        }
        else
        {
            result = GetUniqueEditId();
            _ = Editors.AddObject(name, item: IntToObject(result));
        }

        return result;
    }

    // Engine.pas:8714
    public int RemoveEditor(string name)
    {
        int result = Editors.IndexOf(name);
        if (result != -1)
        {
            Editors.Delete(result);
        }

        return result;
    }

    // Engine.pas:8720
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // The original ReadWrite leaves out the editors under text only (the translate stream).
        if (!persister.Translating())
        {
            persister.LinesWithValues(name: "Editors", lines: Editors);
        }
    }

    public DelphiStringList Editors { get; } = [];

}

using System.Reflection;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class DialogContextIsolationTests
{
    [Fact]
    public void NamedDialogStateHasNoMutableStaticFields()
    {
        Type[] types = [typeof(FileDialogWindow), typeof(UnitWindow), typeof(WorldMap), typeof(SoundDialog), typeof(ItemBanner), typeof(UIContext)];
        string[] fields = [.. types.SelectMany(type => type
            .GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(field => !field.IsLiteral && !field.IsInitOnly)
            .Select(field => $"{type.FullName}.{field.Name}"))];

        Assert.Empty(fields);
    }

    [Fact]
    public void TwoFileDialogsKeepIndependentLists()
    {
        using UIContext firstUi = new(EngineFixture.Engine);
        using UIContext secondUi = new(EngineFixture.Engine);
        FileDialogWindow first = firstUi.Add(new FileDialogWindow(firstUi));
        FileDialogWindow second = secondUi.Add(new FileDialogWindow(secondUi));
        first.FileDialogWindowCreate();
        second.FileDialogWindowCreate();
        DelphiStringList firstDirectories = (DelphiStringList)GetProperty(first, name: "Directories")!;
        DelphiStringList secondDirectories = (DelphiStringList)GetProperty(second, name: "Directories")!;
        try
        {
            _ = firstDirectories.Add("first");
            _ = secondDirectories.Add("second");

            Assert.Equal(["first"], firstDirectories);
            Assert.Equal(["second"], secondDirectories);
        }
        finally
        {
            DisposeDistinct(first, second, "Drives", "Directories", "Files");
        }
    }

    [Fact]
    public void TwoSoundDialogsKeepIndependentSongFiles()
    {
        using UIContext firstUi = new(EngineFixture.Engine);
        using UIContext secondUi = new(EngineFixture.Engine);
        SoundDialog first = firstUi.Add(new SoundDialog(firstUi));
        SoundDialog second = secondUi.Add(new SoundDialog(secondUi));
        first.SoundDialogCreate();
        second.SoundDialogCreate();
        DelphiStringList firstFiles = (DelphiStringList)GetField(first, names: ["s_songFiles", "_songFiles"])!;
        DelphiStringList secondFiles = (DelphiStringList)GetField(second, names: ["s_songFiles", "_songFiles"])!;
        try
        {
            _ = firstFiles.Add("first.it");
            _ = secondFiles.Add("second.it");

            Assert.Equal(["first.it"], firstFiles);
            Assert.Equal(["second.it"], secondFiles);
        }
        finally
        {
            DisposeValues(firstFiles, secondFiles);
        }
    }

    [Fact]
    public void TwoUnitWindowsKeepIndependentSelectedItems()
    {
        using UIContext firstUi = new(EngineFixture.Engine);
        using UIContext secondUi = new(EngineFixture.Engine);
        UnitWindow first = firstUi.Add(new UnitWindow(firstUi));
        UnitWindow second = secondUi.Add(new UnitWindow(secondUi));
        CheckBox selected = new(null);

        SetField(first, value: selected, names: ["s_selectedItem", "_selectedItem"]);

        Assert.Same(selected, GetField(first, names: ["s_selectedItem", "_selectedItem"]));
        Assert.Null(GetField(second, names: ["s_selectedItem", "_selectedItem"]));
    }

    [Fact]
    public void TwoWorldMapsKeepIndependentBookVisibility()
    {
        using UIContext firstUi = new(EngineFixture.Engine);
        using UIContext secondUi = new(EngineFixture.Engine);
        WorldMap first = firstUi.Add(new WorldMap(firstUi));
        WorldMap second = secondUi.Add(new WorldMap(secondUi));

        SetField(first, value: true, names: ["s_bookStartVisible", "_bookStartVisible"]);

        Assert.True((bool)GetField(first, names: ["s_bookStartVisible", "_bookStartVisible"])!);
        Assert.False((bool)GetField(second, names: ["s_bookStartVisible", "_bookStartVisible"])!);
    }

    [Fact]
    public void TwoItemBannersKeepIndependentItemIds()
    {
        using UIContext firstUi = new(EngineFixture.Engine);
        using UIContext secondUi = new(EngineFixture.Engine);
        ItemBanner first = firstUi.Add(new ItemBanner(firstUi));
        ItemBanner second = secondUi.Add(new ItemBanner(secondUi));

        SetProperty(first, name: "ItemId", value: 42);

        Assert.Equal(42, GetProperty(first, name: "ItemId"));
        Assert.Equal(0, GetProperty(second, name: "ItemId"));
    }

    [Fact]
    public void UnknownModuleTypesAreRejected()
    {
        using UIContext ui = new(EngineFixture.Engine);

        _ = Assert.Throws<InvalidOperationException>(() => ui.Add(new ExtraModule(ui)));
    }

    private static object? GetProperty(object target, string name)
    {
        PropertyInfo property = target.GetType().GetProperty(name, bindingAttr: BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"The property {name} is missing.");
        return property.GetValue(target);
    }

    private static void SetProperty(object target, string name, object? value)
    {
        PropertyInfo property = target.GetType().GetProperty(name, bindingAttr: BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"The property {name} is missing.");
        property.SetValue(target, value);
    }

    private static object? GetField(object target, params string[] names)
    {
        FieldInfo field = FindField(target.GetType(), names);
        return field.GetValue(field.IsStatic ? null : target);
    }

    private static void SetField(object target, object? value, params string[] names)
    {
        FieldInfo field = FindField(target.GetType(), names);
        field.SetValue(field.IsStatic ? null : target, value);
    }

    private static FieldInfo FindField(Type type, params string[] names)
    {
        foreach (string name in names)
        {
            if (type.GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic) is { } field)
            {
                return field;
            }
        }

        throw new InvalidOperationException($"None of the fields {string.Join(separator: ", ", values: names)} exists on {type.FullName}.");
    }

    private sealed class ExtraModule(UIContext ui) : UIModule(ui);

    private static void DisposeValues(params object?[] values)
    {
        foreach (IDisposable? disposable in values.OfType<IDisposable>().Distinct(ReferenceEqualityComparer.Instance))
        {
            disposable?.Dispose();
        }
    }

    private static void DisposeDistinct(object first, object second, params string[] names)
    {
        List<object?> values = [];
        foreach (string name in names)
        {
            values.Add(GetProperty(first, name: name));
            values.Add(GetProperty(second, name: name));
        }

        DisposeValues([.. values]);
    }
}

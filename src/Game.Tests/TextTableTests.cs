using System.Collections.Immutable;
using System.Reflection;
using Aow.Engine;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Layout;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 530. The original fills its enum text tables from resource strings in the package
/// initialization (AoWEPACK.dpl InitResStrings table). The recovery declares several of them
/// without values, so the port held empty strings and the screens showed blank items. Every
/// expected text here is the string the original's table slot points at.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class TextTableTests
{
    [Fact]
    public void NoStringTableHoldsAnEmptyEntry()
    {
        List<string> emptyEntries = [];
        foreach (Type type in typeof(GameEngine).Assembly.GetTypes())
        {
            if (type.ContainsGenericParameters)
            {
                continue;
            }

            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (FieldInfo field in type.GetFields(flags))
            {
                if (field.FieldType == typeof(string[]) || field.FieldType == typeof(ImmutableArray<string>))
                {
                    AddEmptyEntries($"{type.FullName}.{field.Name}", table: field.GetValue(null));
                }
            }
        }

        Assert.Empty(emptyEntries);
        return;

        void AddEmptyEntries(string name, object? table)
        {
            IEnumerable<string>? entries = table switch
            {
                string[] array => array,
                ImmutableArray<string> { IsDefault: false } immutable => immutable,
                _ => null,
            };
            if (entries is null)
            {
                return;
            }

            int index = 0;
            foreach (string entry in entries)
            {
                if (string.IsNullOrEmpty(entry))
                {
                    emptyEntries.Add($"{name}[{index}]");
                }

                index++;
            }
        }
    }

    [Fact]
    public void GamePlayDialogListsTheOriginalCombatResolveTextsInEnumOrder()
    {
        RtlHost.Settings = new MemorySettingsStore();
        EngineFixture.Engine.Registry = new GameSettings();
        EngineFixture.Engine.Registry.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysTacticalBattle);
        using IDisposable mapScope = EngineFixture.UseMap(StrategicMap.Current);
        EngineFixture.SetMap(MapWithOnePlayer());
        WithModule(ui => new GamePlayDialog(ui), body: dialog =>
        {
            dialog.WindowShow();

            List<string> items = [];
            List<int> modes = [];
            for (int i = 0; i < dialog.CombatResolveModeComboBox.Items.Count; i++)
            {
                items.Add(dialog.CombatResolveModeComboBox.Items[i]);
                modes.Add(IntegerObjects.ObjectToInt(dialog.CombatResolveModeComboBox.Items.Objects[i]));
            }

            Assert.Equal(["Choose", "Always fast combat", "Always tactical combat"], items);
            Assert.Equal(
                [(int)GameSettings.CombatResolveMode.Choose, (int)GameSettings.CombatResolveMode.AlwaysFastBattle, (int)GameSettings.CombatResolveMode.AlwaysTacticalBattle],
                modes);
            Assert.Equal(2, dialog.CombatResolveModeComboBox.Selected);
        });
    }

    // The world map's create handler registers the campaign classes on the shared engine, and a
    // registration of a class already there raises. The test takes them out before the load, so
    // the handler runs as at startup, and restores the engine's class list and table exactly after.
    [Fact]
    public void ScenarioInfoEndsTheObjectiveAndGameTypeLinesWithText()
    {
        (StrategicMapVictoryCondition Condition, PlayerConnectionType Connection, bool IsHotSeat, string ObjectiveLine, string GameTypeLine)[] cases =
        [
            (StrategicMapVictoryCondition.CaptureLocations, PlayerConnectionType.Local, false, "Objective: Conquer locations", "Game type: Single Computer"),
            (StrategicMapVictoryCondition.AccumulateGold, PlayerConnectionType.Local, true, "Objective: Accumulate gold", "Game type: Single Computer/Hot Seat"),
            (StrategicMapVictoryCondition.AccumulateMana, PlayerConnectionType.Network, false, "Objective: Accumulate mana", "Game type: Internet/Lan"),
            (StrategicMapVictoryCondition.None, PlayerConnectionType.Email, false, "Objective: Conquer the map", "Game type: Play by email"),
        ];
        using IDisposable mapScope = EngineFixture.UseMap(StrategicMap.Current);
        GameEngine engine = EngineFixture.Engine;
        List<EngineClass> savedClasses = [.. engine.EngineClasses];
        Dictionary<int, EngineClass?> savedClassTable = [with(engine.ClassTable)];
        engine.UnregisterEngineClasses([EngineClass.Of<CampaignScenarioPage>(), EngineClass.Of<WorldMapCampaignScenario>(), EngineClass.Of<WorldMapCampaign>()]);
        try
        {
            WithModule(ui => new WorldMap(ui), body: dialog =>
            {
                foreach ((StrategicMapVictoryCondition condition, PlayerConnectionType connection, bool isHotSeat, string objectiveLine, string gameTypeLine) in cases)
                {
                    StrategicMap map = MapWithOnePlayer();
                    map.ConnectionType = connection;
                    map.RequestCombatType = isHotSeat;
                    typeof(StrategicMap).GetProperty(nameof(StrategicMap.VictoryCondition))!.SetValue(map, value: condition);
                    EngineFixture.SetMap(map);

                    PopupWindows.ShowInformationBook(dialog, eventValue: null, done: null);

                    List<string> lines = [];
                    for (int i = 0; i < dialog.RightPageMemo.Items.Count; i++)
                    {
                        lines.Add(dialog.RightPageMemo.Items[i]);
                    }

                    Assert.Contains(objectiveLine, collection: lines);
                    Assert.Contains(gameTypeLine, collection: lines);
                }
            });
        }
        finally
        {
            engine.EngineClasses.Clear();
            engine.EngineClasses.AddRange(savedClasses);
            engine.ClassTable.Clear();
            foreach ((int classId, EngineClass? engineClass) in savedClassTable)
            {
                engine.ClassTable.Add(classId, value: engineClass);
            }
        }
    }

    [Fact]
    public void AbilityInfoShowsTheCombatModeAndDamageTypeTexts()
    {
        Ability strike = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike);
        DelphiStringList text = [];

        strike.ListInfo(text, mode: AbilityInfoModes.Statistics);

        List<string> lines = [];
        for (int i = 0; i < text.Count; i++)
        {
            lines.Add(text[i]);
        }

        Assert.Contains("Combat mode: Melee", collection: lines);
        Assert.Contains("Damage Types: Physical", collection: lines);
        Assert.Equal(CombatMode.Melee, strike.GetCombatMode(null));
    }

    // A map whose seated player, the independent slot 0, exists, so the dialogs can read its settings.
    private static StrategicMap MapWithOnePlayer()
    {
        PlayerCollection players = new(null) { Holder = EngineFixture.Engine };
        players.ClearChildren();
        _ = players.AddChild(new Player(null) { Holder = EngineFixture.Engine, Status = PlayerStatus.Playing });
        _ = players.AddChild(new Player(null) { Holder = EngineFixture.Engine, Status = PlayerStatus.Playing });
        return new StrategicMap(null, holder: EngineFixture.Engine) { Players = players };
    }

    // Loads the module with its layout over the interface graphics, the fonts and General, as the
    // game does. Image libraries resolve under the engine fixture root, and a missing library shows no message.
    private static void WithModule<T>(Func<UIContext, T> create, Action<T> body) where T : DataModule, ILayoutModule
    {
        string previousImagePath = ImageLibraries.BaseImageLibraryPath;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        LegacyApplication.MessageHandler = _ => { };
        ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
        UIContext ui = new(EngineFixture.Engine);
        T? module = null;
        try
        {
            LayoutSession session = new();
            _ = ui.Load(session, module: new UIGraphics());
            _ = ui.Load(session, module: new UIFonts());
            _ = ui.Load(session, module: new General(ui));
            // The world map's layout reads the title window's main window. A title window without
            // its layout gives it none, which the scenario info page does not need.
            _ = ui.Add(new TitleWindow(ui));
            module = ui.Load(session, module: create(ui));
            body(module);
        }
        finally
        {
            module?.Dispose();
            ui.General?.Dispose();
            ui.Dispose();
            ImageLibraries.BaseImageLibraryPath = previousImagePath;
            LegacyApplication.MessageHandler = previousMessage;
        }
    }
}

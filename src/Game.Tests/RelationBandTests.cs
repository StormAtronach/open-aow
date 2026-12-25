using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Aow.Engine.Collections;
using Aow.Game.Audio;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Rtl.Localize;

namespace Aow.Game.Tests;

// Index bands of the relations window after the image list and the check box list split.
[Collection("Engine")]
[EngineState]
public sealed class RelationBandTests
{
    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable previousScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
        }

        public StrategicMap Map { get; }

        public void Dispose() => previousScope.Dispose();
    }

    private sealed class RecordingRelWindow(UIContext ui) : RelationWindow(ui)
    {
        public int ShownPlayer { get; private set; } = -2;

        public int ShowCount { get; private set; }

        public override void ShowPlayerActions(PlayerId? player)
        {
            ShowCount += 1;
            ShownPlayer = PlayerIdExtensions.ToOriginal(player);
        }
    }

    private sealed class DialogScope : IDisposable
    {
        private readonly SoundSystem? previousSound = AudioHost.SoundSystem;
        private readonly ConstructionUndo _undo = new();

        public DialogScope()
        {
            try
            {
                AudioHost.SoundSystem = null;
                _undo.Keep(() => AudioHost.SoundSystem = previousSound);
                UI.Add(new General(UI)).Manager = new WindowManager(null);
            }
            catch
            {
                _undo.Dispose();
                throw;
            }
        }

        public UIContext UI { get; } = new(EngineFixture.Engine);

        public void Dispose() => _undo.Dispose();
    }

    private static RecordingRelWindow CreateWindow(UIContext ui)
    {
        RecordingRelWindow window = new(ui)
        {
            Player1Image = new Image(null),
            Player2Image = new Image(null),
            Player3Image = new Image(null),
            Player4Image = new Image(null),
            Player5Image = new Image(null),
            Player6Image = new Image(null),
            Player7Image = new Image(null),
            Player8Image = new Image(null),
            Player9Image = new Image(null),
            Player10Image = new Image(null),
            Player11Image = new Image(null),
            Player12Image = new Image(null),
            Race1Image = new Image(null),
            Race2Image = new Image(null),
            Race3Image = new Image(null),
            Race4Image = new Image(null),
            Race5Image = new Image(null),
            Race6Image = new Image(null),
            Race7Image = new Image(null),
            Race8Image = new Image(null),
            Race9Image = new Image(null),
            Race10Image = new Image(null),
            Race11Image = new Image(null),
            Race12Image = new Image(null),
            Player1CheckBox = new CheckBox(null),
            Player2CheckBox = new CheckBox(null),
            Player3CheckBox = new CheckBox(null),
            Player4CheckBox = new CheckBox(null),
            Player5CheckBox = new CheckBox(null),
            Player6CheckBox = new CheckBox(null),
            Player7CheckBox = new CheckBox(null),
            Player8CheckBox = new CheckBox(null),
            Player9CheckBox = new CheckBox(null),
            Player10CheckBox = new CheckBox(null),
            Player11CheckBox = new CheckBox(null),
            Player12CheckBox = new CheckBox(null),
            Race1CheckBox = new CheckBox(null),
            Race2CheckBox = new CheckBox(null),
            Race3CheckBox = new CheckBox(null),
            Race4CheckBox = new CheckBox(null),
            Race5CheckBox = new CheckBox(null),
            Race6CheckBox = new CheckBox(null),
            Race7CheckBox = new CheckBox(null),
            Race8CheckBox = new CheckBox(null),
            Race9CheckBox = new CheckBox(null),
            Race10CheckBox = new CheckBox(null),
            Race11CheckBox = new CheckBox(null),
            Race12CheckBox = new CheckBox(null),
            MainWindow = new Window(null),
            RelationPanel = new Panel(null),
            PlayerGlow = new Image(null),
            NewActionPanel = new Panel(null),
            IncomingPanel = new Panel(null),
            MessageEditPanel = new Panel(null),
            SendBribePanel = new Panel(null),
            ReceivedMessagePanel = new Panel(null),
            IncomingInfoPanel = new Panel(null),
            // The control stands alone, without an owner.
            ActionsList = new ListBox<DiplomaticAction>(null!),
            SendMessageMemo = new Memo(null),
            IncomingMemo = new Memo(null),
            SelectActionButton = new Button(null)
        };
        window.RelationWindowCreate();
        return window;
    }

    private static void MarkChecks(RelationWindow window)
    {
        foreach (CheckBox check in window.FChecks)
        {
            check.Checked = true;
            check.Alignment.TopOffset = 99;
        }
    }

    [Fact]
    public void FillPlayersUsesThePlayerCheckBand()
    {
        using MapScope scope = new();
        using DialogScope dialogs = new();
        RecordingRelWindow window = CreateWindow(dialogs.UI);
        window.Race1CheckBox.Visible = false;
        window.FillPlayers();
        Assert.False(window.Player1CheckBox.Visible);
        Assert.False(window.Player12CheckBox.Visible);
        Assert.False(window.Race1CheckBox.Visible);

        scope.Map.Players.SetNumberOfPlayers(12);
        scope.Map.SeatedPlayer = PlayerId.Player1;
        Player? seated = scope.Map.Players.GetPlayers(1);
        for (int i = 1; i <= 12; i++)
        {
            Player? player = scope.Map.Players.GetPlayers(i);
            player.Status = PlayerStatus.Playing;
            player.Name = $"P{i}";
            if (i != 1)
            {
                seated.FirstDaySeen.SetGrowing(i, value: 0, fill: -1);
            }
        }

        window.FillPlayers();
        Assert.True(window.Player1CheckBox.Visible);
        Assert.True(window.Player12CheckBox.Visible);
        Assert.False(window.Race1CheckBox.Visible);
        Assert.Equal("P1", window.Player1CheckBox.ToolTipText[0]);
        Assert.Equal("P12", window.Player12CheckBox.ToolTipText[0]);
        Assert.Same(window.Player1CheckBox, window.FChecks[0]);
        Assert.Same(window.Player12CheckBox, window.FChecks[11]);
    }

    [Fact]
    public void ACentredWindowStartsTheRaceRelationToolTipOnThePortrait()
    {
        using MapScope scope = new();
        using DialogScope dialogs = new();
        RelationWindow window = CreateWindow(dialogs.UI);
        WindowManager manager = dialogs.UI.General.Manager;

        Window main = window.MainWindow;
        main.SetWinLeftWithoutInvalidate(0);
        main.SetWinTopWithoutInvalidate(24);
        main.SetWinWidthWithoutInvalidate(640);
        main.SetWinHeightWithoutInvalidate(432);
        main.SetOwner(manager);
        main.Valid = true;

        Panel panel = window.RelationPanel;
        panel.SetWinLeftWithoutInvalidate(0);
        panel.SetWinTopWithoutInvalidate(0);
        panel.SetWinWidthWithoutInvalidate(640);
        panel.SetWinHeightWithoutInvalidate(432);
        panel.SetOwner(main);
        panel.Valid = true;

        Image portrait = window.Player1Image;
        portrait.SetWinLeftWithoutInvalidate(14);
        portrait.SetWinTopWithoutInvalidate(74);
        portrait.SetWinWidthWithoutInvalidate(51);
        portrait.SetWinHeightWithoutInvalidate(59);
        portrait.SetOwner(panel);
        portrait.Valid = true;
        portrait.CaptureInput = true;
        // The control stands alone, without an owner.
        ToolTip tip = new(null!) { ToolTipDelay = 1 };
        tip.SetVisibleWithoutUpdate(false);
        portrait.ToolTip = tip;

        scope.Map.Players.SetNumberOfPlayers(2);
        scope.Map.SeatedPlayer = PlayerId.Player1;
        Player seated = scope.Map.Players.GetPlayers(1);
        seated.FirstDaySeen.SetGrowing(2, value: 0, fill: -1);
        Race race = scope.Map.Races.FindRace(0) ?? new Race(scope.Map.Races);
        race.RaceIndex = 0;
        race.SetPlayerRelationValue(PlayerId.Player2, value: 10);
        Status relation = race.GetPlayerRelation(PlayerId.Player2);
        int relationValue = race.GetPlayerRelationValue(PlayerId.Player2);
        string status = dialogs.UI.Engine.TranslateResourceString(GameTables.StatusTexts[(int)relation]);
        string expected = $"{status} ({relationValue.ToString(CultureInfo.InvariantCulture)}%)";

        window.Races.Add(0);
        window.Players.Add(2);
        window.HighlightRace(0);
        Assert.Equal(expected, portrait.ToolTipText[0]);

        // The window is centred on 640 by 480, so it sits at (0, 24). The portrait is at (14, 74)
        // in the panel. (34, 140) is inside that absolute rectangle and outside the rectangle
        // built from the panel's stored position.
        ShiftStates shift = default;
        manager.CheckMouseMove(shift, 34, 140);
        portrait.Update();

        Assert.True(tip.Visible);
        Assert.Equal(expected, tip.Items[0]);
    }

    [Fact]
    public void ShowRelationsSkipsImageSlotsAndChecksThePlayerBand()
    {
        using MapScope scope = new();
        using DialogScope dialogs = new();
        RecordingRelWindow window = CreateWindow(dialogs.UI);
        window.Player1Image.Checked = true;
        window.Race12Image.Checked = true;

        window.ShowRelations(PlayerId.Independent);
        Assert.False(window.Player1CheckBox.Checked);
        Assert.False(window.Player12CheckBox.Checked);
        Assert.True(window.Race12Image.Checked);
        Assert.Equal(0, window.ShowCount);
        Assert.False(window.RelationPanel.Aligned);
        Assert.False(window.MainWindow.IsDrawn);

        window.ShowRelations(PlayerId.FromOriginal(-23));
        Assert.False(window.Player1CheckBox.Checked);
        Assert.True(window.Player1Image.Checked);
        Assert.Equal(0, window.ShowCount);

        window.ShowRelations(PlayerId.Player1);
        Assert.True(window.Player1CheckBox.Checked);
        Assert.False(window.Player12CheckBox.Checked);
        Assert.Equal(0, window.ShowCount);

        window.ShowRelations(PlayerId.Player12);
        Assert.False(window.Player1CheckBox.Checked);
        Assert.True(window.Player12CheckBox.Checked);
        Assert.Equal(0, window.ShowCount);

        scope.Map.Players.SetNumberOfPlayers(12);
        scope.Map.SeatedPlayer = PlayerId.Player12;
        Player? seated = scope.Map.Players.GetPlayers(12);
        for (int i = 1; i <= 12; i++)
        {
            Player? player = scope.Map.Players.GetPlayers(i);
            player.Status = PlayerStatus.Playing;
            player.Name = $"S{i}";
            if (i != 12)
            {
                seated.FirstDaySeen.SetGrowing(i, value: 0, fill: -1);
            }
        }

        window.ShowRelations(PlayerId.Player1);
        Assert.True(window.Player1CheckBox.Checked);
        Assert.True(window.Player12CheckBox.Checked);
        Assert.Equal(1, window.ShowCount);
        Assert.Equal(12, window.ShownPlayer);
    }

    [Fact]
    public void ResetChecksClearsBothCheckBands()
    {
        using DialogScope dialogs = new();
        RecordingRelWindow window = CreateWindow(dialogs.UI);
        MarkChecks(window);
        window.Player1Image.CurrentImage = 7;
        window.ResetChecks();
        Assert.Equal(-1, window.SelectedIndex);
        Assert.False(window.Player1CheckBox.Checked);
        Assert.False(window.Player12CheckBox.Checked);
        Assert.False(window.Race1CheckBox.Checked);
        Assert.False(window.Race12CheckBox.Checked);
        Assert.Equal(10, window.Player1CheckBox.Alignment.TopOffset);
        Assert.Equal(10, window.Player12CheckBox.Alignment.TopOffset);
        Assert.Equal(185, window.Race1CheckBox.Alignment.TopOffset);
        Assert.Equal(185, window.Race12CheckBox.Alignment.TopOffset);
        Assert.Equal(7, window.Player1Image.CurrentImage);
    }

    [Fact]
    public void HighlightPlayerReachesThePlayerImageAndCheckForEachEnd()
    {
        using MapScope scope = new();
        using DialogScope dialogs = new();
        RecordingRelWindow window = CreateWindow(dialogs.UI);
        MarkChecks(window);
        window.HighlightPlayer(PlayerId.Player4);
        Assert.Equal(-1, window.SelectedIndex);
        Assert.False(window.Player1CheckBox.Checked);
        Assert.False(window.Player12CheckBox.Checked);
        Assert.Equal(10, window.Player1CheckBox.Alignment.TopOffset);
        Assert.Equal(2, window.Player1Image.CurrentImage);
        Assert.Equal(2, window.Player12Image.CurrentImage);
        Assert.Equal(5, window.Race1Image.CurrentImage);
        Assert.Equal(5, window.Race12Image.CurrentImage);

        scope.Map.SeatedPlayer = PlayerId.Independent;
        window.Players.Add(0);
        window.HighlightPlayer(PlayerId.Independent);
        Assert.Equal(0, window.SelectedIndex);
        Assert.True(window.Player1CheckBox.Checked);
        Assert.False(window.Player12CheckBox.Checked);
        Assert.Equal(20, window.Player1CheckBox.Alignment.TopOffset);
        Assert.Equal(20, window.PlayerGlow.Alignment.TopOffset);
        Assert.Equal(2, window.Player1Image.CurrentImage);

        window.Players.Clear();
        for (int i = 1; i <= 12; i++)
        {
            window.Players.Add(i);
        }

        scope.Map.Players.SetNumberOfPlayers(1);
        scope.Map.SeatedPlayer = PlayerId.Independent;
        window.HighlightPlayer(PlayerId.Player12);
        Assert.Equal(11, window.SelectedIndex);
        Assert.False(window.Player1CheckBox.Checked);
        Assert.True(window.Player12CheckBox.Checked);
        Assert.Equal(20, window.Player12CheckBox.Alignment.TopOffset);
        Assert.Equal(10, window.PlayerGlow.Alignment.TopOffset);
        Assert.Same(window.Player12CheckBox, window.FChecks[11]);
        Assert.Same(window.Player1Image, window.FImages[0]);
        Assert.Same(window.Race12Image, window.FImages[23]);
    }

    [Fact]
    public void HighlightRaceOnAMissingRaceUsesP12CB()
    {
        using DialogScope dialogs = new();
        RecordingRelWindow window = CreateWindow(dialogs.UI);
        MarkChecks(window);
        window.HighlightRace(7);
        Assert.Equal(7, window.SelectedRace);
        Assert.Equal(-1, PlayerIdExtensions.ToOriginal(window.SelectedPlayer));
        Assert.Equal(19, window.SelectedIndex);
        Assert.True(window.Player12CheckBox.Checked);
        Assert.Equal(175, window.Player12CheckBox.Alignment.TopOffset);
        Assert.False(window.Race1CheckBox.Checked);
        Assert.False(window.Race12CheckBox.Checked);
        Assert.Equal(185, window.Race1CheckBox.Alignment.TopOffset);
        Assert.Equal(2, window.Player1Image.CurrentImage);
        Assert.Equal(2, window.Player12Image.CurrentImage);
        Assert.Equal(5, window.Race1Image.CurrentImage);
        Assert.Equal(5, window.Race12Image.CurrentImage);

        window.Races.Add(7);
        window.HighlightRace(7);
        Assert.Equal(20, window.SelectedIndex);
        Assert.True(window.Race1CheckBox.Checked);
        Assert.False(window.Player12CheckBox.Checked);
        Assert.Equal(175, window.Race1CheckBox.Alignment.TopOffset);

        window.Races.Clear();
        for (int i = 0; i <= 11; i++)
        {
            window.Races.Add(i);
        }

        window.HighlightRace(11);
        Assert.Equal(31, window.SelectedIndex);
        Assert.True(window.Race12CheckBox.Checked);
        Assert.False(window.Player12CheckBox.Checked);
        Assert.Equal(175, window.Race12CheckBox.Alignment.TopOffset);
        Assert.Same(window.Race12CheckBox, window.FChecks[23]);
    }

    [Fact]
    public void APlayerShieldNamesTheRelationInTheActiveLanguage()
    {
        using MapScope scope = new();
        using DialogScope dialogs = new();
        RecordingRelWindow window = CreateWindow(dialogs.UI);
        scope.Map.Players.SetNumberOfPlayers(2);
        scope.Map.SeatedPlayer = PlayerId.Player1;
        Player seated = scope.Map.Players.GetPlayers(PlayerId.Player1);
        Player other = scope.Map.Players.GetPlayers(PlayerId.Player2);
        seated.Status = PlayerStatus.Playing;
        other.Status = PlayerStatus.Playing;
        seated.FirstDaySeen.SetGrowing(2, value: 0, fill: -1);
        other.FirstDaySeen.SetGrowing(1, value: 0, fill: -1);
        seated.DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        other.DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        window.Players.Add(1);
        window.Players.Add(2);

        IvBinaryDictionary previous = EngineFixture.Engine.Dictionary;
        IvBinaryDictionary dictionary = new();
        try
        {
            using MemoryStream stream = new();
            using (BinaryWriter writer = new(stream, encoding: Encoding.ASCII, leaveOpen: true))
            {
                WriteDictionary(writer, source: "War", translated: "Guerre");
            }

            stream.Position = 0;
            dictionary.Reader.Read(stream);
            dictionary.SetLanguage(1);
            EngineFixture.Engine.Dictionary = dictionary;

            window.HighlightPlayer(PlayerId.Player2);

            Assert.Equal("Guerre", window.Player1Image.ToolTipText[0]);
        }
        finally
        {
            EngineFixture.Engine.Dictionary = previous;
            dictionary.Dispose();
        }
    }

    private static void WriteDictionary(BinaryWriter writer, string source, string translated)
    {
        byte[] header = new byte[42];
        "MLD\x03"u8.CopyTo(header);
        header[4] = header[5] = header[6] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), value: 3);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(14), value: 42);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(18), value: 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), value: 120);
        writer.Write(header);
        for (ushort language = 0; language < 3; language++)
        {
            writer.Write((ushort)26);
            writer.Write(language);
            writer.Write("en"u8);
            writer.Write((ushort)1);
            writer.Write("US"u8);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)1252);
            writer.Write((byte)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((byte)0);
        }

        void Text(string value)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            writer.Write((ushort)bytes.Length);
            writer.Write(bytes);
        }

        Text(source);
        Text("");
        Text("");
        Text(translated);
        Text("");
    }
}

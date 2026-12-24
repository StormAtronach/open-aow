#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// Ctrl+E and Ctrl+Enter on the strategic map end the turn. A key that stays down does nothing
/// more. A click on the button still toggles. Combat keeps its own handling of those keys.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class EndTurnShortcutTests
{
    [Fact]
    public void ShortcutChecksTheButtonAndASecondShortcutDoesNotCancel()
    {
        using Play play = new();

        play.Press(69);

        Assert.True(play.Button.Checked);
        Assert.False(play.Window.MainWindow.Handled);
        Assert.Equal(EndTurnTokenEventMode.EndTurn, play.QueuedMode());

        // The end-turn token sets the cycle when it runs. A second shortcut is another
        // press of a key, and a key that is already ending the turn does not cancel it.
        // A click still does. Running the token on this bare map also starts the next
        // day, so the test leaves the cycle set and drops the queued event.
        play.LeaveTurnWaiting();

        play.Press(13);

        Assert.True(play.Button.Checked);
        Assert.Equal(0, play.QueuedCount());
    }

    [Fact]
    public void AHeldShortcutKeyDoesNothingMore()
    {
        using Play play = new();

        play.Press(69);
        play.Press(69);

        Assert.True(play.Button.Checked);
        Assert.Equal(1, play.QueuedCount());
        Assert.Equal(EndTurnTokenEventMode.EndTurn, play.QueuedMode());

        // The button is clear and the cycle is still false, the state before the token
        // runs. The same key is still down, so the shortcut does nothing more.
        play.ClearQueue();
        play.Button.Checked = false;

        play.Press(69);

        Assert.False(play.Button.Checked);
        Assert.Equal(0, play.QueuedCount());

        // Ctrl+Enter is a different key. It ends the turn on its own press.
        play.Press(13);

        Assert.True(play.Button.Checked);
        Assert.Equal(EndTurnTokenEventMode.EndTurn, play.QueuedMode());

        play.ClearQueue();
        play.Button.Checked = false;
        play.Press(13);

        Assert.False(play.Button.Checked);
        Assert.Equal(0, play.QueuedCount());

        play.Release(69);
        play.Release(13);
        play.Press(69);

        Assert.True(play.Button.Checked);
        Assert.Equal(EndTurnTokenEventMode.EndTurn, play.QueuedMode());
    }

    [Fact]
    public void AClickStillCancelsTheWaitingTurn()
    {
        using Play play = new();

        play.Click();

        Assert.True(play.Button.Checked);
        Assert.Equal(EndTurnTokenEventMode.EndTurn, play.QueuedMode());

        play.LeaveTurnWaiting();
        play.Click();

        Assert.False(play.Button.Checked);
        Assert.Equal(EndTurnTokenEventMode.CancelEndTurn, play.QueuedMode());
    }

    [Fact]
    public void ShortcutDoesNothingWhileTheButtonAnimates()
    {
        using Play play = new();
        play.Button.Animating = true;

        play.Press(69);
        play.Press(13);

        Assert.False(play.Button.Checked);
        Assert.True(play.Button.Animating);
        Assert.Equal(0, play.QueuedCount());
    }

    [Fact]
    public void ShortcutDoesNothingWithoutASeatedPlayer()
    {
        using Play play = new();
        play.Map.SeatedPlayer = null;

        play.Press(69);

        Assert.False(play.Button.Checked);
        Assert.Equal(0, play.QueuedCount());
    }

    [Fact]
    public void MouseClickDoesNothingWithoutASeatedPlayer()
    {
        using Play play = new();
        play.Map.SeatedPlayer = null;

        play.Click();

        Assert.False(play.Button.Checked);
        Assert.Equal(0, play.QueuedCount());
    }

    [Fact]
    public void CombatKeepsItsOwnShortcut()
    {
        using Play play = new();
        play.BeginCombat();

        play.Press(69);

        Assert.False(play.Button.Checked);
        Assert.True(play.Window.MainWindow.Handled);
        Assert.Equal(0, play.QueuedCount());

        play.Press(13);

        Assert.False(play.Button.Checked);
        Assert.True(play.Window.MainWindow.Handled);
        Assert.Equal(0, play.QueuedCount());
    }

    private sealed class Play : IDisposable
    {
        private readonly IDisposable _previousMapScope = EngineFixture.UseMap(StrategicMap.Current);
        private readonly IDisposable _previousCombatScope = EngineFixture.UseCombatMap(CombatMap.Current);
        private CombatMap? _combat;

        internal UIContext UI { get; } = new(EngineFixture.Engine);
        internal StrategicMap Map { get; }
        internal MapWindow Window { get; }
        internal TurnButton Button { get; }

        public Play()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
            LocalPlayerCommunicationControl playerCommunicationControl = new(EngineFixture.Engine);
            playerCommunicationControl.Setup(Map.Players.Count);
            for (int i = 0; i < Map.Players.Count; i++)
            {
                playerCommunicationControl.SetConnectionMode(mode: Map.Players.GetPlayers(i).PlayerType == PlayerType.Human
                    ? ConnectionMode.Local
                    : ConnectionMode.Global, index: PlayerId.FromInt32(i));
            }

            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(playerCommunicationControl);
            playerCommunicationControl.Release();
            Map.TokenManager.Initialize(Map.PlayerCommunicator);
            Window = new MapWindow(UI);
            Window.MainWindow = new Window(null);
            Window.MainWindow.SetVisibleWithoutUpdate(true);
            Window mainWindow = Window.MainWindow;
            mainWindow.KeyPressed += (_, e) =>
            {
                ushort key = e.Key;
                try
                {
                    Window.MapWindowKeyDown(mainWindow, ref key, e.Shift);
                }
                finally
                {
                    e.Key = key;
                }
            };
            Window.MapViewer = new HexSpriteMapViewer(null);
            TaskBar bar = UI.Add(new TaskBar(UI));
            Button = new TurnButton(null)
            {
                Window = Window.MainWindow,
                WinWidth = 1,
                WinHeight = 1,
            };
            bar.WorldTurnButton = Button;
            Button.Changed += _ => bar.TurnButtonChange();
        }

        private TaskBar Bar => UI.TaskBar;

        public void Press(ushort key) => Window.MainWindow.CheckKeyDown(ref key, shift: ShiftStates.Ctrl);

        public void Release(int key) => Window.ReleaseEndTurnKey(key);

        public void Click() => Button.CheckMouseDown(MouseButton.Left, shift: ShiftStates.None, 0, 0);

        public void BeginCombat() => _combat = new CombatMap(null, holder: EngineFixture.Engine);

        public int QueuedCount() => Control().GetCount();

        public EndTurnTokenEventMode QueuedMode()
        {
            TokenEventList events = Control().Events;
            Assert.Equal(1, events.Count);
            return Assert.IsType<EndTurnTokenEvent>(events.GetEvent(0)).Mode;
        }

        public void ClearQueue()
        {
            TokenEventList events = Control().Events;
            while (events.Count != 0)
            {
                events.Delete(0);
            }
        }

        public void LeaveTurnWaiting()
        {
            ClearQueue();
            Map.Players.GetPlayers(Map.SeatedPlayer).SetEndTurn(true);
            Button.Checked = true;
        }

        private TokenControl Control() => Map.TokenManager.GetTokenControl(Map.SeatedPlayer ?? PlayerId.Player1);

        public void Dispose()
        {
            _combat?.Dispose();
            _previousCombatScope.Dispose();
            Window.MapViewer.Dispose();
            Window.MainWindow.Dispose();
            Window.Dispose();
            Button.Dispose();
            Bar.Dispose();
            _previousMapScope.Dispose();
            Map.Dispose();
        }
    }
}

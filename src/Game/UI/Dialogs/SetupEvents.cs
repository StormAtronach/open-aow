#nullable disable warnings
// Translated from aowSetupEvents.pas.
using System.Globalization;
using Aow.Formats;
using Aow.Game.Audio;

using Aow.Game.Magic.Abilities;

using Aow.Game.Net;

using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;

using Aow.Game.World.Map;

using Aow.Rtl;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.UI.Dialogs;

public sealed partial class SetupEvents(UIContext ui) : UIModule(ui), ISetupHost
{
    public GDPlay DirectPlay { get; set; }
    public SetupControl SetupControl { get; set; }

    public bool LobbyGame { get; }

    // aowSetupEvents.pas:61
    public void ClearChat()
    {
        UI.ChatWindow.ChatMemo.Items.Clear();
        UI.ChatWindow.ChatEdit.Text = "";
    }

    // aowSetupEvents.pas:67
    public void UpdateChatPlayers()
    {
        UI.ChatWindow.PlayerList.Items.Clear();
        string allPlayers = UI.Engine.TranslateResourceString(s_allPlayersText);
        _ = UI.ChatWindow.PlayerList.Items.AddObject(allPlayers, item: null);
        if (UI.Engine.StrategicMap is not null)
        {
            for (int i = 1, last = UI.Engine.StrategicMap.Players.Count - 1; i <= last; i++)
            {
                StrategicMap strategicMap = UI.Engine.StrategicMap;
                if (i != PlayerIdExtensions.ToOriginal(strategicMap.SeatedPlayer) && strategicMap.Players.GetPlayers(i).Status != PlayerStatus.Terminated && strategicMap.PlayerCommunicator.PlayerCommunicationControl.Players[i].ConnectionMode == ConnectionMode.Remote)
                {
                    PlayerCommunicationSettings? player = strategicMap.PlayerCommunicator.PlayerCommunicationControl.Players[i];
                    Player? playerLeader = strategicMap.Players.GetPlayers(i);
                    _ = UI.ChatWindow.PlayerList.Items.AddObject(playerLeader.Leader.HeroName, item: IntToObject(player.SystemId));
                    UI.ChatWindow.PlayerList.Selected = 0;
                }
            }
        }
    }

    // aowSetupEvents.pas:84
    public void UpdatePlayerName(string name)
    {
        if (SetupControl.GetRemote() && DirectPlay.Connected)
        {
            DirectPlay.PlayerName = name;
        }
    }

    // aowSetupEvents.pas:90
    public void StartGame()
    {
        UI.SynchronizeDialog.Window.Visible = false;
        UI.ScenarioSetup.CloseSetup();
        General.StartGame(UI.General);
        if (DirectPlay.Connected)
        {
            ClearChat();
            UpdateChatPlayers();
        }
    }

    // aowSetupEvents.pas:111
    public void DPlayFileStartMessage(int id, string name, int size, in byte response)
    {
        UI.ProgressDialog.StatusLabel.Text = $"0k of {(size / 1_000).ToString(CultureInfo.InvariantCulture)}k";
        UI.ProgressDialog.TitleLabel.Text = "Receiving File";
        UI.ProgressDialog.ProgressBar.Max = size;
        UI.ProgressDialog.ProgressBar.Position = 0;
    }

    // aowSetupEvents.pas:119
    public void DPlayFileDoneMessage(int id, GDFile fileData)
        /* TODO: Implement aowDPlayComp.FData in the platform or editor service. */
        => throw new NotImplementedException();

    // aowSetupEvents.pas:125
    public void DPlayFileProgressMessage(int id, int position, int size)
    {
        if (position > UI.ProgressDialog.ProgressBar.Position)
        {
            UI.ProgressDialog.StatusLabel.Text = $"{(position / 1_000).ToString(CultureInfo.InvariantCulture)}k of {(size / 1_000).ToString(CultureInfo.InvariantCulture)}k";
            UI.ProgressDialog.ProgressBar.Position = position;
        }
    }

    // aowSetupEvents.pas:134
    public void DPlayChatMessage(string message, in int toId, in int fromId)
    {
        if (UI.ScenarioSetup.ScenarioSetupPanel.Visible)
        {
            _ = UI.ScenarioSetup.ChatMemo.Items.Add(message);
            UI.ScenarioSetup.ChatScrollPending = true;
        }
        else
        {
            _ = UI.ChatWindow.ChatMemo.Items.Add(message);
            UI.TaskBar.ChatFlash = 136;
            UI.ChatWindow.ScrollPending = true;
            _ = AudioPlayback.PlaySample("SFX\\EVENTS\\CHAT.WAV");
        }
    }

    // aowSetupEvents.pas:150
    public void DPlayMessageTimeout(GDMessage message)
        /* TODO: Implement aowDPlayComp.FToID in the platform or editor service. */
        => throw new NotImplementedException();

    // aowSetupEvents.pas:170
    public void DPlayEjected()
    {
        if (UI.ScenarioSetup.ScenarioSetupPanel.Visible)
        {
            UI.ScenarioSetup.ExitGameClick();
            MessageDialog.ResetMessageDialog(UI.MessageDialog);
            string warning = UI.Engine.TranslateResourceString(GameText.WarningText);
            UI.MessageDialog.TitleLabel.Text = warning;
            _ = UI.MessageDialog.MessageMemo.Items.Add("");
            string youWereEjectedByTheHost = UI.Engine.TranslateResourceString(s_youWereEjectedByHostText);
            _ = UI.MessageDialog.MessageMemo.Items.Add(youWereEjectedByTheHost);
            UI.MessageDialog.OKPanel.Visible = true;
            UI.MessageDialog.Window.Visible = true;
        }
    }

    // aowSetupEvents.pas:184
    public void DPlayPingMessage(int pingMilliseconds, int player)
    {
        if (UI.ScenarioSetup.ScenarioSetupPanel.Visible)
        {
            UI.ScenarioSetup.PingList.IsDrawn = false;
        }
    }

    // aowSetupEvents.pas:189
    public void CustomizeLeader(CustomizeLeaderControl control)
    {
        UI.ScenarioSetup.ScenarioSetupPanel.Visible = false;
        UI.LeaderSetupWindow.Execute(control);
    }

    // aowSetupEvents.pas:195
    public void LoadMap(string fileName)
    {
        string fileNameLocal = ExtractFileName(fileName);
        string format = AbilityRules.Format(UI.Engine.TranslateResourceString(s_loadingFormat), arguments: [fileNameLocal]);
        UI.ProgressDialog.TitleLabel.Text = format;
        UI.ProgressDialog.StatusLabel.Text = "";
        UI.ProgressDialog.ProgressBar.Position = 0;
        UI.ProgressDialog.ProgressBar.Max = 100;
        UI.ProgressDialog.Window.Visible = true;
        int previousOverlay = UI.General.Manager.PendingOverlayPriority;
        UI.General.Manager.OverlayPriority = 5_000;

        FileLogRecord previousFailure = FileBoundary.LastFailure;
        bool loaded = false;
        bool fromStream = SetupControl.Stream.Length != 0;
        bool restored = false;
        List<(UIComponent Control, bool Visible)> held = UI.Engine.StrategicMapOrNull is not null
            ? General.HoldWindowsForLoad(UI.General)
            : [];
        try
        {
            _ = DroppedObjectReport.Load(UI, fileName: fileName, load: dropped =>
            {
                GameMap beside = null;
                try
                {
                    beside = fromStream
                        ? UI.Engine.ReadDetachedMap(SetupControl.Stream, dropped: dropped, fileName: fileName, progress: (_, message, progression) => UI.General.MapProgress(message, progression))
                        : UI.Engine.ReadGameBeside(fileName, progress: (_, message, progression) => UI.General.MapProgress(message, progression), profile: GameProfile.WorldMap, dropped: dropped);

                    loaded = beside is not null;
                }
                finally
                {
                    General.RestoreWindowsAfterLoad(held);
                    restored = true;
                }

                if (loaded && !SetupControl.Settings.CustomizeLeaders)
                {
                    _ = AudioHost.SongPlayer.Stop(false);
                    AudioHost.SongPlayer.Songs.Clear();
                    _ = (AudioHost.SoundSystem?.FadeMusicVolume(0, speed: 1));
                }

                if (beside is not null)
                {
                    UI.Engine.InstallReadMap(beside);
                    if (fromStream)
                    {
                        string fileName2 = ExtractFileName(fileName);
                        UI.Engine.StrategicMap.FileName = Combine(Combine(UI.Engine.StartupDirectory, name: "Save"), name: fileName2);
                    }
                }
            });
        }
        finally
        {
            if (!restored)
            {
                General.RestoreWindowsAfterLoad(held);
            }

            UI.General.Manager.OverlayPriority = loaded ? 0 : previousOverlay;
            UI.ProgressDialog.Window.Visible = false;
        }

        if (loaded)
        {
            SetupControl.ReportMapLoaded();
        }
        else
        {
            UI.FileDialogWindow.PresentLoadFailure(fileName, previousFailure: previousFailure);
        }
    }

    // aowSetupEvents.pas:225
    public void SetupControlSettingChanged() => ScenarioSetup.UpdateScenarioSetup(UI.ScenarioSetup);

    // aowSetupEvents.pas:228
    public void EjectPlayer(int remoteId)
        /* TODO: Implement aowDPlayComp.EjectPlayer in the platform or editor service. */
        => throw new NotImplementedException();

    // aowSetupEvents.pas:231
    public void DPlayMessage(object data, in int size, in int toId, in int fromId)
    {
        if (SetupControl.Status.Contains(SetupStatuses.Busy))
        {
            SetupControl.DataReceived(data, size, senderId: fromId);
        }

        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap is not null && strategicMap.Status.Contains(HexSpriteMapStatuses.Activated))
        {
            if (strategicMap.PlayerCommunicator.PlayerCommunicationControl is RemotePlayerCommunicationControl remote)
            {
                remote.DataReceived(data, size, systemId: fromId);
            }
        }
    }

    // aowSetupEvents.pas:239
    public void Synchronize()
    {
        UI.General.Manager.Aligned = false;
        UI.ScenarioSetup.ScenarioSetupPanel.Visible = false;
        if (SetupControl.GetRemote())
        {
            UI.SynchronizeDialog.Window.Visible = true;
        }
    }

    // aowSetupEvents.pas:249
    public void CloseIncompatibleSession(int majorVersion, int minorVersion)
        /* TODO: Implement aowDPlayComp.CloseSession in the platform or editor service. */
        => throw new NotImplementedException();

    // aowSetupEvents.pas:263
    public void DPlaySessionLost()
        /* TODO: Implement aowDPlayComp.DisConnect in the platform or editor service. */
        => throw new NotImplementedException();

    // aowSetupEvents.pas:282
    public void SetupControlSendingMaps()
    {
        UI.General.Manager.OverlayPriority = 5_000;
        UI.ProgressDialog.Window.Visible = true;
        UI.ProgressDialog.TitleLabel.Text = "Transferring Files...";
        UI.ProgressDialog.StatusLabel.Text = "Please Wait";
        UI.ProgressDialog.ProgressBar.Position = 0;
    }

    // aowSetupEvents.pas:291
    public void DPlayMessageError() => UI.Engine.StrategicMap?.PlayerConnectionLost();

    // aowSetupEvents.pas:299
    public void DPlayDestroyPlayer(int id, int numberPlayers)
    {
        if (UI.ScenarioSetup.SetupControl is not null)
        {
            if (UI.ScenarioSetup.SetupControl.GetHost())
            {
                UI.ScenarioSetup.SetupControl.DisconnectPlayer(id);
            }
        }

        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap is not null && strategicMap.PlayerCommunicator.PlayerCommunicationControlOrNull is not null)
        {
            sbyte player = (sbyte)strategicMap.PlayerCommunicator.PlayerCommunicationControl.IndexOfSystemId(id);
            if (player != -1)
            {
                if (strategicMap.Players.GetPlayers(player) is not null)
                {
                    if (strategicMap.Players.GetPlayers(player).Status == PlayerStatus.Playing)
                    {
                        strategicMap.PlayerDisconnected(PlayerId.FromOriginal(player));
                    }

                    UpdateChatPlayers();
                }
            }
        }
    }

    private static readonly string s_allPlayersText = "All players";

    private static readonly string s_loadingFormat = "Loading: %s...";

    private static readonly string s_youWereEjectedByHostText = "You were ejected by the host.";

    private static readonly Guid s_applicationGuid = new("3205D060-4FF5-11D3-811F-0050042E6D24");

    internal static bool StartLobby(SetupEvents events)
        /* TODO: Implement aowDPlayComp.CheckLobby in the platform or editor service. */
        => throw new NotImplementedException();

}

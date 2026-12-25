// Translated from AoWRelations.pas.
using System.Globalization;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Graphics;
using Aow.Rtl;
namespace Aow.Game.UI.Dialogs;

// diplomatic actions, player indices, race indices, controls
public partial class RelationWindow(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window MainWindow { get; set; } = null!;
    public Image RightShield { get; private set; } = null!;
    public Image LeftShield { get; private set; } = null!;
    public Panel RelationPanel { get; set; } = null!;
    public Panel IncomingPanel { get; set; } = null!;
    public Image Player1Image { get; set; } = null!;
    public Image Player2Image { get; set; } = null!;
    public Image Player3Image { get; set; } = null!;
    public Image Player4Image { get; set; } = null!;
    public Image Player5Image { get; set; } = null!;
    public Image Player6Image { get; set; } = null!;
    public Image Player7Image { get; set; } = null!;
    public Image Player8Image { get; set; } = null!;
    public Image Player9Image { get; set; } = null!;
    public Image Player10Image { get; set; } = null!;
    public Image Player11Image { get; set; } = null!;
    public Image Player12Image { get; set; } = null!;
    public Image Race1Image { get; set; } = null!;
    public Image Race2Image { get; set; } = null!;
    public Image Race3Image { get; set; } = null!;
    public Image Race4Image { get; set; } = null!;
    public Image Race5Image { get; set; } = null!;
    public Image Race6Image { get; set; } = null!;
    public Image Race7Image { get; set; } = null!;
    public Image Race8Image { get; set; } = null!;
    public Image Race9Image { get; set; } = null!;
    public Image Race10Image { get; set; } = null!;
    public Image Race11Image { get; set; } = null!;
    public Image Race12Image { get; set; } = null!;
    public Image FaceShadow { get; private set; } = null!;
    public Memo IncomingMemo { get; set; } = null!;
    public Image IncomingIcon { get; private set; } = null!;
    public Panel MessageEditPanel { get; set; } = null!;
    public Panel SendBribePanel { get; set; } = null!;
    public Memo SendMessageMemo { get; set; } = null!;
    public HorizontalScrollBar BribeGoldSlider { get; set; } = null!;
    public Panel ActionPanel { get; private set; } = null!;
    public Panel PlayerInfoPanel { get; private set; } = null!;
    public Panel NewActionPanel { get; set; } = null!;
    public Label PlayerNameLabel { get; private set; } = null!;
    public Panel RaceInfoPanel { get; private set; } = null!;
    public Label RaceNameLabel { get; private set; } = null!;
    public Image AlignmentImage { get; private set; } = null!;
    public Label AlignmentLabel { get; private set; } = null!;
    public CheckBox Player1CheckBox { get; set; } = null!;
    public CheckBox Player2CheckBox { get; set; } = null!;
    public CheckBox Player3CheckBox { get; set; } = null!;
    public CheckBox Player4CheckBox { get; set; } = null!;
    public CheckBox Player5CheckBox { get; set; } = null!;
    public CheckBox Player6CheckBox { get; set; } = null!;
    public CheckBox Player7CheckBox { get; set; } = null!;
    public CheckBox Player8CheckBox { get; set; } = null!;
    public CheckBox Player9CheckBox { get; set; } = null!;
    public CheckBox Player10CheckBox { get; set; } = null!;
    public CheckBox Player11CheckBox { get; set; } = null!;
    public CheckBox Player12CheckBox { get; set; } = null!;
    public Image FaceFrame { get; private set; } = null!;
    public CheckBox Race1CheckBox { get; set; } = null!;
    public CheckBox Race2CheckBox { get; set; } = null!;
    public CheckBox Race3CheckBox { get; set; } = null!;
    public CheckBox Race4CheckBox { get; set; } = null!;
    public CheckBox Race5CheckBox { get; set; } = null!;
    public CheckBox Race6CheckBox { get; set; } = null!;
    public CheckBox Race7CheckBox { get; set; } = null!;
    public CheckBox Race8CheckBox { get; set; } = null!;
    public CheckBox Race9CheckBox { get; set; } = null!;
    public CheckBox Race10CheckBox { get; set; } = null!;
    public CheckBox Race11CheckBox { get; set; } = null!;
    public CheckBox Race12CheckBox { get; set; } = null!;
    public Image PlayerGlow { get; set; } = null!;
    public Label NoContactLabel { get; private set; } = null!;
    public Button SelectActionButton { get; set; } = null!;
    public ListBox<DiplomaticAction> ActionsList { get; set; } = null!;
    public Image PlayerTypeIcon { get; private set; } = null!;
    public Label PlayerTypeLabel { get; private set; } = null!;
    public Image PlayerStatusIcon { get; private set; } = null!;
    public Label PlayerStatusLabel { get; private set; } = null!;
    public Label PlayerStatusValueLabel { get; private set; } = null!;
    public Image RaceRelationIcon { get; private set; } = null!;
    public Label RaceRelationValueLabel { get; private set; } = null!;
    public Label ReceivedGoldLabel { get; private set; } = null!;
    public Label ReceivedManaLabel { get; private set; } = null!;
    public Label BribeGoldValueLabel { get; set; } = null!;
    public Label BribeManaValueLabel { get; private set; } = null!;
    public HorizontalScrollBar BribeManaSlider { get; private set; } = null!;
    public Image SendBribeIcon { get; private set; } = null!;
    public Label BribeHeaderLabel { get; private set; } = null!;
    public Panel ReceivedMessagePanel { get; set; } = null!;
    public Memo ReceivedMessageMemo { get; private set; } = null!;
    public Label ReceivedMessageHeaderLabel { get; private set; } = null!;
    public Panel IncomingInfoPanel { get; set; } = null!;
    public Memo IncomingInfoMemo { get; private set; } = null!;
    public Image IncomingInfoIcon { get; private set; } = null!;
    public Label OfTheLabel { get; private set; } = null!;
    public Label PlayerRaceLabel { get; private set; } = null!;

    public int SelectedIndex { get; private set; }

    private DiplomaticAction? _action;
    // RelationWindowCreate sets it.
    private DiplomaticActionList _actions = null!;

    public PlayerId? InfoPlayer { get; private set; } = PlayerId.Independent;
    public int InfoRace { get; private set; }
    public PlayerId? SelectedPlayer { get; private set; } = PlayerId.Independent;
    public int SelectedRace { get; private set; }
    // RelationWindowCreate sets the four lists.
    public List<int> Players { get; private set; } = null!;
    public List<int> Races { get; private set; } = null!;
    public List<Image> FImages { get; private set; } = null!;
    public List<CheckBox> FChecks { get; private set; } = null!;

    private ExecuteDoneEvent? _done;
    private DiplomaticActionEventLog? _event;
    private int _glowIntensity;
    private bool _glowIncreasing;

    // Slots 0..23 are images and slots 24..47 are check boxes, in RelWindowCreate order.
    // An index outside 0..47 throws.
    private UIComponent ControlAt(int Index) => Index is >= 0 and < 24 ? FImages[Index] : FChecks[Index - 24];

    // AoWRelations.pas:221
    public void FillPlayers()
    {
        Players.Clear();
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        for (int i = 1, last = strategicMap.Players.GetCount() - 1; i <= last; i++)
        {
            if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)i)) != -1 && strategicMap.Players.GetPlayers(i).Status == PlayerStatus.Playing)
            {
                Players.Add(i);
            }
        }

        for (int i = 1; i <= 12; i++)
        {
            CheckBox check = FChecks[i - 1];
            if (i <= Players.Count)
            {
                check.Visible = true;
                check.ToolTipText.Clear();
                int player = Players[i - 1];
                string name = UI.Engine.StrategicMap.Players.GetPlayers(player).GetName();
                _ = check.ToolTipText.Add(name);
            }
            else
            {
                check.Visible = false;
            }
        }

        int indexOf = Players.IndexOf(PlayerIdExtensions.ToOriginal(UI.Engine.StrategicMap.SeatedPlayer));
        PlayerGlow.Alignment.LeftOffset = (indexOf * 51) - 37 + 51;
        PlayerGlow.Aligned = false;
    }

    // AoWRelations.pas:241
    public void ShowRelations(PlayerId? player)
    {
        if (!SeatedCommand.Available(UI))
        {
            return;
        }

        ClearActions();
        ResetChecks();
        UI.General.Manager.OverlayPriority = 49;
        Races.Clear();
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        for (int i = 0, last = strategicMap.Races.GetCount() - 1; i <= last; i++)
        {
            if (strategicMap.Races.GetRace(i).Enabled)
            {
                Races.Add(i);
            }
        }

        for (int i = 0; i <= 11; i++)
        {
            CheckBox check = FChecks[i + 12];
            if (i < Races.Count)
            {
                check.Visible = true;
                check.ToolTipText.Clear();
                int race = Races[i];
                Race? fRacesRace = UI.Engine.StrategicMap.Races.GetRace(race);
                string raceNamesPlural = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[fRacesRace.RaceIndex]);
                _ = check.ToolTipText.Add(raceNamesPlural);
            }
            else
            {
                check.Visible = false;
            }
        }

        FillPlayers();
        _glowIntensity = 50;
        _glowIncreasing = false;
        MainWindow.Visible = true;
        if (ControlAt(PlayerIdExtensions.ToOriginal(player) + 23) is CheckBox playerCheck)
        {
            playerCheck.Checked = true;
        }

        int index = Players.IndexOf(PlayerIdExtensions.ToOriginal(UI.Engine.StrategicMap.SeatedPlayer));
        UIComponent seated = ControlAt(index + 24);
        if (seated is CheckBox seatedCheck)
        {
            seatedCheck.Checked = true;
        }

        P1CBChange(seated, slot: index);
        UI.Engine.StrategicMap.TutorialControl.ShowMessage(65, immediate: true, onceOnly: true);
    }

    // AoWRelations.pas:270
    public void ResetChecks()
    {
        SelectedIndex = -1;
        RelationPanel.Aligned = false;
        MainWindow.IsDrawn = false;
        PlayerGlow.Alignment.TopOffset = 10;
        for (int i = 0; i <= 11; i++)
        {
            CheckBox check = FChecks[i];
            check.Checked = false;
            check.Alignment.TopOffset = 10;
        }

        for (int i = 12; i <= 23; i++)
        {
            CheckBox check = FChecks[i];
            check.Checked = false;
            check.Alignment.TopOffset = 185;
        }
    }

    // AoWRelations.pas:293
    public virtual void ShowPlayerActions(PlayerId? player)
    {
        ClearActions();
        HighlightPlayer(player);
        ShowPlayerInformation(player);
        int selected = ActionsList.Selected;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        _ = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).ListDiplomaticActions(player, _actions);
        for (int i = 0, last = _actions.GetCount() - 1; i <= last; i++)
        {
            string name = _actions.GetDiplomaticActions(i).GetName(UI.Engine.StrategicMap.SeatedPlayer);
            DiplomaticAction diplomaticAction = _actions.GetDiplomaticActions(i);
            _ = ActionsList.Items.AddObject(name, item: diplomaticAction);
        }

        ActionsList.Selected = selected;
        ActionsLBChange();
        ActionPanel.Visible = true;
    }

    // AoWRelations.pas:309
    public void ShowPlayerInformation(PlayerId? player)
    {
        InfoPlayer = player;
        InfoRace = -1;
        FaceShadow.Visible = true;
        NoContactLabel.Visible = false;
        PlayerStatusValueLabel.Visible = true;
        PlayerStatusIcon.Visible = true;
        PlayerStatusLabel.Visible = true;
        PlayerInfoPanel.Visible = true;
        RaceInfoPanel.Visible = false;
        Player? playerPlayerRace = UI.Engine.StrategicMap.Players.GetPlayers(player);
        LeftShield.CurrentImage = playerPlayerRace.PlayerRace + 26;
        LeftShield.Visible = true;
        RightShield.CurrentImage = LeftShield.CurrentImage;
        RightShield.Visible = true;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        int firstDaySeen = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(player);
        NoContactLabel.Visible = firstDaySeen == -1;
        PlayerNameLabel.Visible = !NoContactLabel.Visible;
        OfTheLabel.Visible = PlayerNameLabel.Visible;
        PlayerRaceLabel.Visible = PlayerNameLabel.Visible;
        StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
        if (engineStrategicMap.Players.GetPlayers(player).GetFirstDaySeen(engineStrategicMap.SeatedPlayer) != -1)
        {
            if (player != engineStrategicMap.SeatedPlayer)
            {
                DiplomaticRelation relation = engineStrategicMap.Players.GetDiplomaticRelation(player, otherPlayer: engineStrategicMap.SeatedPlayer);
                string diplomaticRelation = UI.Engine.TranslateResourceString(GameTables.DiplomaticRelationTexts[(int)relation]);
                PlayerStatusValueLabel.Text = diplomaticRelation;
                PlayerStatusIcon.CurrentImage = relation != DiplomaticRelation.Unknown ? (int)relation + 8 : 50;
            }
            else
            {
                PlayerStatusIcon.Visible = false;
                PlayerStatusLabel.Visible = false;
                PlayerStatusValueLabel.Visible = false;
            }
        }
        else
        {
            PlayerStatusIcon.Visible = false;
            string noContact = UI.Engine.TranslateResourceString(s_noContactText);
            PlayerStatusValueLabel.Text = noContact;
        }

        string name = UI.Engine.StrategicMap.Players.GetPlayers(player).GetName();
        PlayerNameLabel.Text = name;
        OfTheLabel.Text = UI.PlayerInfoWindow.OfTheLabel.Text;
        Player? playerLocal = UI.Engine.StrategicMap.Players.GetPlayers(player);
        string raceNamesPlural = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[playerLocal.PlayerRace]);
        PlayerRaceLabel.Text = raceNamesPlural;
        StrategicMap getPlayersStrategicMap = UI.Engine.StrategicMap;
        Player? playerPlayerType = getPlayersStrategicMap.Players.GetPlayers(player);
        if (playerPlayerType.PlayerType is (>= PlayerType.Human and <= PlayerType.Cpu3) or PlayerType.Cpu4 or PlayerType.Cpu5)
        {
            PlayerTypeIcon.CurrentImage = getPlayersStrategicMap.Players.GetPlayers(player).PlayerType switch
            {
                PlayerType.Cpu1 => 1,
                PlayerType.Cpu2 => 2,
                PlayerType.Cpu3 => 3,
                PlayerType.Cpu4 => 4,
                PlayerType.Cpu5 => 5,
                PlayerType.Human or PlayerType.Independent or PlayerType.Free or _ => 0,
            };
            PlayerTypeIcon.Visible = true;
        }
        else
        {
            PlayerTypeIcon.Visible = false;
        }

        Player? player2 = UI.Engine.StrategicMap.Players.GetPlayers(player);
        string playerType = UI.Engine.TranslateResourceString(GameTables.PlayerTypeTexts[(int)player2.PlayerType]);
        PlayerTypeLabel.Text = playerType;
    }

    // AoWRelations.pas:370
    public void HighlightPlayer(PlayerId? player)
    {
        ResetChecks();
        SelectedPlayer = player;
        SelectedRace = -1;
        SelectedIndex = Players.IndexOf(PlayerIdExtensions.ToOriginal(player));
        if (SelectedIndex != -1)
        {
            CheckBox check = FChecks[SelectedIndex];
            check.Alignment.TopOffset = 20;
            check.Checked = true;
            if (UI.Engine.StrategicMap.SeatedPlayer == player)
            {
                PlayerGlow.Alignment.TopOffset = check.Alignment.TopOffset;
            }
        }

        for (int i = 0; i <= 11; i++)
        {
            Image image = FImages[i];
            if (i < Players.Count)
            {
                image.Visible = true;
                image.CurrentImage = Players[i] == PlayerIdExtensions.ToOriginal(player) ? 2 : i > Races.Count ? 0 : 1;
            }
            else
            {
                image.CurrentImage = 2;
            }

            switch (image.CurrentImage)
            {
                case 1:
                    image.ToolTipText.Clear();
                    if (SelectedPlayer is not null)
                    {
                        StrategicMap strategicMap = UI.Engine.StrategicMap;
                        if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(SelectedPlayer) != -1)
                        {
                            int playerLocal = Players[i];
                            if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)playerLocal)) != -1)
                            {
                                int player2 = Players[i];
                                if (strategicMap.Players.GetPlayers(SelectedPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)player2)) != -1)
                                {
                                    int player3 = Players[i];
                                    DiplomaticRelation diplomaticRelation = strategicMap.Players.GetDiplomaticRelation(SelectedPlayer, otherPlayer: PlayerId.FromOriginal((sbyte)player3));
                                    _ = image.ToolTipText.Add(UI.Engine.TranslateResourceString(GameTables.DiplomaticRelationTexts[(int)diplomaticRelation]));
                                }
                            }
                        }
                    }

                    break;
                default:
                    image.ToolTipText.Clear();
                    break;
            }
        }

        for (int i = 0; i <= 11; i++)
        {
            Image image = FImages[i + 12];
            image.CurrentImage = i < Races.Count ? 4 : 5;

            switch (image.CurrentImage)
            {
                case 4:
                    image.ToolTipText.Clear();
                    if (SelectedPlayer is not null)
                    {
                        StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
                        if (engineStrategicMap.Players.GetPlayers(engineStrategicMap.SeatedPlayer).GetFirstDaySeen(SelectedPlayer) != -1)
                        {
                            int race = Races[i];
                            Status playerRelation = engineStrategicMap.Races.GetRace(race).GetPlayerRelation(SelectedPlayer);
                            string status = UI.Engine.TranslateResourceString(GameTables.StatusTexts[(int)playerRelation]);
                            int race2 = Races[i];
                            int playerRelationValue = UI.Engine.StrategicMap.Races.GetRace(race2).GetPlayerRelationValue(SelectedPlayer);
                            _ = image.ToolTipText.Add($"{status} ({playerRelationValue.ToString(CultureInfo.InvariantCulture)}%)");
                        }
                    }

                    break;
                default:
                    image.ToolTipText.Clear();
                    break;
            }
        }
    }

    // AoWRelations.pas:427
    public void ShowRaceInformation(int race)
    {
        InfoPlayer = null;
        InfoRace = race.TruncateToSByte();
        LeftShield.Visible = false;
        RightShield.Visible = false;
        FaceShadow.Visible = true;
        ActionPanel.Visible = true;
        PlayerInfoPanel.Visible = false;
        RaceInfoPanel.Visible = true;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        Status playerRelation = strategicMap.Races.GetRace((sbyte)race).GetPlayerRelation(strategicMap.SeatedPlayer);
        RaceRelationIcon.CurrentImage = (int)playerRelation + 11;
        Status playerRelation2 = strategicMap.Races.GetRace((sbyte)race).GetPlayerRelation(strategicMap.SeatedPlayer);
        string status = UI.Engine.TranslateResourceString(GameTables.StatusTexts[(int)playerRelation2]);
        RaceRelationValueLabel.Text = status;
        string raceNamesPlural = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[(sbyte)race]);
        RaceNameLabel.Text = raceNamesPlural;
        switch (race)
        {
            case >= 0 and <= 3:
                string neutral = UI.Engine.TranslateResourceString(GameText.NeutralText);
                string format = AbilityRules.Format(UI.Engine.TranslateResourceString(GameText.AlignmentFormat), arguments: [neutral]);
                AlignmentLabel.Text = format;
                AlignmentImage.CurrentImage = 33;
                break;
            case >= 4 and <= 7:
                string good = UI.Engine.TranslateResourceString(GameText.GoodText);
                string formattedText = AbilityRules.Format(UI.Engine.TranslateResourceString(GameText.AlignmentFormat), arguments: [good]);
                AlignmentLabel.Text = formattedText;
                AlignmentImage.CurrentImage = 31;
                break;
            case >= 8 and <= 11:
                string evil = UI.Engine.TranslateResourceString(GameText.EvilText);
                string format2 = AbilityRules.Format(UI.Engine.TranslateResourceString(GameText.AlignmentFormat), arguments: [evil]);
                AlignmentLabel.Text = format2;
                AlignmentImage.CurrentImage = 35;
                break;
            default:
                break;
        }
    }

    // AoWRelations.pas:456
    public void HighlightRace(int race)
    {
        ResetChecks();
        SelectedPlayer = null;
        SelectedRace = race;
        int index = Races.IndexOf(race);
        // A missing race yields -1, and check 11 is P12CB, the old slot 35.
        CheckBox check = FChecks[index + 12];
        check.Alignment.TopOffset = 175;
        check.Checked = true;
        SelectedIndex = 20 + index;
        for (int i = 0; i <= 11; i++)
        {
            Image image = FImages[i];
            image.CurrentImage = i < Players.Count ? 1 : 2;

            switch (image.CurrentImage)
            {
                case 1:
                    image.ToolTipText.Clear();
                    int player = Players[i];
                    if (UI.Engine.StrategicMap.Players.GetPlayers(UI.Engine.StrategicMap.SeatedPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)player)) != -1)
                    {
                        int player2 = Players[i];
                        Status playerRelation = UI.Engine.StrategicMap.Races.GetRace(SelectedRace).GetPlayerRelation(PlayerId.FromOriginal((sbyte)player2));
                        string status = UI.Engine.TranslateResourceString(GameTables.StatusTexts[(int)playerRelation]);
                        int player3 = Players[i];
                        int playerRelationValue = UI.Engine.StrategicMap.Races.GetRace(SelectedRace).GetPlayerRelationValue(PlayerId.FromOriginal((sbyte)player3));
                        _ = image.ToolTipText.Add($"{status} ({playerRelationValue.ToString(CultureInfo.InvariantCulture)}%)");
                    }

                    break;
                default:
                    image.ToolTipText.Clear();
                    break;
            }
        }

        for (int i = 0; i <= 11; i++)
        {
            Image image = FImages[i + 12];
            image.CurrentImage = 5;
            image.ToolTipText.Clear();
        }
    }

    // AoWRelations.pas:490
    public void SetAction(DiplomaticAction? action)
    {
        if (action != _action)
        {
            _ = (_action?.Release());

            _ = (action?.AddRef());
            _action = action;
        }
    }

    // AoWRelations.pas:500
    public void FinishEvent()
    {
        DiplomaticActionEventLog? pending = _event;
        if (pending is not null)
        {
            ExecuteDoneEvent? done = _done;
            DiplomaticActionEventLog eventValue = pending;
            _done = null;
            _event = null;
            done?.Invoke(eventValue);

            _ = eventValue.Release();
        }
    }

    // AoWRelations.pas:516
    public void FinishDialog()
    {
        SetAction(null);
        UI.General.Manager.OverlayPriority = 0;
        FinishEvent();
        UI.Engine.StrategicMap.TutorialControl.ShowMessage(71, immediate: true, onceOnly: true);
    }

    // AoWRelations.pas:524
    public void ClearActions()
    {
        SetAction(null);
        NewActionPanel.Visible = true;
        IncomingPanel.Visible = false;
        MessageEditPanel.Visible = false;
        SendBribePanel.Visible = false;
        ReceivedMessagePanel.Visible = false;
        IncomingInfoPanel.Visible = false;
        _actions.Clear();
        ActionsList.Items.Clear();
        SendMessageMemo.Items.Clear();
        IncomingMemo.Items.Clear();
        ActionsLBChange();
    }

    // AoWRelations.pas:540
    public void RelationWindowCreate()
    {
        _actions = new DiplomaticActionList(null) { Holder = UI.Engine };
        Races = [];
        Players = [];
        FImages =
        [
            Player1Image, Player2Image, Player3Image, Player4Image, Player5Image, Player6Image, Player7Image, Player8Image, Player9Image, Player10Image, Player11Image, Player12Image,
            Race1Image, Race2Image, Race3Image, Race4Image, Race5Image, Race6Image, Race7Image, Race8Image, Race9Image, Race10Image, Race11Image, Race12Image,
        ];
        FChecks =
        [
            Player1CheckBox, Player2CheckBox, Player3CheckBox, Player4CheckBox, Player5CheckBox, Player6CheckBox, Player7CheckBox, Player8CheckBox, Player9CheckBox, Player10CheckBox, Player11CheckBox, Player12CheckBox,
            Race1CheckBox, Race2CheckBox, Race3CheckBox, Race4CheckBox, Race5CheckBox, Race6CheckBox, Race7CheckBox, Race8CheckBox, Race9CheckBox, Race10CheckBox, Race11CheckBox, Race12CheckBox,
        ];
    }

    // AoWRelations.pas:596
    public void RelationWindowDestroy()
    {
        _actions?.Dispose();
        FImages?.Clear();
        FChecks?.Clear();
        Players?.Clear();
        Races?.Clear();
    }

    // AoWRelations.pas:604
    public void ExitClick()
    {
        UI.General.PlayButtonSound(0);
        MainWindow.Visible = false;
    }

    // AoWRelations.pas:610
    public void P1CBChange(UIComponent sender, int slot)
    {
        // The original SetChecked call on an image is undefined, so skipped. An image has FChecked and no SetChecked. The action branch runs only for a check box.
        if (sender.Checked)
        {
            UI.General.PlayButtonSound(1);
        }
        else
        {
            UI.General.PlayButtonSound(2);
        }

        RelationPanel.Aligned = false;
        MainWindow.IsDrawn = false;
        if (sender.Checked && sender is CheckBox)
        {
            if (_action is null)
            {
                ShowPlayerActions(PlayerId.FromOriginal((sbyte)Players[slot]));
            }
            else
            {
                HighlightPlayer(PlayerId.FromOriginal((sbyte)Players[slot]));
            }
        }
    }

    // AoWRelations.pas:623
    public void R1CBChange(CheckBox sender, int slot)
    {
        CheckBox check = sender;
        if (check.Checked)
        {
            UI.General.PlayButtonSound(1);
        }
        else
        {
            UI.General.PlayButtonSound(2);
        }

        RelationPanel.Aligned = false;
        if (_action is null)
        {
            ClearActions();
            HighlightRace(Races[slot - 20].TruncateToSByte());
            ShowRaceInformation(Races[slot - 20].TruncateToByte());
        }
        else
        {
            HighlightRace(Races[slot - 20].TruncateToSByte());
        }
    }

    // AoWRelations.pas:639
    public void P1CBPreDraw(CheckBox sender, LockedSurface surface, int slot)
    {
        UIComponent component = sender;
        if (slot < Players.Count)
        {
            sbyte player2 = (sbyte)Players[slot];
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(PlayerId.FromOriginal(player2)) == -1)
            {
                ImageDraw.Required(UI.Graphics.RelationWindow, index: 28).ShowClipped(component.WinLeft, component.WinTop, lockedSurface: surface);
            }
            else
            {
                Rect r = new(component.WinLeft + 1, component.WinTop + 1, component.WinLeft + component.WinWidth - 1, component.WinTop + component.WinHeight - 1);
                strategicMap.Players.GetPlayers(player2).GetFace()?.ShowStretched(r, lockedSurface: surface);
            }

            Player? player = UI.Engine.StrategicMap.Players.GetPlayers(player2);
            ImageDraw.Required(UI.Graphics.RelationWindow, index: player.PlayerRace + 16).ShowClipped(component.WinLeft, component.WinTop, lockedSurface: surface);
        }
    }

    // AoWRelations.pas:659
    public void R1CBPreDraw(CheckBox sender, LockedSurface surface, int slot)
    {
        UIComponent control = sender;
        if (slot - 20 < Races.Count)
        {
            int race = Races[slot - 20].TruncateToSByte();
            Rect r = new(control.WinLeft + 1, control.WinTop + 1, control.WinLeft + control.WinWidth - 1, control.WinTop + control.WinHeight - 1);
            // Every race of the game set has a face.
            UI.Engine.GamePack.RaceResources.GetRaceResource(race).GetFace()!.ShowStretched(r, lockedSurface: surface);
            DiplomaticAction? action = _action;
            if (action is null && NewActionPanel.Visible && ActionsList.Selected != -1)
            {
                action = ActionsList.Items.Objects[ActionsList.Selected];
            }

            if (action is not null)
            {
                int modifier = action.GetRelationModifier(UI.Engine.StrategicMap.SeatedPlayer, race);
                if (modifier != 0)
                {
                    UI.Fonts.Age10.Color = Color.White;
                    UI.Fonts.Age10.SetTextCentered(r.Left + ((r.Right - r.Left) / 2), r.Top + 50, text: modifier.ToString(CultureInfo.InvariantCulture), lockedSurface: surface);
                }
            }
        }
    }

    // AoWRelations.pas:689
    public void P1IDraw(Image sender, LockedSurface surface, int slot)
    {
        Image component = sender;
        if (Players.Count > slot && slot != SelectedIndex)
        {
            int player = Players[slot];
            if (SelectedPlayer is not null)
            {
                StrategicMap strategicMap = UI.Engine.StrategicMap;
                if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(SelectedPlayer) != -1)
                {
                    if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)player)) != -1)
                    {
                        if (strategicMap.Players.GetPlayers(SelectedPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)player)) != -1)
                        {
                            DiplomaticRelation relation = strategicMap.Players.GetDiplomaticRelation(SelectedPlayer, otherPlayer: PlayerId.FromOriginal((sbyte)player));
                            int image = relation != DiplomaticRelation.Unknown ? (int)relation + 8 : 50;
                            ImageDraw.Required(UI.Graphics.RelationWindow, index: image).Show(component.WinLeft, component.WinTop + 8, lockedSurface: surface);
                        }
                    }
                }
            }
            else
            {
                StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
                if (engineStrategicMap.Players.GetPlayers(engineStrategicMap.SeatedPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)player)) != -1)
                {
                    Status playerRelation = engineStrategicMap.Races.GetRace(SelectedRace).GetPlayerRelation(PlayerId.FromOriginal((sbyte)player));
                    ImageDraw.Required(UI.Graphics.RelationWindow, index: (int)playerRelation + 11).ShowClipped(component.WinLeft, component.WinTop + 8, lockedSurface: surface);
                }
            }
        }
    }

    // AoWRelations.pas:715
    public void R1IDraw(Image sender, LockedSurface surface, int slot)
    {
        UIComponent s = sender;
        if (SelectedPlayer is not null && slot - 20 < Races.Count)
        {
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(SelectedPlayer) != -1)
            {
                int raceIndex = Races[slot - 20];
                Status playerRelation = strategicMap.Races.GetRace(raceIndex).GetPlayerRelation(SelectedPlayer);
                ImageDraw.Required(UI.Graphics.RelationWindow, index: (int)playerRelation + 11).ShowClipped(s.WinLeft, s.WinTop + 15, lockedSurface: surface);
            }
        }
    }

    // AoWRelations.pas:723
    public void MAcceptBtnClick()
    {
        UI.General.PlayButtonSound(0);
        DiplomaticAction? action = _action;
        if (action is not null)
        {
            string reason = "";
            if (action.Accept(reason))
            {
                FinishEvent();
                // The test above found the action, and FinishEvent leaves an action in the window.
                ShowPlayerActions(_action!.Source);
            }
            else
            {
                UI.Engine.StrategicMap.ShowMessage(reason);
            }
        }
    }

    // AoWRelations.pas:739
    public void MRejectBtnClick()
    {
        UI.General.PlayButtonSound(0);
        DiplomaticAction? action = _action;
        if (action is not null)
        {
            string reason = "";
            if (action.Reject(reason))
            {
                FinishEvent();
                // The test above found the action, and FinishEvent leaves an action in the window.
                ShowPlayerActions(_action!.Source);
            }
            else
            {
                UI.Engine.StrategicMap.ShowMessage(reason);
            }
        }
    }

    // AoWRelations.pas:755
    public void PlyrGlowUpdate()
    {
        if (_glowIncreasing)
        {
            _glowIntensity += 1;
        }
        else
        {
            _glowIntensity -= 1;
        }

        if (_glowIntensity == 20)
        {
            _glowIncreasing = true;
        }
        else
        {
            if (_glowIntensity == 50)
            {
                _glowIncreasing = false;
            }
        }

        PlayerGlow.IsDrawn = false;
    }

    // AoWRelations.pas:763
    public void PlyrGlowDraw(LockedSurface surface) => ImageDraw.Required(UI.Graphics.RelationWindow, index: 44).ShowBlended(PlayerGlow.WinLeft, PlayerGlow.WinTop, lockedSurface: surface, table: GraphicsState.IntensityBlendTable.LookupTables[_glowIntensity]);

    // AoWRelations.pas:768
    public void FaceFrPreDraw(LockedSurface surface)
    {
        Rect r = new(FaceFrame.WinLeft + 1, FaceFrame.WinTop, FaceFrame.WinLeft + FaceFrame.WinWidth, FaceFrame.WinTop + FaceFrame.WinHeight);
        if (_action is null)
        {
            if (SelectedPlayer is not null)
            {
                StrategicMap strategicMap = UI.Engine.StrategicMap;
                if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GetFirstDaySeen(SelectedPlayer) != -1)
                {
                    // Every player above the independents has a leader, and a leader that fell stays with his player.
                    strategicMap.Players.GetPlayers(SelectedPlayer).Leader!.ShowFace(r, lockedSurface: surface);
                }
            }
            else
            {
                // Every race of the game set has a face.
                UI.Engine.GamePack.RaceResources.GetRaceResource(SelectedRace).GetFace()!.Show(FaceFrame.WinLeft + 1, FaceFrame.WinTop + 3, lockedSurface: surface);
            }
        }
        else
        {
            if (_event is not null && _event.Action.Proposal.SignedAsOtherPlayer)
            {
                // Every player above the independents has a leader, and a leader that fell stays with his player.
                UI.Engine.StrategicMap.Players.GetPlayers(_event.Action.OtherPlayer).Leader!.ShowFace(r, lockedSurface: surface);
            }
            else
            {
                StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
                if (_action.Source == engineStrategicMap.SeatedPlayer)
                {
                    // Every player above the independents has a leader, and a leader that fell stays with his player.
                    engineStrategicMap.Players.GetPlayers(_action.Target).Leader!.ShowFace(r, lockedSurface: surface);
                }
                else
                {
                    if (_action.Reaction == DiplomaticActionReaction.None)
                    {
                        // Every player above the independents has a leader, and a leader that fell stays with his player.
                        UI.Engine.StrategicMap.Players.GetPlayers(_action.Source).Leader!.ShowFace(r, lockedSurface: surface);
                    }
                    else
                    {
                        // Every player above the independents has a leader, and a leader that fell stays with his player.
                        UI.Engine.StrategicMap.Players.GetPlayers(_action.Target).Leader!.ShowFace(r, lockedSurface: surface);
                    }
                }
            }
        }
    }

    // AoWRelations.pas:794. The offer enters the proposal when the player sends it (MsgSendActionBtn).
    public void SBGoldSlidChange() => BribeGoldValueLabel.Text = BribeGoldSlider.Position.ToString(CultureInfo.InvariantCulture);

    // AoWRelations.pas:800
    public void SBManaSlidChange() => BribeManaValueLabel.Text = BribeManaSlider.Position.ToString(CultureInfo.InvariantCulture);

    // AoWRelations.pas:806
    public void RelWinHide() => FinishDialog();

    // AoWRelations.pas:811
    public void ASelectClick()
    {
        if (ActionsList.Selected != -1)
        {
            SetAction(ActionsList.Items.Objects[ActionsList.Selected]);
            // The selected row keeps its action.
            ProposalView view = _action!.Proposal.View;
            if (view == ProposalView.Notice || view == ProposalView.Threat)
            {
                string reason = "";
                if (!_action.Send(ref reason))
                {
                    UI.Engine.StrategicMap.ShowMessage(reason);
                }
            }
            else if (view == ProposalView.Offer)
            {
                NewActionPanel.Visible = false;
                SendBribeIcon.Visible = true;
                SendBribePanel.Visible = true;
                BribeGoldSlider.Position = 0;
                BribeManaSlider.Position = 0;
                StrategicMap strategicMap = UI.Engine.StrategicMap;
                Player? playerGems = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer);
                BribeGoldSlider.Max = playerGems.Gems;
                Player? playerMagicControl = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer);
                BribeManaSlider.Max = playerMagicControl.MagicControl.Mana;
                SBManaSlidChange();
                SBGoldSlidChange();
                string name = _action.GetName(strategicMap.SeatedPlayer);
                BribeHeaderLabel.Text = name;
                if (_action.Proposal.Icon >= 0)
                {
                    SendBribeIcon.CurrentImage = _action.Proposal.Icon;
                }
                else
                {
                    SendBribeIcon.Visible = false;
                }
            }
            else if (view == ProposalView.Message)
            {
                NewActionPanel.Visible = false;
                MessageEditPanel.Visible = true;
            }
        }
    }

    // AoWRelations.pas:851
    public void ActionsLBChange()
    {
        RelationPanel.IsDrawn = false;
        if (ActionsList.Selected != -1)
        {
            SelectActionButton.ImageLibraryIndexDown = 37;
            SelectActionButton.ImageLibraryIndexLit = 40;
            SelectActionButton.ImageLibraryIndexUp = 34;
        }
        else
        {
            SelectActionButton.ImageLibraryIndexDown = 46;
            SelectActionButton.ImageLibraryIndexLit = 49;
            SelectActionButton.ImageLibraryIndexUp = 43;
        }
    }

    // AoWRelations.pas:868
    public void CancelSelectedAction()
    {
        if (_event is not null)
        {
            FinishEvent();
        }

        // The panel is open for an action. ReplyButtonClick can open it without one (#636).
        ShowPlayerActions(_action!.Target);
        NewActionPanel.Visible = true;
        SendBribePanel.Visible = false;
        MessageEditPanel.Visible = false;
    }

    // AoWRelations.pas:877
    public void ChangeActionMessage(Memo sender)
    {
        if (_action is not null)
        {
            string text = sender.Items.Text;
            _action.Proposal = _action.Proposal with { Message = DiplomaticProposal.Lines(text) };
        }
    }

    // AoWRelations.pas:882
    public void SendActionButtonClick()
    {
        DiplomaticAction? action = _action;
        if (action is not null)
        {
            action.Proposal = action.Proposal.WithOffer(BribeGoldSlider.Position, mana: BribeManaSlider.Position);
            string reason = "";
            if (action.Send(ref reason))
            {
                // Send keeps the action of the dialog.
                sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(_action!.Target);
                if (_event is not null && _event.Action.Proposal.SignedAsOtherPlayer)
                {
                    player = (sbyte)PlayerIdExtensions.ToOriginal(_event.Action.OtherPlayer);
                }

                FinishEvent();
                ShowPlayerActions(PlayerId.FromOriginal(player));
            }
            else
            {
                UI.Engine.StrategicMap.ShowMessage(reason);
            }
        }
    }

    // AoWRelations.pas:901
    public void ReplyButtonClick()
    {
        // The panel shows the message of an action.
        DiplomaticAction? action = UI.Engine.StrategicMap.Players.GetPlayers(_action!.Target).CreateDiplomaticAction(new SendMessage(), target: _action.Source, other: null);
        ClearActions();
        SetAction(action);
        NewActionPanel.Visible = false;
        MessageEditPanel.Visible = true;
    }

    // AoWRelations.pas:912
    public void RMCancelBtnClick()
    {
        if (_event is not null)
        {
            FinishEvent();
        }

        // The panel shows the message of an action.
        ShowPlayerActions(_action!.Source);
    }

    // AoWRelations.pas:918
    public void IIOkBtnClick()
    {
        FinishEvent();
        // The panel shows the message of an action.
        if (_action!.Source == UI.Engine.StrategicMap.SeatedPlayer)
        {
            ShowPlayerActions(_action.Target);
        }
        else
        {
            ShowPlayerActions(_action.Source);
        }
    }

    // AoWRelations.pas:925
    public void RelWinKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            MainWindow.Visible = false;
        }
    }

    private static readonly string s_noContactText = "No Contact";

    internal static void ShowDiplomaticEvent(RelationWindow dialog, DiplomaticActionEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.MainWindow, holdsLog: () => dialog._event is not null, finish: dialog.FinishDialog);
        dialog.ClearActions();
        dialog.ResetChecks();
        // { Original reports its source filename, independent of this checkout. }
        if (dialog._event is not null)
        {
            DelphiAssert.Assert(false, message: "Assertion failure", file: "D:\\AoWDev\\AoWRelations.pas", line: 663);
        }

        dialog._done = done;
        _ = eventValue.AddRef();
        dialog._event = eventValue;

        StrategicMap strategicMap = dialog.UI.Engine.StrategicMap;
        if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).Status == PlayerStatus.Playing)
        {
            dialog.ShowRelations(eventValue.Action.Target);
            dialog.SetAction(eventValue.Action);
            // SetAction stored it.
            DiplomaticProposal proposal = dialog._action!.Proposal;
            ProposalView view = proposal.View;
            if (view == ProposalView.Message)
            {
                int from = proposal.SignedAsOtherPlayer ? PlayerIdExtensions.ToOriginal(dialog._action.OtherPlayer) : PlayerIdExtensions.ToOriginal(dialog._action.Source);
                dialog.HighlightPlayer(PlayerId.FromOriginal((sbyte)from));
                dialog.ShowPlayerInformation(PlayerId.FromOriginal((sbyte)from));
                dialog.NewActionPanel.Visible = false;
                dialog.ReceivedMessagePanel.Visible = true;
                string text = proposal.MessageText;
                dialog.ReceivedMessageMemo.Items.Text = text;
                string name = dialog.UI.Engine.StrategicMap.Players.GetPlayers(from).GetName();
                string format = AbilityRules.Format(dialog.UI.Engine.TranslateResourceString(GameText.MessageFormat), arguments: [name]);
                dialog.ReceivedMessageHeaderLabel.Text = format;
            }
            else if (view == ProposalView.Offer)
            {
                dialog.NewActionPanel.Visible = false;
                if (dialog._action.Reaction == DiplomaticActionReaction.None)
                {
                    dialog.HighlightPlayer(dialog._action.Source);
                    dialog.ShowPlayerInformation(dialog._action.Source);
                    dialog.IncomingPanel.Visible = true;
                    (_, int gold, int mana) = proposal.ToFields();
                    dialog.ReceivedGoldLabel.Text = gold.ToString(CultureInfo.InvariantCulture);
                    dialog.ReceivedManaLabel.Text = mana.ToString(CultureInfo.InvariantCulture);
                    string text2 = proposal.MessageText;
                    dialog.IncomingMemo.Items.Text = text2;
                    if (proposal.Icon >= 0)
                    {
                        dialog.IncomingIcon.CurrentImage = proposal.Icon;
                    }
                }
                else
                {
                    if (dialog.UI.Engine.StrategicMap.SeatedPlayer == dialog._action.Source && dialog._action.Reaction != DiplomaticActionReaction.Ignore)
                    {
                        dialog.HighlightPlayer(dialog._action.Target);
                        dialog.ShowPlayerInformation(dialog._action.Target);
                        dialog.NewActionPanel.Visible = false;
                        dialog.IncomingInfoPanel.Visible = true;
                        string text2 = proposal.MessageText;
                        dialog.IncomingInfoMemo.Items.Text = text2;
                        if (proposal.Icon >= 0)
                        {
                            dialog.IncomingInfoIcon.CurrentImage = proposal.Icon;
                        }
                    }
                    else
                    {
                        dialog.FinishEvent();
                        if (dialog._action.Reaction == DiplomaticActionReaction.Ignore)
                        {
                            dialog.ShowPlayerActions(dialog._action.Target);
                        }
                        else
                        {
                            dialog.ShowPlayerActions(dialog._action.Source);
                        }
                    }
                }
            }
            else if (view == ProposalView.Notice)
            {
                if (dialog.UI.Engine.StrategicMap.SeatedPlayer == dialog._action.Source)
                {
                    dialog.FinishEvent();
                    dialog.ShowPlayerActions(dialog._action.Target);
                }
                else
                {
                    if (dialog.UI.Engine.StrategicMap.SeatedPlayer == dialog._action.Target)
                    {
                        dialog.HighlightPlayer(dialog._action.Source);
                        dialog.ShowPlayerInformation(dialog._action.Source);
                        dialog.NewActionPanel.Visible = false;
                        dialog.IncomingInfoPanel.Visible = true;
                        string text2 = proposal.MessageText;
                        dialog.IncomingInfoMemo.Items.Text = text2;
                        if (proposal.Icon >= 0)
                        {
                            dialog.IncomingInfoIcon.CurrentImage = proposal.Icon;
                        }
                    }
                    else
                    {
                        dialog.FinishEvent();
                        dialog.ShowPlayerActions(dialog._action.Source);
                    }
                }
            }
            else if (view == ProposalView.Threat)
            {
                dialog.HighlightPlayer(dialog._action.Source);
                dialog.ShowPlayerInformation(dialog._action.Source);
                dialog.NewActionPanel.Visible = false;
                dialog.IncomingInfoPanel.Visible = true;
                string text3 = proposal.MessageText;
                dialog.IncomingInfoMemo.Items.Text = text3;
                if (proposal.Icon >= 0)
                {
                    dialog.IncomingInfoIcon.CurrentImage = proposal.Icon;
                }
            }
        }
        else
        {
            dialog.FinishDialog();
        }
    }
}

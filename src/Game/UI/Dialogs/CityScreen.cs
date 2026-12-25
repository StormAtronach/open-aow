// Translated from AoWCityScreen.pas.
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Graphics;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiTextCompare;
using static Aow.Rtl.IntegerObjects;
namespace Aow.Game.UI.Dialogs;

// city, preview, view, action, production, queue, mode, migrations, sort, images
public sealed partial class CityScreen(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Panel UnitPanel { get; private set; } = null!;
    public ListBox UnitAbilitiesList { get; private set; } = null!;
    public Image UnitMovesIcon { get; private set; } = null!;
    public Label UnitAttackLabel { get; private set; } = null!;
    public Label UnitDefenseLabel { get; private set; } = null!;
    public Label UnitMovesLabel { get; private set; } = null!;
    public Label UnitDamageLabel { get; private set; } = null!;
    public Label UnitResistanceLabel { get; private set; } = null!;
    public Label UnitHitsLabel { get; private set; } = null!;
    public Label UnitAlignmentLabel { get; private set; } = null!;
    public Label UnitLevelLabel { get; private set; } = null!;
    public Label StructureNameLabel { get; private set; } = null!;
    public Label UnitCostLabel { get; private set; } = null!;
    public Label UnitLabel { get; private set; } = null!;
    public Label UnitTurnsLabel { get; private set; } = null!;
    public CheckBox Production1CheckBox { get; private set; } = null!;
    public CheckBox Production2CheckBox { get; private set; } = null!;
    public CheckBox Production3CheckBox { get; private set; } = null!;
    public CheckBox Production4CheckBox { get; private set; } = null!;
    public CheckBox Production5CheckBox { get; private set; } = null!;
    public CheckBox Production6CheckBox { get; private set; } = null!;
    public CheckBox Production7CheckBox { get; private set; } = null!;
    public CheckBox Production8CheckBox { get; private set; } = null!;
    public CheckBox Production9CheckBox { get; private set; } = null!;
    public CheckBox Production10CheckBox { get; private set; } = null!;
    public CheckBox Production11CheckBox { get; private set; } = null!;
    public CheckBox Production12CheckBox { get; private set; } = null!;
    public CheckBox Action4CheckBox { get; private set; } = null!;
    public CheckBox Action5CheckBox { get; private set; } = null!;
    public CheckBox Action6CheckBox { get; private set; } = null!;
    public CheckBox Action1CheckBox { get; private set; } = null!;
    public CheckBox Action2CheckBox { get; private set; } = null!;
    public CheckBox Action3CheckBox { get; private set; } = null!;
    public Panel UpgradePanel { get; private set; } = null!;
    public Label UpgradeLabel { get; private set; } = null!;
    public Memo UpgradeMemo { get; private set; } = null!;
    public Image Oval { get; private set; } = null!;
    public Image LeftShadow { get; private set; } = null!;
    public Image RightShadow { get; private set; } = null!;
    public Button CityButton3 { get; private set; } = null!;
    public Button CityButton1 { get; private set; } = null!;
    public ListBox QueueList { get; private set; } = null!;
    public Panel ActivityPanel { get; private set; } = null!;
    public Panel InfoPanel2 { get; private set; } = null!;
    public Label ActiveActionLabel { get; private set; } = null!;
    public Label ActiveActionTurnsLabel { get; private set; } = null!;
    public Panel ActivityPanel2 { get; private set; } = null!;
    public Gauge ActiveActionTurnsBar { get; private set; } = null!;
    public Button CityButton2 { get; private set; } = null!;
    public Panel InfoPanel { get; private set; } = null!;
    public Panel PopulationPanel { get; private set; } = null!;
    public Memo PopulationMemo { get; private set; } = null!;
    public Memo PopulationHeader { get; private set; } = null!;
    public Memo IncomeMemo { get; private set; } = null!;
    public Memo IncomeHeader { get; private set; } = null!;
    public Memo EnhancementsMemo { get; private set; } = null!;
    public Memo EnhancementsHeader { get; private set; } = null!;
    public Frame RightPillar { get; private set; } = null!;
    public Frame LeftPillar { get; private set; } = null!;
    public Label QueueLabel { get; private set; } = null!;
    public CheckBox LoopQueueCheckBox { get; private set; } = null!;
    public Label RepeatLabel { get; private set; } = null!;
    public Panel ActiveActionPanel { get; private set; } = null!;
    public Image CurrentActionImage { get; private set; } = null!;
    public Panel UnitPictureFramePanel { get; private set; } = null!;
    public Image UpgradePicture { get; private set; } = null!;
    public Label UpgradeCostLabel { get; private set; } = null!;
    public Label UpgradeTurnsLabel { get; private set; } = null!;
    public Panel MigratePanel { get; private set; } = null!;
    public Label MigrateTurnsLabel { get; private set; } = null!;
    public ListBox<MigrationItem> MigrationRaceList { get; private set; } = null!;
    public ListBox MigrationRelationList { get; private set; } = null!;
    public ListBox MigrationTurnsList { get; private set; } = null!;
    public VerticalScrollBar MigrationScrollBar { get; private set; } = null!;
    public Label CurrentRaceLabel { get; private set; } = null!;
    public Label CurrentRelationLabel { get; private set; } = null!;
    public Label UpgradeInfoLabel { get; private set; } = null!;
    public Memo IncomeGoldMemo { get; private set; } = null!;
    public Label MigrateInfoLabel { get; private set; } = null!;
    public UserDrawBox MapView { get; private set; } = null!;
    public Button NextCityButton { get; private set; } = null!;
    public Button PreviousCityButton { get; private set; } = null!;

    // The city that the open screen shows. ShowCity sets it and the hide clears it.
    [AllowNull]
    private City City { get => field!; set; }

    private City? CityOrNull => City;

    private CombatMap? _preview;
    private int _viewX;
    private int _viewY;
    private CityAction _action;
    private int _productionIndex;
    private int _queueIndex;
    private int _mode;
    private MigrationList? _migrations;
    private int _migrationSort;
    private int _heldMigrationRace = -1;
    // CityScreenCreate sets it.
    private List<int> _images = null!;

    // AoWCityScreen.pas:748
    public void FreePreview()
    {
        if (_preview is not null)
        {
            try
            {
                _preview.Dispose();
            }
            finally
            {
                _preview = null;
            }
        }
    }

    // AoWCityScreen.pas:757
    public void ReleaseImages()
    {
        for (int i = _images.Count - 1; i >= 0; i--)
        {
            int image = _images[i];
            _ = UI.Engine.GamePack.UnitGraphicsResources.GetUnitGraphicsResource(image).Release();
        }

        _images.Clear();
    }

    // AoWCityScreen.pas:766
    public void LoadUnitImages(int index)
    {
        GamePack gamePack = UI.Engine.GamePack;
        int graphics = gamePack.UnitResources.GetUnitResource(index).UnitGraphicsResourceIndex;
        _ = gamePack.UnitGraphicsResources.GetUnitGraphicsResource(graphics).AddRef();
        _images.Add(graphics);
    }

    // AoWCityScreen.pas:775
    public void ResetChecks()
    {
        Production1CheckBox.Checked = false;
        Production2CheckBox.Checked = false;
        Production3CheckBox.Checked = false;
        Production4CheckBox.Checked = false;
        Production5CheckBox.Checked = false;
        Production6CheckBox.Checked = false;
        Production7CheckBox.Checked = false;
        Production8CheckBox.Checked = false;
        Production9CheckBox.Checked = false;
        Production10CheckBox.Checked = false;
        Production11CheckBox.Checked = false;
        Production12CheckBox.Checked = false;
        Action1CheckBox.Checked = false;
        Action2CheckBox.Checked = false;
        Action3CheckBox.Checked = false;
        Action4CheckBox.Checked = false;
        Action5CheckBox.Checked = false;
        Action6CheckBox.Checked = false;
    }

    // AoWCityScreen.pas:797
    public void Reset()
    {
        ReleaseImages();
        _mode = 0;
        InfoPanel.Visible = true;
        InfoPanel2.Visible = true;
        ActivityPanel.Visible = false;
        ActivityPanel2.Visible = false;
        UnitPanel.Visible = false;
        UpgradePanel.Visible = false;
        MigratePanel.Visible = false;
        CityButton1.Visible = true;
        string options = UI.Engine.TranslateResourceString(GameText.OptionsText);
        CityButton1.Text = options;
        CityButton2.Visible = false;
        PreviousCityButton.Visible = !CityButton2.Visible;
        NextCityButton.Visible = !CityButton2.Visible;
        LeftShadow.Visible = UI.Engine.AnimationDetail != 0;
        RightShadow.Visible = UI.Engine.AnimationDetail != 0;
        Oval.Visible = UI.Engine.AnimationDetail != 0;
        _migrationSort = 0;
        _heldMigrationRace = -1;
        _productionIndex = 0;
        QueueList.Selected = -1;
        FreePreview();
        string queue = UI.Engine.TranslateResourceString(GameText.QueueText);
        QueueLabel.Text = queue;
        string repeat = UI.Engine.TranslateResourceString(GameText.RepeatText);
        RepeatLabel.Text = repeat;
        if (_migrations is not null)
        {
            try
            {
                _migrations.Dispose();
            }
            finally
            {
                _migrations = null;
            }
        }
    }

    // AoWCityScreen.pas:829
    public void CloseCity()
    {
        Reset();
        City = null;
        UI.General.Manager.OverlayPriority = 0;
    }

    // AoWCityScreen.pas:836
    public void SetMode(int mode)
    {
        _mode = mode;
        switch (_mode)
        {
            case 0:
                InfoPanel.Visible = true;
                InfoPanel2.Visible = true;
                ActivityPanel.Visible = false;
                ActivityPanel2.Visible = false;
                string change = UI.Engine.TranslateResourceString(GameText.ChangeText);
                CityButton1.Text = change;
                CityButton1.Visible = true;
                CityButton2.Visible = false;
                PreviousCityButton.Visible = !CityButton2.Visible;
                NextCityButton.Visible = !CityButton2.Visible;
                string exit = UI.Engine.TranslateResourceString(LayerText.ExitText);
                CityButton3.Text = exit;
                QueueList.Selected = -1;
                LeftPillar.Visible = true;
                RightPillar.Visible = true;
                MapView.WinHeight = InfoPanel.WinTop - MapView.WinTop;
                break;
            case 1:
                QueueList.Selected = -1;
                InfoPanel.Visible = false;
                InfoPanel2.Visible = false;
                ActivityPanel.Visible = true;
                ActivityPanel2.Visible = true;
                string info = UI.Engine.TranslateResourceString(GameText.InfoText);
                CityButton1.Text = info;
                string done = UI.Engine.TranslateResourceString(GameText.DoneText);
                CityButton3.Text = done;
                LeftPillar.Visible = false;
                RightPillar.Visible = false;
                MapView.WinHeight = ActivityPanel.WinTop - MapView.WinTop;
                MigrationRaceList.CaptureInput = true;
                MigrationTurnsList.CaptureInput = true;
                MigrationRelationList.CaptureInput = true;
                break;
            case 2:
                ResetChecks();
                QueueList.Selected = -1;
                InfoPanel.Visible = false;
                InfoPanel2.Visible = false;
                ActivityPanel.Visible = true;
                ActivityPanel2.Visible = true;
                LeftPillar.Visible = false;
                RightPillar.Visible = false;
                string infoText = UI.Engine.TranslateResourceString(GameText.InfoText);
                CityButton1.Text = infoText;
                string doneText = UI.Engine.TranslateResourceString(GameText.DoneText);
                CityButton3.Text = doneText;
                MigrationRaceList.CaptureInput = false;
                MigrationTurnsList.CaptureInput = false;
                MigrationRelationList.CaptureInput = false;
                MigrationRaceList.Selected = -1;
                MigrationTurnsList.Selected = -1;
                MigrationRelationList.Selected = -1;
                _heldMigrationRace = -1;
                break;
            default:
                break;
        }
    }

    // AoWCityScreen.pas:892
    public void SortMigration()
    {
        OrderMigration();
        KeepHeldMigration(intoView: true);
    }

    private void OrderMigration()
    {
        switch (_migrationSort)
        {
            case 0:
                MigrationTurnsList.Items.SortStringsNumericalAscending(linkedStrings: [MigrationRaceList.Items, MigrationRelationList.Items]);
                break;
            case 1:
                MigrationTurnsList.Items.SortStringsNumericalDescending(linkedStrings: [MigrationRaceList.Items, MigrationRelationList.Items]);
                break;
            case 2:
                MigrationRaceList.Items.SortStringsAscending(linkedStrings: [MigrationTurnsList.Items, MigrationRelationList.Items]);
                break;
            case 3:
                MigrationRaceList.Items.SortStringsDescending(linkedStrings: [MigrationTurnsList.Items, MigrationRelationList.Items]);
                break;
            case 4:
                MigrationRelationList.Items.SortStringsAscending(linkedStrings: [MigrationTurnsList.Items, MigrationRaceList.Items]);
                break;
            case 5:
                MigrationRelationList.Items.SortStringsDescending(linkedStrings: [MigrationTurnsList.Items, MigrationRaceList.Items]);
                break;
            default:
                break;
        }
    }

    // The race stays with the row across a sort and a rebuild (deviations.md section 160).
    private void KeepHeldMigration(bool intoView)
    {
        if (GateSwitches.EmulateOriginalBugs || _heldMigrationRace < 0)
        {
            return;
        }

        int index = HeldRow.IndexOf(MigrationRaceList.Items, holds: item => item is MigrationItem migration && migration.Race == _heldMigrationRace);
        SelectMigration(index);
        HeldRow.Show(index, bar: MigrationScrollBar, list: MigrationRaceList, intoView: intoView, linked: [MigrationTurnsList, MigrationRelationList]);
    }

    // AoWCityScreen.pas:904
    public int ActivityImage(CityAction action)
    {
        return action switch
        {
            CityAction.Trade => 40,
            CityAction.Upgrade => 43,
            CityAction.Fortify => City.WallType == 0 ? 41 : 42,
            CityAction.Migrate => 44,
            CityAction.Loot => 45,
            CityAction.Raze => 46,
            CityAction.Produce => 4,
            CityAction.Research => 5,
            CityAction.None or _ => 40,
        };
    }

    // AoWCityScreen.pas:919
    public void SelectDefaultAction()
    {
        ResetChecks();
        Action1CheckBox.Checked = true;
        SelectAction(CityAction.Trade);
    }

    // AoWCityScreen.pas:926
    public void SelectProduction(int index)
    {
        UnitProduction? p = City.Production.UnitProductions.GetItem(index);
        if (p is not null)
        {
            _productionIndex = index;
            if (p.Researched)
            {
                SelectAction(CityAction.Produce);
                UI.Engine.StrategicMap.TutorialControl.ShowMessage(58, immediate: true, onceOnly: true);
            }
            else
            {
                SelectAction(CityAction.Research);
            }
        }
    }

    // AoWCityScreen.pas:943
    public void SelectMigration(int index)
    {
        if (index >= 0 && index < MigrationRaceList.Items.Count)
        {
            // Every row of the list holds its race.
            MigrationItem item = MigrationRaceList.Items.Objects[index]!;
            MigrationRaceList.Selected = index;
            MigrationTurnsList.Selected = index;
            MigrationRelationList.Selected = index;
            MigrateTurnsLabel.Text = item.Time.ToString(CultureInfo.InvariantCulture);
            string raceNames = UI.Engine.TranslateResourceString(GameTables.RaceNames[City.Race]);
            string format = AbilityRules.Format(UI.Engine.TranslateResourceString(s_relationMinusFormat), arguments: [raceNames, -15]);
            MigrateInfoLabel.Text = format;
            MigrateInfoLabel.Text = $"{MigrateInfoLabel.Text}   ";
            string raceNamesText = UI.Engine.TranslateResourceString(GameTables.RaceNames[item.Race]);
            string formattedText = AbilityRules.Format(UI.Engine.TranslateResourceString(s_relationPlusFormat), arguments: [raceNamesText, 10]);
            MigrateInfoLabel.Text = MigrateInfoLabel.Text + formattedText;
            CityButton1.Visible = true;
            string migrate = UI.Engine.TranslateResourceString(s_migrateText);
            CityButton1.Text = migrate;
            _heldMigrationRace = item.Race;
        }
        else
        {
            MigrationRaceList.Selected = -1;
            MigrationTurnsList.Selected = -1;
            MigrationRelationList.Selected = -1;
            MigrateInfoLabel.Text = "";
            MigrateTurnsLabel.Text = "-";
            UpgradeInfoLabel.Text = "";
            CityButton1.Visible = false;
            _heldMigrationRace = -1;
        }
    }

    // AoWCityScreen.pas:972
    // A rebuild chooses the held race after the button is hidden. Every other call chooses the first race (deviations.md section 160).
    public void SelectAction(CityAction action, bool rebuilding = false)
    {
        if (_mode != 1)
        {
            SetMode(1);
        }

        _action = action;
        if (action != CityAction.Migrate)
        {
            _heldMigrationRace = -1;
        }
        UpgradePanel.Visible = false;
        UnitPanel.Visible = false;
        MigratePanel.Visible = false;
        UpgradePicture.CurrentImage = 21;
        UpgradeCostLabel.Text = "-";
        UpgradeTurnsLabel.Text = "-";
        UpgradeInfoLabel.Text = "";
        CityButton1.Visible = false;
        CityButton2.Visible = false;
        switch (_action)
        {
            case CityAction.Trade:
                CityButton1.Visible = true;
                string produceMerchandise = UI.Engine.TranslateResourceString(GameText.ProduceMerchandiseText);
                CityButton1.Text = produceMerchandise;
                bool queueLocked = City.Production.GetQueueLocked();
                CityButton2.Visible = !queueLocked;
                string queue = UI.Engine.TranslateResourceString(GameText.QueueText);
                CityButton2.Text = queue;
                string cityTrade = UI.Engine.TranslateResourceString(s_cityTradeText);
                UpgradeMemo.Items.Text = cityTrade;
                UpgradePanel.Visible = true;
                UpgradePicture.CurrentImage = 20;
                string produceMerchandiseText = UI.Engine.TranslateResourceString(GameText.ProduceMerchandiseText);
                UpgradeLabel.Text = produceMerchandiseText;
                break;
            case CityAction.Upgrade:
                CityButton1.Visible = true;
                string upgrade = UI.Engine.TranslateResourceString(GameText.UpgradeText);
                CityButton1.Text = upgrade;
                bool fProductionQueueLocked = City.Production.GetQueueLocked();
                CityButton2.Visible = !fProductionQueueLocked;
                string queueText = UI.Engine.TranslateResourceString(GameText.QueueText);
                CityButton2.Text = queueText;
                string cityUpgrade = UI.Engine.TranslateResourceString(s_cityUpgradeText);
                UpgradeMemo.Items.Text = cityUpgrade;
                UpgradePanel.Visible = true;
                UpgradePicture.CurrentImage = 23;
                int upgradeCost = City.UpgradeCost();
                UpgradeCostLabel.Text = upgradeCost.ToString(CultureInfo.InvariantCulture);
                int upgradeTime = City.UpgradeTime();
                UpgradeTurnsLabel.Text = upgradeTime.ToString(CultureInfo.InvariantCulture);
                string upgradeText = UI.Engine.TranslateResourceString(GameText.UpgradeText);
                UpgradeLabel.Text = upgradeText;
                string raceNamesPlural = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[City.Race]);
                string format = AbilityRules.Format(UI.Engine.TranslateResourceString(s_relationPlusFormat), arguments: [raceNamesPlural, 5]);
                UpgradeInfoLabel.Text = format;
                break;
            case CityAction.Fortify:
                CityButton1.Visible = true;
                string fortify = UI.Engine.TranslateResourceString(GameText.FortifyText);
                CityButton1.Text = fortify;
                bool queueLocked2 = City.Production.GetQueueLocked();
                CityButton2.Visible = !queueLocked2;
                string queue3 = UI.Engine.TranslateResourceString(GameText.QueueText);
                CityButton2.Text = queue3;
                string cityFortify = UI.Engine.TranslateResourceString(s_cityFortifyText);
                UpgradeMemo.Items.Text = cityFortify;
                UpgradePanel.Visible = true;
                UpgradePicture.CurrentImage = City.WallType == 0 ? 21 : 22;

                if (City.FortifyCost() > 0)
                {
                    int fortifyCost = City.FortifyCost();
                    UpgradeCostLabel.Text = fortifyCost.ToString(CultureInfo.InvariantCulture);
                    int fortifyTime = City.FortifyTime();
                    UpgradeTurnsLabel.Text = fortifyTime.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    UpgradeCostLabel.Text = "-";
                    UpgradeTurnsLabel.Text = "-";
                }

                string fortifyText = UI.Engine.TranslateResourceString(GameText.FortifyText);
                UpgradeLabel.Text = fortifyText;
                string raceNames = UI.Engine.TranslateResourceString(GameTables.RaceNames[City.Race]);
                string formattedText = AbilityRules.Format(UI.Engine.TranslateResourceString(s_relationPlusFormat), arguments: [raceNames, 5]);
                UpgradeInfoLabel.Text = formattedText;
                break;
            case CityAction.Migrate:
                MigratePanel.Visible = true;
                if (rebuilding && !GateSwitches.EmulateOriginalBugs)
                {
                    bool inView = HeldRow.IsInView(index: MigrationRaceList.Selected, list: MigrationRaceList);
                    int index = _heldMigrationRace < 0
                        ? -1
                        : HeldRow.IndexOf(MigrationRaceList.Items, holds: item => item is MigrationItem migration && migration.Race == _heldMigrationRace);
                    SelectMigration(index);
                    HeldRow.Show(index, bar: MigrationScrollBar, list: MigrationRaceList, intoView: inView, linked: [MigrationTurnsList, MigrationRelationList]);
                }
                else
                {
                    SelectMigration(0);
                }

                break;
            case CityAction.Loot:
                CityButton1.Visible = true;
                string loot = UI.Engine.TranslateResourceString(GameText.LootText);
                CityButton1.Text = loot;
                string cityLoot = UI.Engine.TranslateResourceString(s_cityLootText);
                UpgradeMemo.Items.Text = cityLoot;
                UpgradePanel.Visible = true;
                UpgradePicture.CurrentImage = 25;
                string lootText = UI.Engine.TranslateResourceString(GameText.LootText);
                UpgradeLabel.Text = lootText;
                string raceNamesText = UI.Engine.TranslateResourceString(GameTables.RaceNames[City.Race]);
                string format2 = AbilityRules.Format(UI.Engine.TranslateResourceString(s_relationMinusFormat), arguments: [raceNamesText, -30]);
                UpgradeInfoLabel.Text = format2;
                break;
            case CityAction.Raze:
                CityButton1.Visible = true;
                string raze = UI.Engine.TranslateResourceString(GameText.RazeText);
                CityButton1.Text = $"{raze}!";
                string cityRaze = UI.Engine.TranslateResourceString(s_cityRazeText);
                UpgradeMemo.Items.Text = cityRaze;
                UpgradePanel.Visible = true;
                UpgradePicture.CurrentImage = 26;
                string razeText = UI.Engine.TranslateResourceString(GameText.RazeText);
                UpgradeLabel.Text = razeText;
                string raceNames3 = UI.Engine.TranslateResourceString(GameTables.RaceNames[City.Race]);
                string format3 = AbilityRules.Format(UI.Engine.TranslateResourceString(s_relationMinusFormat), arguments: [raceNames3, -30]);
                UpgradeInfoLabel.Text = format3;
                break;
            case CityAction.Research:
            case CityAction.Produce:
                // SelectProduction chose a slot that holds a unit. A migration that ends while the screen is open can shorten the list (#636).
                Unit u = City.Production.CreateUnitProduction(_productionIndex)!;
                UnitPanel.Visible = true;
                int attack = u.GetAttack();
                UnitAttackLabel.Text = attack.ToString(CultureInfo.InvariantCulture);
                int defense = u.GetDefense();
                UnitDefenseLabel.Text = defense.ToString(CultureInfo.InvariantCulture);
                int resistance = u.GetResistance();
                UnitResistanceLabel.Text = resistance.ToString(CultureInfo.InvariantCulture);
                int damage = u.GetDamage();
                UnitDamageLabel.Text = damage.ToString(CultureInfo.InvariantCulture);
                int hits = u.GetHits();
                UnitHitsLabel.Text = hits.ToString(CultureInfo.InvariantCulture);
                int moves = u.Moves;
                UnitMovesLabel.Text = moves.ToString(CultureInfo.InvariantCulture);
                MoveTypes moveTypes = u.GetMoveTypes();
                int moveTypesToInt32 = UI.General.MoveTypesToInt32(moveTypes);
                UnitMovesIcon.CurrentImage = moveTypesToInt32;
                Units.Alignment alignment = u.GetAlignment();
                string alignmentText = UI.Engine.TranslateResourceString(GameText.AlignmentTexts[(int)alignment]);
                string format4 = AbilityRules.Format(UI.Engine.TranslateResourceString(GameText.AlignmentFormat), arguments: [alignmentText]);
                UnitAlignmentLabel.Text = format4;
                int unitLevel = u.UnitLevel;
                string format5 = AbilityRules.Format(UI.Engine.TranslateResourceString(GameText.LevelFormat), arguments: [unitLevel.ToString(CultureInfo.InvariantCulture)]);
                int upkeep = u.GetUpkeep();
                string format6 = AbilityRules.Format(UI.Engine.TranslateResourceString(GameText.UpkeepFormat), arguments: [upkeep]);
                UnitLevelLabel.Text = $"{format5} / {format6}";
                if (UI.Engine.Debug)
                {
                    int unitIndexAIPriority = RosterTables.GetUnitIndexAIPriority(u.UnitResource.UnitResourceIndex(), City.Player, relation: 0, engine: UI.Engine);
                    UI.Engine.StrategicMap.ShowMessage($"AI Prio:{unitIndexAIPriority.ToString(CultureInfo.InvariantCulture)}");
                }

                UnitAbilitiesList.Items.Clear();
                u.ListAbilities(UnitAbilitiesList.Items);
                if (_action == CityAction.Produce)
                {
                    CityButton1.Visible = true;
                    string produce = UI.Engine.TranslateResourceString(GameText.ProduceText);
                    CityButton1.Text = produce;
                    bool queueLocked3 = City.Production.GetQueueLocked();
                    CityButton2.Visible = !queueLocked3;
                    string queue4 = UI.Engine.TranslateResourceString(GameText.QueueText);
                    CityButton2.Text = queue4;
                    string name = u.GetName();
                    string format7 = AbilityRules.Format(UI.Engine.TranslateResourceString(GameText.ProduceFormat), arguments: [name]);
                    UnitLabel.Text = format7;
                    int unitProductionGold = City.Production.UnitProductionGold(_productionIndex);
                    UnitCostLabel.Text = unitProductionGold.ToString(CultureInfo.InvariantCulture);
                    int unitProductionTime = City.Production.UnitProductionTime(_productionIndex);
                    UnitTurnsLabel.Text = unitProductionTime.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    CityButton1.Visible = true;
                    string install = UI.Engine.TranslateResourceString(GameText.InstallText);
                    CityButton1.Text = install;
                    bool queueLocked3 = City.Production.GetQueueLocked();
                    CityButton2.Visible = !queueLocked3;
                    string queue4 = UI.Engine.TranslateResourceString(GameText.QueueText);
                    CityButton2.Text = queue4;
                    string name = u.GetName();
                    string format7 = AbilityRules.Format(UI.Engine.TranslateResourceString(GameText.InstallFormat), arguments: [name]);
                    UnitLabel.Text = format7;
                    int unitResearchGold = City.Production.UnitResearchGold(_productionIndex);
                    UnitCostLabel.Text = unitResearchGold.ToString(CultureInfo.InvariantCulture);
                    int unitResearchTime = City.Production.UnitResearchTime(_productionIndex);
                    UnitTurnsLabel.Text = unitResearchTime.ToString(CultureInfo.InvariantCulture);
                }

                u.Dispose();
                break;
            case CityAction.None:
            default:
                break;
        }

        PreviousCityButton.Visible = false;
        NextCityButton.Visible = false;
    }

    // AoWCityScreen.pas:1099
    public void UpdateInfo()
    {
        string name = City.GetName();
        StructureNameLabel.Text = name;
        PopulationHeader.Items.Clear();
        string population = UI.Engine.TranslateResourceString(s_populationText);
        _ = PopulationHeader.Items.Add($"{population}:");
        string raceNamesPlural = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[City.Race]);
        _ = PopulationHeader.Items.Add($" {raceNamesPlural}");
        string status = UI.Engine.TranslateResourceString(StatusText);
        _ = PopulationHeader.Items.Add($"{status}:");
        City.CivilStatus civilStatus = City.GetCivilStatus();
        string civilStatusText = UI.Engine.TranslateResourceString(CivilStatusTexts[(int)civilStatus]);
        _ = PopulationHeader.Items.Add($" {civilStatusText}");
        PopulationMemo.Items.Clear();
        City.ListCivilStatusInfo(PopulationMemo.Items);
        IncomeHeader.Items.Clear();
        string income = UI.Engine.TranslateResourceString(GameText.IncomeText);
        _ = IncomeHeader.Items.Add(income);
        string xGold = UI.Engine.TranslateResourceString(GameText.GoldFormat);
        string format = AbilityRules.Format(" " + xGold, arguments: [City.Income.ToString(CultureInfo.InvariantCulture)]);
        _ = IncomeHeader.Items.Add(format);
        IncomeMemo.Items.Clear();
        IncomeGoldMemo.Items.Clear();
        City.ListIncomeInfo(IncomeMemo.Items, values: IncomeGoldMemo.Items);
        EnhancementsHeader.Items.Clear();
        string enhancements = UI.Engine.TranslateResourceString(s_enhancementsText);
        _ = EnhancementsHeader.Items.Add(enhancements);
        EnhancementsMemo.Items.Clear();
        City.ListEnhancementsInfo(EnhancementsMemo.Items);
        if (_migrations is not null)
        {
            try
            {
                _migrations.Dispose();
            }
            finally
            {
                _migrations = null;
            }
        }

        _migrations = City.CreateMigrationSelection();
        string raceNamesPluralText = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[City.Race]);
        CurrentRaceLabel.Text = raceNamesPluralText;
        Status playerRelation = UI.Engine.StrategicMap.Races.GetRace(City.Race).GetPlayerRelation(City.Player);
        string statusText = UI.Engine.TranslateResourceString(GameTables.StatusTexts[(int)playerRelation]);
        CurrentRelationLabel.Text = statusText;
        MigrationRaceList.Items.Clear();
        MigrationTurnsList.Items.Clear();
        MigrationRelationList.Items.Clear();
        if (_migrations is not null)
        {
            for (int i = 0, last = _migrations.GetCount() - 1; i <= last; i++)
            {
                MigrationItem itemRace = _migrations.GetItems(i);
                string raceNamesPlural3 = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[itemRace.Race]);
                MigrationItem migrationItem = _migrations.GetItems(i);
                _ = MigrationRaceList.Items.AddObject(raceNamesPlural3, item: migrationItem);
                MigrationItem itemTime = _migrations.GetItems(i);
                _ = MigrationTurnsList.Items.Add(itemTime.Time.ToString(CultureInfo.InvariantCulture));
                MigrationItem itemRelation = _migrations.GetItems(i);
                string status3 = UI.Engine.TranslateResourceString(GameTables.StatusTexts[(int)itemRelation.Relation]);
                _ = MigrationRelationList.Items.Add(status3);
            }
        }

        OrderMigration();
        QueueList.Items.Clear();
        for (int i = 0, last = City.Production.Queue.GetCount() - 1; i <= last; i++)
        {
            string name2 = City.Production.Queue.GetItem(i).GetName();
            _ = QueueList.Items.Add($"{(i + 1).ToString(CultureInfo.InvariantCulture)}. {name2}");
        }

        for (int i = City.Production.Queue.GetCount(); i <= 4; i++)
        {
            string emptyQueue = UI.Engine.TranslateResourceString(GameText.EmptyQueueText);
            _ = QueueList.Items.Add($"{(i + 1).ToString(CultureInfo.InvariantCulture)}. {emptyQueue}");
        }

        int count = City.Production.Queue.GetCount();
        if (QueueList.Selected >= count)
        {
            int fQueueCount = City.Production.Queue.GetCount();
            QueueList.Selected = fQueueCount - 1;
            _queueIndex = QueueList.Selected;
        }

        LoopQueueCheckBox.Checked = City.Production.LoopQueue;
        if (City.ActiveAction != CityAction.None)
        {
            string nameProgressive = City.Production.Queue.GetItem(0).GetNameProgressive();
            ActiveActionLabel.Text = nameProgressive;
            if (City.Production.Settings.TurnsLeft != -1)
            {
                string formatTurnsLeftString = DurationText.FormatTurnsLeftString(UI.Engine, turns: City.Production.Settings.TurnsLeft);
                ActiveActionTurnsLabel.Text = formatTurnsLeftString;
                ActiveActionTurnsLabel.Visible = true;
                ActiveActionTurnsLabel.TextColor = new Color(118, 131, 103);
                ActiveActionTurnsBar.Min = 0;
                ActiveActionTurnsBar.Max = City.Production.Settings.TurnsTotal;
                ActiveActionTurnsBar.Position = City.Production.Settings.TurnsTotal - City.Production.Settings.TurnsLeft;

                ActiveActionTurnsBar.Visible = true;
            }
            else
            {
                ActiveActionTurnsLabel.Visible = false;
                ActiveActionTurnsBar.Visible = false;
            }

            // An active action comes from the active order.
            int activityImage = City.ActiveOrder!.ActivityImage(City);
            CurrentActionImage.CurrentImage = activityImage;
        }
        else
        {
            if (City.Production.Queue.GetCount() == 0)
            {
                string producingMerchandise = UI.Engine.TranslateResourceString(GameText.ProducingMerchandiseText);
                ActiveActionLabel.Text = producingMerchandise;
                string defaultText = UI.Engine.TranslateResourceString(GameText.DefaultText);
                ActiveActionTurnsLabel.Text = $"({LowerCase(defaultText)})";
                ActiveActionTurnsLabel.TextColor = new Color(118, 131, 103);
                ActiveActionTurnsBar.Visible = false;
                int activityImage = ActivityImage(CityAction.None);
                CurrentActionImage.CurrentImage = activityImage;
            }
            else
            {
                string reason = "";
                string nameProgressive = City.Production.Queue.GetItem(0).GetNameProgressive();
                ActiveActionLabel.Text = nameProgressive;
                ProductionItem? queue = City.Production.Queue.GetItem(0);
                _ = City.Production.CanExecuteProduction(queue, ref reason);
                ActiveActionTurnsLabel.Text = reason;
                ActiveActionTurnsLabel.TextColor = Color.Red;
                ActiveActionTurnsBar.Visible = false;
                int activityImage = City.Production.Queue.GetItem(0).Order.ActivityImage(City);
                CurrentActionImage.CurrentImage = activityImage;
            }
        }

        if (_mode == 1 && _action != CityAction.None)
        {
            SelectAction(_action, rebuilding: true);
        }

        Window.IsDrawn = false;
    }

    // AoWCityScreen.pas:1200
    public void ProductionEvent(CityProductionEventLog eventValue)
    {
        // The log opens the screen in the call that tested its city.
        ShowCity(eventValue.GetCity()!);
        SetMode(1);
        SelectDefaultAction();
    }

    // AoWCityScreen.pas:1207
    public void CityChanged(object sender)
    {
        if (Window.Visible && sender == CityOrNull)
        {
            if (City.Player == UI.Engine.StrategicMap.SeatedPlayer)
            {
                UpdateInfo();
            }
            else
            {
                Window.Visible = false;
            }
        }
    }

    // AoWCityScreen.pas:245
    public void ShowCity(City city)
    {
        Reset();
        City = city;
        BindCitySubject();
        UpdateInfo();
        SetMode(0);
        FreePreview();
        for (int i = 0, last = City.Production.UnitProductions.GetCount() - 1; i <= last; i++)
        {
            LoadUnitImages(City.Production.UnitProductions.GetItem(i).UnitIndex);
        }

        RandomBattleMapGenerator generator = new(UI.Engine);
        _preview = generator.BuildGuardedPreview(hexX: City.HexX, hexY: City.HexY, hexLevel: City.HexLevel);
        if (_preview is null)
        {
            _viewX = 800;
            _viewY = 800;
        }
        else
        {
            ArmyHSList armies = new(null)
            {
                Holder = UI.Engine
            };
            _ = City.ListArmies(armies);
            for (int i = 0, last = armies.GetCount() - 1; i <= last; i++)
            {
                ArmyHexSprite army = armies[i];
                int armyHexY = army.HexY;
                int hexX = army.HexX;
                int fCityHexY = City.HexY;
                int direction = HexGeometry.DeltaHexToHexNumber(City.HexX, fCityHexY, hexX, armyHexY);
                for (int j = 0, lastJ = army.Army.Units.Count - 1; j <= lastJ; j++)
                {
                    _ = CombatMap.PlaceOverviewUnit(unit: army.Army.Units.GetUnit(j), map: _preview, position: direction, index: j);
                }
            }

            armies.Dispose();
            MapObject? mapObject = _preview.CenterViewLocation;
            if (mapObject is not null)
            {
                int mapObjectHexY = mapObject.HexY;
                HexGeometry.HexToPixel(mapObject.HexX, mapObjectHexY, out _viewX, out _viewY);
                _viewX = _viewX + 16 - (MapView.WinWidth / 2);
                _viewY = _viewY + 16 - (MapView.WinHeight / 2);
            }
            else
            {
                _viewX = 800;
                _viewY = 800;
            }
        }

        UI.Engine.StrategicMap.TutorialControl.ShowMessage(56, immediate: true, onceOnly: true);
        UI.General.Manager.OverlayPriority = 49;
        Window.Visible = true;
    }

    // AoWCityScreen.pas:292
    public void CityScreenCreate() => _images = [];

    // AoWCityScreen.pas:297
    public void CityScreenDestroy() => _images?.Clear();

    // AoWCityScreen.pas:302
    public void ActivityChange(CheckBox sender, int slot)
    {
        UI.General.PlayButtonSound(1);
        if (sender.Checked)
        {
            ResetChecks();
            SelectAction((CityAction)((byte)slot + 1));
            sender.Checked = true;
        }
    }

    // AoWCityScreen.pas:313
    public void ActivityDoubleClick(CheckBox sender, int slot)
    {
        if ((CityAction)((byte)slot + 1) != CityAction.Migrate)
        {
            ResetChecks();
            SelectAction((CityAction)((byte)slot + 1));
            sender.Checked = true;
            CityBtn1Click();
        }
    }

    // AoWCityScreen.pas:324
    public void ProductionChange(CheckBox sender, int slot)
    {
        UI.General.PlayButtonSound(1);
        if (sender.Checked)
        {
            ResetChecks();
            SelectProduction(slot);
            sender.Checked = true;
        }
    }

    // AoWCityScreen.pas:335
    public void ProductionDoubleClick(CheckBox sender, int slot)
    {
        ResetChecks();
        SelectProduction(slot);
        sender.Checked = true;
        CityBtn1Click();
    }

    // AoWCityScreen.pas:343
    public void ProductionsUpdate(CheckBox sender, int slot)
    {
        UnitProduction? unitProduction = City.Production.UnitProductions.GetItem(slot);
        sender.CaptureInput = unitProduction is not null;
    }

    // AoWCityScreen.pas:348
    public void ActivityPreDraw(CheckBox sender, LockedSurface lockedSurface, int slot)
    {
        int image = ActivityImage((CityAction)((byte)slot + 1));
        ImageDraw.Required(UI.Graphics.CityWindow, index: image).Show(ActivityPanel2.AbsoluteLeft + sender.WinLeft + 2, ActivityPanel2.AbsoluteTop + sender.WinTop + 2, lockedSurface);
    }

    // AoWCityScreen.pas:354
    public void CityBtn1Click()
    {
        switch (_mode)
        {
            case 0:
                SetMode(1);
                SelectDefaultAction();
                UI.Engine.StrategicMap.TutorialControl.ShowMessage(57, immediate: true, onceOnly: true);
                break;
            case 1:
                string reason = "";
                switch (_action)
                {
                    case CityAction.Trade:
                        (bool canTrade, reason) = City.CanTrade(false);
                        if (canTrade)
                        {
                            _ = City.Trade(false);
                            SetMode(0);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Loot:
                        (bool canLoot, reason) = City.CanLoot();
                        if (canLoot)
                        {
                            _ = City.Loot();
                            SetMode(0);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Raze:
                        if (City.CanRaze(UI.Engine.StrategicMap.SeatedPlayer, ref reason))
                        {
                            _ = City.Raze(UI.Engine.StrategicMap.SeatedPlayer);
                            Window.Visible = false;
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Upgrade:
                        if (City.CanUpgrade(false, ref reason))
                        {
                            _ = City.Upgrade(false);
                            SetMode(0);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Fortify:
                        if (City.CanFortify(false, ref reason))
                        {
                            _ = City.Fortify(false);
                            SetMode(0);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Produce:
                        (bool canProduce, reason) = City.CanProduce(_productionIndex, queue: false);
                        if (canProduce)
                        {
                            UI.Engine.StrategicMap.TutorialControl.ShowMessage(59, immediate: true, onceOnly: true);
                            _ = City.Produce(_productionIndex, queue: false);
                            SetMode(0);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Research:
                        if (City.CanResearch(_productionIndex, queue: false, ref reason))
                        {
                            _ = City.Research(_productionIndex, queue: false);
                            SetMode(0);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Migrate:
                        // Every row of the list holds its race.
                        int race = MigrationRaceList.Items.Objects[MigrationRaceList.Selected]!.Race;
                        (bool canMigrate, reason) = City.CanMigrate(race);
                        if (canMigrate)
                        {
                            UI.Engine.StrategicMap.TutorialControl.ShowMessage(66, immediate: true, onceOnly: true);
                            _ = City.Migrate(race);
                            SetMode(0);
                        }

                        break;
                    case CityAction.None:
                    default:
                        break;
                }

                break;
            case 2:
                if (_queueIndex != -1)
                {
                    _ = City.Production.DeleteProduction(_queueIndex);
                }

                break;
            default:
                break;
        }
    }

    // AoWCityScreen.pas:437
    public void CityBtn2Click()
    {
        string reason = "";
        switch (_mode)
        {
            case 1:
                switch (_action)
                {
                    case CityAction.Trade:
                        (bool canTrade, reason) = City.CanTrade(true);
                        if (canTrade)
                        {
                            _ = City.Trade(true);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Upgrade:
                        if (City.CanUpgrade(true, ref reason))
                        {
                            _ = City.Upgrade(true);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Fortify:
                        if (City.CanFortify(true, ref reason))
                        {
                            _ = City.Fortify(true);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Produce:
                        (bool canProduce, reason) = City.CanProduce(_productionIndex, queue: true);
                        if (canProduce)
                        {
                            _ = City.Produce(_productionIndex, queue: true);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.Research:
                        if (City.CanResearch(_productionIndex, queue: true, ref reason))
                        {
                            _ = City.Research(_productionIndex, queue: true);
                        }
                        else
                        {
                            UI.Engine.StrategicMap.ShowWarning(reason);
                        }

                        break;
                    case CityAction.None:
                    case CityAction.Migrate:
                    case CityAction.Loot:
                    case CityAction.Raze:
                    default:
                        break;
                }

                break;
            case 2:
                if (_queueIndex == 0)
                {
                    if (City.Production.RetryProductionExecution(ref reason))
                    {
                        SetMode(0);
                    }
                    else
                    {
                        UI.Engine.StrategicMap.ShowWarning(reason);
                    }
                }

                break;
            default:
                break;
        }
    }

    // AoWCityScreen.pas:465
    public void CityBtn3Click()
    {
        UI.General.PlayButtonSound(0);
        if (_mode == 0)
        {
            Window.Visible = false;
        }
        else
        {
            SetMode(0);
        }

        UI.Engine.StrategicMap.TutorialControl.ShowMessage(60, immediate: true, onceOnly: true);
    }

    // AoWCityScreen.pas:472
    public void PreDrawProductions(CheckBox sender, LockedSurface lockedSurface, int slot)
    {
        UnitShowInfo info = default;
        Rect r = new(ActivityPanel.AbsoluteLeft + sender.WinLeft, ActivityPanel.AbsoluteTop + sender.WinTop, ActivityPanel2.AbsoluteLeft + sender.WinLeft + sender.WinWidth, ActivityPanel.AbsoluteTop + sender.WinTop + sender.WinHeight);
        // { Original uses two different panels. }
        UnitProduction? p = City.Production.UnitProductions.GetItem(slot);
        if (p is not null)
        {
            Unit? u = City.Production.CreateUnitProduction(slot);
            info.Direction = 3;
            info.Overlays = UnitOverlayModes.None;
            info.Animation = 0;
            info.Frame = 0;
            info.Looped = false;
            if (!p.Researched)
            {
                ImageDraw.Required(UI.Graphics.CityWindow, index: 5).Show(r.Left + 2, r.Top + 2, lockedSurface);
                info.Direction = 5;
                _ = (u?.Show(r.Left - 4, r.Top, lockedSurface, info));

                BlendTable lookupTable = GraphicsState.AlphaBlendTable.GetLookupTables(45);
                ImageDraw.Required(UI.Graphics.CityWindow, index: 5).ShowBlended(r.Left + 2, r.Top + 2, lockedSurface, table: lookupTable);
            }
            else
            {
                ImageDraw.Required(UI.Graphics.CityWindow, index: 4).Show(r.Left + 2, r.Top + 2, lockedSurface);
                _ = (u?.Show(r.Left - 4, r.Top, lockedSurface, info));
            }

            u?.Dispose();
        }
        else
        {
            ImageDraw.Required(UI.Graphics.CityWindow, index: 62).Show(r.Left + 2, r.Top + 2, lockedSurface);
        }
    }

    // AoWCityScreen.pas:508
    public void SortMigrationRacesClick()
    {
        _migrationSort = _migrationSort == 2 ? 3 : 2;

        SortMigration();
    }

    // AoWCityScreen.pas:515
    public void SortMigrationTurnsClick()
    {
        _migrationSort = _migrationSort == 0 ? 1 : 0;

        SortMigration();
    }

    // AoWCityScreen.pas:522
    public void SortMigrationRelationClick()
    {
        _migrationSort = _migrationSort == 4 ? 5 : 4;

        SortMigration();
    }

    // AoWCityScreen.pas:529
    public void MigrationChange(ListBox sender)
    {
        if (_mode != 2)
        {
            SelectMigration(sender.Selected);
        }
    }

    // AoWCityScreen.pas:534
    public void MigrationSBChange(VerticalScrollBar sender)
    {
        MigrationRaceList.ListOffset = sender.Position;
        MigrationTurnsList.ListOffset = sender.Position;
        MigrationRelationList.ListOffset = sender.Position;
    }

    // AoWCityScreen.pas:541
    public void UFaceDraw(UserDrawBox sender, LockedSurface lockedSurface)
    {
        Unit? u = City.Production.CreateUnitProduction(_productionIndex);
        if (u is not null)
        {
            Rect r = new(UnitPictureFramePanel.AbsoluteLeft + sender.WinLeft + 2, UnitPictureFramePanel.AbsoluteTop + sender.WinTop + 2, UnitPictureFramePanel.AbsoluteLeft + sender.WinLeft + sender.WinWidth - 4, UnitPictureFramePanel.AbsoluteTop + sender.WinTop + sender.WinHeight - 2);
            u.ShowFace(r, lockedSurface);
            u.Dispose();
        }
    }

    // AoWCityScreen.pas:558
    public void QueueLBChange(ListBox sender)
    {
        int count = City.Production.Queue.GetCount();
        if (QueueList.Selected < count && _mode != 0)
        {
            if (QueueList.Selected != -1)
            {
                _queueIndex = QueueList.Selected;
                ProductionOrder order = City.Production.Queue.GetItem(_queueIndex).Order;
                CityAction action = order.CityAction;
                if (order is ProduceUnit produce)
                {
                    _productionIndex = produce.Index;
                    bool condition = _productionIndex < 0;
                    if (!condition)
                    {
                        int fUnitProductionsCount = City.Production.UnitProductions.GetCount();
                        condition = _productionIndex >= fUnitProductionsCount;
                    }

                    if (condition)
                    {
                        _productionIndex = 0;
                    }
                }

                SelectAction(action);
                if (!GateSwitches.EmulateOriginalBugs && order is Migrate migrate)
                {
                    int migrationIndex = HeldRow.IndexOf(
                        MigrationRaceList.Items,
                        holds: item => item is MigrationItem migration && migration.Race == migrate.Race);
                    if (migrationIndex >= 0)
                    {
                        SelectMigration(migrationIndex);
                    }
                }

                SetMode(2);
                QueueList.Selected = _queueIndex;
                CityButton1.Visible = true;
                string delete = UI.Engine.TranslateResourceString(GameText.DeleteText);
                CityButton1.Text = delete;
                if (_queueIndex == 0 && City.Production.Status == ProductionControlStatus.Waiting)
                {
                    CityButton2.Visible = true;
                    string execute = UI.Engine.TranslateResourceString(GameText.ExecuteText);
                    CityButton2.Text = execute;
                }
                else
                {
                    CityButton2.Visible = false;
                }

                PreviousCityButton.Visible = false;
                NextCityButton.Visible = false;
            }
            else
            {
                SetMode(1);
                SelectDefaultAction();
            }
        }
        else
        {
            sender.Selected = _mode == 2 ? _queueIndex : -1;
        }
    }

    // AoWCityScreen.pas:597
    public void CurrentActionImageDraw(Image sender, LockedSurface lockedSurface)
    {
        UnitShowInfo info = default;
        if (City.Production.Queue.GetCount() != 0)
        {
            if (City.Production.Queue.GetItem(0).Order.UnitProductionIndex is int index)
            {
                Rect r = new(ActiveActionPanel.AbsoluteLeft + sender.WinLeft, ActiveActionPanel.AbsoluteTop + sender.WinTop, ActiveActionPanel.AbsoluteLeft + sender.WinLeft + sender.WinWidth, ActiveActionPanel.AbsoluteTop + sender.WinTop + sender.WinHeight);
                Unit? u = City.Production.CreateUnitProduction(index);
                if (u is not null)
                {
                    info.Direction = 3;
                    info.Overlays = UnitOverlayModes.None;
                    info.Animation = 0;
                    info.Frame = 0;
                    info.Looped = false;
                    if (!City.Production.UnitProductions.GetItem(index).Researched)
                    {
                        info.Direction = 5;
                    }

                    _ = u.Show(r.Left - 8, r.Top - 5, lockedSurface, info);
                    u.Dispose();
                }
            }
        }
    }

    // AoWCityScreen.pas:626
    public void LoopQueueBoxChange() => City.Production.SetLoopQueueTo(LoopQueueCheckBox.Checked);

    // AoWCityScreen.pas:631
    public void RacePortraitDraw(Image sender, LockedSurface lockedSurface)
    {
        Rect r = new(PopulationPanel.AbsoluteLeft + sender.WinLeft, PopulationPanel.AbsoluteTop + sender.WinTop, PopulationPanel.AbsoluteLeft + sender.WinLeft + sender.WinWidth, PopulationPanel.AbsoluteTop + sender.WinTop + sender.WinHeight);
        // Every race of the game set has a face.
        UI.Engine.GamePack.RaceResources.GetRaceResource(City.Race).GetFace()!.ShowStretched(r, lockedSurface);
    }

    // AoWCityScreen.pas:641
    public void MapViewDraw(UserDrawBox sender, LockedSurface lockedSurface)
    {
        if (_preview is not null)
        {
            Rect r = new(Window.WinLeft + sender.WinLeft, Window.WinTop + sender.WinTop, Window.WinLeft + sender.WinLeft + sender.WinWidth, Window.WinTop + sender.WinTop + sender.WinHeight);
            int width = r.Right - r.Left;
            int w = width;
            int h = r.Bottom - r.Top;
            int maxPixelX = _preview.MaxPixelX;
            if (_viewX + w + 16 > maxPixelX)
            {
                _viewX = _preview.MaxPixelX - w - 16;
            }

            int maxPixelY = _preview.MaxPixelY;
            if (_viewY + h + 16 > maxPixelY)
            {
                _viewY = _preview.MaxPixelY - h - 16;
            }

            if (_viewX < 16)
            {
                _viewX = 16;
            }

            if (_viewY < 16)
            {
                _viewY = 16;
            }

            LockedSurface viewSurfaceDescription = LockedSurface.CreateFrom(lockedSurface, region: r);
            _preview.SetExplorationEnabled(false);
            _preview.SetFogEnabled(false);
            _ = _preview.SetViewPort(_viewX, _viewY, mapLevel: 0, width, r.Bottom - r.Top);
            _preview.UpdateStaticScene();
            _preview.UpdateDynamicScene();
            _preview.DrawStaticScene(in viewSurfaceDescription);
            _preview.DrawDynamicScene(ref viewSurfaceDescription);
        }
    }

    // AoWCityScreen.pas:668
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        switch (key)
        {
            case 37:
                _viewX -= 16;
                MapView.IsDrawn = false;
                break;
            case 39:
                _viewX += 16;
                MapView.IsDrawn = false;
                break;
            case 38:
                _viewY -= 16;
                MapView.IsDrawn = false;
                break;
            case 40:
                _viewY += 16;
                MapView.IsDrawn = false;
                break;
            case 27:
                Window.Visible = false;
                break;
            default:
                break;
        }
    }

    // AoWCityScreen.pas:679
    public void MapViewUpdate()
    {
        CombatMap? preview = _preview;
        preview?.NewFrame();

        MapView.IsDrawn = MapView.IsDrawn && (UI.Engine.StrategicMap.Frame & 1) != 0;
    }

    // AoWCityScreen.pas:688
    public void DlgHide() => CloseCity();

    // AoWCityScreen.pas:693
    public void UAbilitiesLBMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (button == MouseButton.Right && UnitAbilitiesList.Selected > -1)
        {
            object? objectValue = UnitAbilitiesList.Items.Objects[UnitAbilitiesList.Selected];
            Ability? a = UI.Engine.GamePack.AbilityControl[AbilityId.FromInt32(ObjectToInt(objectValue))];
            if (a is not null)
            {
                UI.InfoBanner.ShowInfo(a.GetName(null), description: a.Description);
            }
        }
    }

    // Debug Mode keeps another player's city open. A missing city still ends the walk (deviations.md section 160).
    private void BindCitySubject()
        => Window.HasSubject = () => CityOrNull is null || City.Player == UI.Engine.StrategicMap.SeatedPlayer || UI.Engine.Debug;

    private bool ContinueOwnedWalk()
    {
        BindCitySubject();
        if (!Window.ValidateSubject())
        {
            return false;
        }

        StrategicMap map = UI.Engine.StrategicMap;
        Player owner = map.Players.GetPlayers(map.SeatedPlayer);
        int start = owner.Structures.FindChildIndex(CityOrNull);
        if (start < 0 || owner.Structures.GetCount() == 0)
        {
            Window.Visible = false;
            return false;
        }

        return true;
    }

    // AoWCityScreen.pas:1168
    public void PPrevClick()
    {
        if (!ContinueOwnedWalk())
        {
            return;
        }

        StrategicMap strategicMap = UI.Engine.StrategicMap;
        int start = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).Structures.FindChildIndex(CityOrNull);
        int index = start;
        index -= 1;
        if (index < 0)
        {
            StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
            index = engineStrategicMap.Players.GetPlayers(engineStrategicMap.SeatedPlayer).Structures.GetCount() - 1;
        }

        while (index != start)
        {
            StrategicMap getStructureStrategicMap = UI.Engine.StrategicMap;
            PlayerStructure s = getStructureStrategicMap.Players.GetPlayers(getStructureStrategicMap.SeatedPlayer).Structures.GetStructure(index);
            if (s is City city)
            {
                index = start + 1;
                ShowCity(city);
            }

            index += -1;
            if (index < 0)
            {
                StrategicMap getCountStrategicMap = UI.Engine.StrategicMap;
                index = getCountStrategicMap.Players.GetPlayers(getCountStrategicMap.SeatedPlayer).Structures.GetCount() - 1;
            }
        }
    }

    // AoWCityScreen.pas:1190
    public void PNextClick()
    {
        if (!ContinueOwnedWalk())
        {
            return;
        }

        StrategicMap strategicMap = UI.Engine.StrategicMap;
        int start = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).Structures.FindChildIndex(CityOrNull);
        int index = start + 1;
        StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
        if (index >= engineStrategicMap.Players.GetPlayers(engineStrategicMap.SeatedPlayer).Structures.GetCount())
        {
            index = 0;
        }

        while (index != start)
        {
            StrategicMap getStructureStrategicMap = UI.Engine.StrategicMap;
            PlayerStructure s = getStructureStrategicMap.Players.GetPlayers(getStructureStrategicMap.SeatedPlayer).Structures.GetStructure(index);
            if (s is City city)
            {
                index = start - 1;
                ShowCity(city);
            }

            index += 1;
            StrategicMap getCountStrategicMap = UI.Engine.StrategicMap;
            if (index >= getCountStrategicMap.Players.GetPlayers(getCountStrategicMap.SeatedPlayer).Structures.GetCount())
            {
                index = 0;
            }
        }
    }

    private static readonly string s_cityFortifyText = "Improves town defenses. Ground based attackers must breach the wall to enter town. First level of fortification is a wooden pallisade, the second level is a stone wall.";
    private static readonly string s_cityLootText = "Pillages the town, taking 1 turn per city hex, after which the town is turned to ruins. The amount of gold depends on the city size. Looting decreases your relation with the population's race!";
    private static readonly string s_cityRazeText = "Destroys the town instantly by burning it to the ground. Razing is faster as the loot option, but doens't deliver any gold. Razing decreases your relation with the population's race!";
    private static readonly string s_cityTradeText = "When producing merchandise, a city's income increases by 25%.";
    private static readonly string s_cityUpgradeText = "Upgrades the infrastructure of the town with the technology to buy more powerful units.";
    private static readonly string s_enhancementsText = "Enhancements";
    private static readonly string s_migrateText = "Migrate";
    private static readonly string s_populationText = "Population";

    internal static string StatusText { get; } = "Status";

    private static readonly string s_relationMinusFormat = "%s Relation %d";
    private static readonly string s_relationPlusFormat = "%s Relation +%d";

    internal static ImmutableArray<string> CivilStatusTexts { get; } = [LayerText.UnrulyText, LayerText.UnrestText, LayerText.StableText, LayerText.ContentText, LayerText.CheerfulText, "Oppressed", "Enslaved"];
}

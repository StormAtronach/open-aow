// Translated from aowMapEvents.pas.
using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Graphics;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiTextCompare;
using static Aow.Rtl.LegacyApplication;

namespace Aow.Game.UI.Dialogs;

// map control
public sealed partial class MapEvents(UIContext ui) : UIModule(ui)
{

    // Renderers of the DoubleClick keys of the structures (Structure.Views.cs). ClassRegistry adds
    // the original renderers.
    public static Catalog<StructureView, Action<MapEvents, Structure>> StructureScreens { get; } = new("map structure screen");

    // The view key names the kind. Another kind throws, and null stays null.
    internal static void AddScreen<TStructure>(StructureView view, Action<MapEvents, TStructure> open)
        where TStructure : Structure
        => StructureScreens.Add(view, value: (events, structure) => open(events, (TStructure)structure));

    // A dialog the local input opens for a spell caster: the caster kind the dialog takes and
    // the call that opens it.
    public sealed record SpellCasterScreen(Type CasterType, Action<MapEvents, SpellCaster> Open)
    {
        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public bool Equals(SpellCasterScreen? other)
            => throw new NotSupportedException("SpellCasterScreen does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("SpellCasterScreen does not support identity hashing on the game thread (issue 417).");
    }

    // The dialogs the local input opens for a spell caster, by its view key. ClassRegistry adds
    // the original dialogs.
    public static Catalog<SpellCasterView, SpellCasterScreen> SpellCasterScreens { get; } = new("spell caster screen");

    // The view key names the caster kind. Another kind throws.
    internal static void AddSpellScreen<TCaster>(SpellCasterView view, Action<MapEvents, TCaster> open)
        where TCaster : SpellCaster
        => SpellCasterScreens.Add(view, value: new SpellCasterScreen(typeof(TCaster), Open: (events, caster) => open(events, (TCaster)caster)));

    // Renderers of the event log views (EventLog.Views.cs), called with the screen, the event, the
    // immediate mode and the done callback. The original renderers ignore the mode (the three that
    // take it name it Unused), it is there for a renderer that wants it. ClassRegistry adds the
    // original renderers.
    public static Catalog<EventView, Action<MapEvents, EventLog, bool, ExecuteDoneEvent>> EventRenderers { get; } = new("map event view");

    // The view key names the kind. Another kind throws.
    internal static void AddRenderer<TLog>(EventView view, Action<MapEvents, TLog, bool, ExecuteDoneEvent> render)
        where TLog : EventLog
        => EventRenderers.Add(view, value: (events, log, mode, done) => render(events, (TLog)log, arg3: mode, done));

    // aowMapEvents.pas:93
    public void TheMapActivateAbility(AbilityActivation request)
    {
        if (request.AbilityId == AbilityId.SpellCasting)
        {
            UI.SpellBook.ShowCasting(request);
        }
        else
        {
            if (request.AbilityId == AbilityId.Construct)
            {
                UI.ConstructDialog.Execute(request);
            }
            else
            {
                if (request is UnitSelectionActivation unitSelection)
                {
                    UI.UnitSelectionDialog.Execute(unitSelection);
                }
            }
        }
    }

    // aowMapEvents.pas:100
    public void TheMapArmyChanged(Army army)
    {
        if (army is not null)
        {
            if (army == UI.General.UnitList)
            {
                TheMapArmySelected(army);
                if (UI.UnitWindow.MainWindow.Visible)
                {
                    Troop? selected = UI.General.SelectedUnit;
                    // IndexOfUnit only finds a unit of the selected army. A hero opened from
                    // another army fails that test and is still in play. The window closes when
                    // the unit is gone.
                    if (selected is null || selected.IsDisposed)
                    {
                        UI.General.SelectedUnit = null;
                        UI.UnitWindow.MainWindow.Visible = false;
                    }
                    else
                    {
                        UI.UnitWindow.ShowUnit();
                    }
                }

                if (UI.UnitBanner.BannerMenu.Visible)
                {
                    UI.UnitBanner.BannerPopupShow();
                }
            }

            if (UI.Engine.StrategicMap.SeatedPlayer == army.Player && UI.RealmWindow.Window.Visible && UI.RealmWindow.HeaderTabs.Selected == 3)
            {
                UI.RealmWindow.UpdateOverview();
            }
        }
        else
        {
            if (UI.RealmWindow.Window.Visible && UI.RealmWindow.HeaderTabs.Selected == 3)
            {
                UI.RealmWindow.UpdateOverview();
            }
        }
    }

    // aowMapEvents.pas:117
    public void TheMapArmyDeselected()
    {
        UI.General.Abilities.Clear();
        UI.General.UnitList = null;
        UI.ControlWindow.MovesLabel.Text = "";
        UI.ControlWindow.MoveIcon.Visible = false;
        UI.ControlWindow.EmptySlot1Frame.Visible = true;
        UI.ControlWindow.EmptyCheck1Frame.Visible = true;
        UI.ControlWindow.EmptySlot2Frame.Visible = true;
        UI.ControlWindow.EmptyCheck2Frame.Visible = true;
        UI.ControlWindow.EmptySlot3Frame.Visible = true;
        UI.ControlWindow.EmptyCheck3Frame.Visible = true;
        UI.ControlWindow.EmptySlot4Frame.Visible = true;
        UI.ControlWindow.EmptyCheck4Frame.Visible = true;
        UI.ControlWindow.EmptySlot5Frame.Visible = true;
        UI.ControlWindow.EmptyCheck5Frame.Visible = true;
        UI.ControlWindow.EmptySlot6Frame.Visible = true;
        UI.ControlWindow.EmptyCheck6Frame.Visible = true;
        UI.ControlWindow.EmptySlot7Frame.Visible = true;
        UI.ControlWindow.EmptyCheck7Frame.Visible = true;
        UI.ControlWindow.EmptySlot8Frame.Visible = true;
        UI.ControlWindow.EmptyCheck8Frame.Visible = true;
        UI.ControlWindow.MainWindow.Visible = false;
        UI.TaskBar.PartyButton.Visible = false;
        if (UI.UnitWindow.MainWindow.Visible)
        {
            UI.UnitWindow.MainWindow.Visible = false;
        }
    }

    // aowMapEvents.pas:144
    public void TheMapArmyDestroyed(Army army)
    {
        if (army is not null && army == UI.General.UnitList)
        {
            TheMapArmyDeselected();
        }

        if (UI.RealmWindow.Window.Visible && UI.RealmWindow.HeaderTabs.Selected == 3)
        {
            UI.RealmWindow.UpdateOverview();
        }
    }

    // aowMapEvents.pas:150
    public void TheMapArmySelected(Army army)
    {
        int count = 0;
        for (int i = 0; i <= 7; i++)
        {
            UI.General.SelectedUnits[i] = -1;
        }

        for (int i = 0, last = army.Units.Count - 1; i <= last; i++)
        {
            if (!army.GetUnitConcealedForPlayer(i, player: UI.Engine.StrategicMap.SeatedPlayer))
            {
                UI.General.SelectedUnits[count] = i;
                count += 1;
            }
        }

        UI.General.UnitList = army;
        UI.ControlWindow.UpdateArmy();
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap.SeatedPlayer == army.Player)
        {
            strategicMap.TutorialControl.ShowMessage(63, immediate: true, onceOnly: true);
        }
    }

    // aowMapEvents.pas:167
    public void TheMapDayChanged(int day)
    {
        if (UI.Engine.StrategicMap.Status.Contains(HexSpriteMapStatuses.Activated))
        {
            UI.TaskBar.WorldTurnButton.LastPlayer = -1;
        }

        string format = AbilityRules.Format(UI.Engine.TranslateResourceString(s_dayFormat), arguments: [day]);
        UI.PlayerInfoWindow.TurnLabel.Text = format;
        UI.MapEvents.TheMapGemsChanged((sbyte)PlayerIdExtensions.ToOriginal(UI.Engine.StrategicMap.SeatedPlayer));
        UI.MapEvents.TheMapIncomeChanged((sbyte)PlayerIdExtensions.ToOriginal(UI.Engine.StrategicMap.SeatedPlayer));
        if (UI.RealmWindow.Window.Visible)
        {
            UI.RealmWindow.UpdateOverview();
        }
    }

    // aowMapEvents.pas:187
    public void TheMapEndTurn(sbyte player, bool cancelled)
    {
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (PlayerIdExtensions.ToOriginal(strategicMap.SeatedPlayer) == player && strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GameOverStatus == GameOverStatus.None)
        {
            if (cancelled)
            {
                UI.TaskBar.WorldTurnButton.IsDrawn = false;
                UI.TaskBar.WorldTurnButton.ButtonChecked = false;
            }
            else
            {
                UI.General.HideTransientWindows();
            }
        }

        UI.TaskBar.PlayerIndicatorFrame.IsDrawn = false;
    }

    // aowMapEvents.pas:198
    public void TheMapExecuteEventLog(EventLog eventValue, bool mode, ExecuteDoneEvent? done)
    {
        if (!mode)
        {
            UI.General.HideTransientWindows();
        }

        // None has no renderer and nothing shows. The original does not report such an event done.
        if (EventRenderers.TryGet(eventValue.View(), out Action<MapEvents, EventLog, bool, ExecuteDoneEvent>? render))
        {
            WindowControl[] openWindows = UI.General.FindTransientWindows();
            WindowManager manager = UI.General.Manager;
            int appliedOverlay = manager.OverlayPriority;
            int pendingOverlay = manager.PendingOverlayPriority;
            try
            {
                // The windows accept a log that nobody waits for.
                render(this, eventValue, arg3: mode, done!);
            }
            catch when (!GateSwitches.EmulateOriginalBugs)
            {
                // A window that is half open cannot draw what it shows, so it closes (docs/specs/deviations.md section 166).
                // It reports its log when it hides, and a callback that fails there stops neither the loop nor the first failure.
                foreach (WindowControl window in UI.General.FindTransientWindows().Where(window => !openWindows.Contains(window)))
                {
                    TeardownSequence.RunRelease(name: "half open window", release: () => window.Visible = false);
                }

                // The overlay returns to the value it had before this log. When the log closed a window that was open, the
                // overlay of that window went with it, as after any close (docs/specs/deviations.md section 240).
                bool isEachStillOpen = openWindows.All(static window => window.Visible);
                TeardownSequence.RunRelease(name: "event overlay", release: () => manager.RestoreOverlay(
                    applied: isEachStillOpen ? appliedOverlay : 0,
                    pending: isEachStillOpen ? pendingOverlay : 0));
                throw;
            }
        }
        else if (!GateSwitches.EmulateOriginalBugs)
        {
            done?.Invoke(eventValue);
        }
    }

    // aowMapEvents.pas:287
    public void TheMapGameOver()
    {
    }

    // aowMapEvents.pas:290
    public void TheMapGemsChanged(sbyte player)
    {
        bool update = false;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (PlayerIdExtensions.ToOriginal(strategicMap.SeatedPlayer) == player)
        {
            update = true;
        }
        else
        {
            if (strategicMap.CombatMap is not null)
            {
                if (PlayerIdExtensions.ToOriginal(strategicMap.CombatMap.SeatedPlayer) == player)
                {
                    update = true;
                }
            }
        }

        if (update)
        {
            if (player == -1)
            {
                update = false;
            }
            else
            {
                if (strategicMap.Players.GetPlayers(player).PlayerType != PlayerType.Human)
                {
                    update = false;
                }
            }

            if (!update)
            {
                // { The original clears both income signs when the gold display is cleared. }
                UI.TaskBar.WorldGoldTotalLabel.Text = "";
                UI.TaskBar.WorldGoldSignLabel.Text = "";
                UI.TaskBar.WorldManaSignLabel.Text = "";
            }
            else
            {
                Player? playerLocal = strategicMap.Players.GetPlayers(player);
                UI.TaskBar.WorldGoldTotalLabel.Text = playerLocal.Gems.ToString(CultureInfo.InvariantCulture);
                if (UI.RealmWindow.Window.Visible && UI.RealmWindow.HeaderTabs.Selected == 0)
                {
                    UI.RealmWindow.UpdateOverview();
                }
            }

            UI.TaskBar.CombatGoldTotalLabel.Text = UI.TaskBar.WorldGoldTotalLabel.Text;
            UI.TaskBar.CombatGoldSignLabel.Text = UI.TaskBar.WorldGoldSignLabel.Text;
            UI.TaskBar.CombatManaSignLabel.Text = UI.TaskBar.WorldManaSignLabel.Text;
        }
    }

    // aowMapEvents.pas:320
    public void TheMapGlobalMagicChanged()
    {
        GlobalMagicChanged(UI.MagicWindow);
        UI.Find<DisjunctionDialog>()?.RefreshWhileOpen();
    }

    // aowMapEvents.pas:323
    public void TheMapIncomeChanged(sbyte player)
    {
        bool update = false;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (PlayerIdExtensions.ToOriginal(strategicMap.SeatedPlayer) == player)
        {
            update = true;
        }
        else
        {
            if (strategicMap.CombatMap is not null)
            {
                if (PlayerIdExtensions.ToOriginal(strategicMap.CombatMap.SeatedPlayer) == player)
                {
                    update = true;
                }
            }
        }

        if (update)
        {
            if (player == -1)
            {
                update = false;
            }
            else
            {
                if (strategicMap.Players.GetPlayers(player).PlayerType != PlayerType.Human)
                {
                    update = false;
                }
            }

            if (!update)
            {
                UI.TaskBar.WorldGoldIncomeLabel.Text = "";
            }
            else
            {
                int upkeep = strategicMap.Players.GetPlayers(player).GetUpkeep();
                int netIncome = strategicMap.Players.GetPlayers(player).Income - upkeep;
                if (netIncome >= 0)
                {
                    UI.TaskBar.WorldGoldSignLabel.Text = "+";
                    UI.TaskBar.WorldGoldSignLabel.TextColor = new Color(119, 255, 119);
                    UI.TaskBar.WorldGoldIncomeLabel.TextColor = new Color(119, 255, 119);
                }
                else
                {
                    UI.TaskBar.WorldGoldSignLabel.Text = "-";
                    UI.TaskBar.WorldGoldSignLabel.TextColor = new Color(119, 0, 0);
                    UI.TaskBar.WorldGoldIncomeLabel.TextColor = new Color(119, 0, 0);
                }

                UI.TaskBar.WorldGoldIncomeLabel.Text = Math.Abs(netIncome).ToString(CultureInfo.InvariantCulture);
                if (UI.RealmWindow.Window.Visible && UI.RealmWindow.HeaderTabs.Selected == 0)
                {
                    UI.RealmWindow.UpdateOverview();
                }
            }

            UI.TaskBar.CombatGoldIncomeLabel.Text = UI.TaskBar.WorldGoldIncomeLabel.Text;
            UI.TaskBar.CombatGoldSignLabel.Text = UI.TaskBar.WorldGoldSignLabel.Text;
            UI.TaskBar.CombatGoldSignLabel.TextColor = UI.TaskBar.WorldGoldSignLabel.TextColor;
            UI.TaskBar.CombatGoldIncomeLabel.TextColor = UI.TaskBar.WorldGoldIncomeLabel.TextColor;
        }
    }

    // aowMapEvents.pas:362
    public void TheMapMapChanged(ref readonly MapChangedInfo info)
    {
        if (info.MapLevel == UI.ScannerWindow.Scanner.Level)
        {
            UI.ScannerWindow.Scanner.DrawMap(info.Bounds.Left - 6, info.Bounds.Top - 6, info.Bounds.Right - info.Bounds.Left, info.Bounds.Bottom - info.Bounds.Top);
        }
    }

    // aowMapEvents.pas:370
    public void TheMapScannerIconsChanged(ref readonly MapChangedInfo info)
    {
        if (info.MapLevel == UI.ScannerWindow.Scanner.Level)
        {
            UI.ScannerWindow.Scanner.SetObDrawn(false);
        }
    }

    // aowMapEvents.pas:375
    public void TheMapPlayerMagicChanged(sbyte player)
    {
        MagicPlayerChanged(UI.MagicWindow, player: PlayerId.FromOriginal(player));
        UI.SpellBook.PlayerChanged(PlayerId.FromOriginal(player));
        bool update = false;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (PlayerIdExtensions.ToOriginal(strategicMap.SeatedPlayer) == player)
        {
            update = true;
        }
        else
        {
            if (strategicMap.CombatMap is not null)
            {
                if (PlayerIdExtensions.ToOriginal(strategicMap.CombatMap.SeatedPlayer) == player)
                {
                    update = true;
                }
            }
        }

        if (update)
        {
            if (player == -1)
            {
                update = false;
            }
            else
            {
                if (strategicMap.Players.GetPlayers(player).PlayerType != PlayerType.Human)
                {
                    update = false;
                }
            }

            if (!update)
            {
                UI.TaskBar.WorldManaTotalLabel.Text = "";
                UI.TaskBar.WorldManaIncomeLabel.Text = "";
            }
            else
            {
                Player? playerLocal = strategicMap.Players.GetPlayers(player);
                UI.TaskBar.WorldManaTotalLabel.Text = playerLocal.MagicControl.Mana.ToString(CultureInfo.InvariantCulture);
                int netIncome = strategicMap.Players.GetPlayers(player).MagicControl.GetManaIncome() - UI.Engine.StrategicMap.Players.GetPlayers(player).MagicControl.GetManaUpkeep();
                if (netIncome >= 0)
                {
                    UI.TaskBar.WorldManaSignLabel.Text = "+";
                    UI.TaskBar.WorldManaSignLabel.TextColor = new Color(119, 255, 119);
                    UI.TaskBar.WorldManaIncomeLabel.TextColor = new Color(119, 255, 119);
                }
                else
                {
                    UI.TaskBar.WorldManaSignLabel.Text = "-";
                    UI.TaskBar.WorldManaSignLabel.TextColor = new Color(119, 0, 0);
                    UI.TaskBar.WorldManaIncomeLabel.TextColor = new Color(119, 0, 0);
                }

                UI.TaskBar.WorldManaIncomeLabel.Text = Math.Abs(netIncome).ToString(CultureInfo.InvariantCulture);
            }

            UI.TaskBar.CombatManaTotalLabel.Text = UI.TaskBar.WorldManaTotalLabel.Text;
            UI.TaskBar.CombatManaIncomeLabel.Text = UI.TaskBar.WorldManaIncomeLabel.Text;
            UI.TaskBar.CombatManaSignLabel.Text = UI.TaskBar.WorldManaSignLabel.Text;
            UI.TaskBar.CombatManaSignLabel.TextColor = UI.TaskBar.WorldManaSignLabel.TextColor;
            UI.TaskBar.CombatManaIncomeLabel.TextColor = UI.TaskBar.WorldManaIncomeLabel.TextColor;
        }
    }

    // aowMapEvents.pas:1021
    public void TheMapLogbookChanged(sbyte player)
    {
        if (player == PlayerIdExtensions.ToOriginal(UI.Engine.StrategicMap.SeatedPlayer))
        {
            UI.PlayerInfoWindow.UpdateEvents();
        }
    }

    // aowMapEvents.pas:1026
    public void TheMapPlayerTerminated(sbyte player)
    {
        UI.TaskBar.UpdatePlayerIndicator();
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap is not null)
        {
            if (strategicMap.ConnectionType == PlayerConnectionType.Network)
            {
                if (player == PlayerIdExtensions.ToOriginal(strategicMap.SeatedPlayer))
                {
                    /* TODO: Implement aowDPlayComp.DisConnect in the platform or editor service. */
                    throw new NotImplementedException();
                }
            }
        }
    }

    // aowMapEvents.pas:409
    public void TheMapSeatedPlayerChanged(sbyte player)
    {
        if (player == -1)
        {
            UI.General.HideWindows();
            UI.General.Manager.OverlayPriority = 0;
            UI.TaskBar.CurrentPlayerImage.Visible = false;
            UI.TaskBar.WorldClockDelay = 0;
            UI.TaskBar.WorldTurnButton.CurrentPlayer = 12;
            UI.TaskBar.WorldTurnButton.LastPlayer = UI.TaskBar.WorldTurnButton.CurrentPlayer;
            UI.TaskBar.WorldTurnButton.AnimationFrame = UI.TaskBar.WorldTurnButton.CurrentPlayer * 7;
        }
        else
        {
            UI.General.ShowWindows();
            TurnButton turnButton = UI.TaskBar.WorldTurnButton;
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            if (strategicMap.Status.Contains(HexSpriteMapStatuses.Activated) && !turnButton.Animating)
            {
                turnButton.CurrentPlayer = player > -1 ? strategicMap.Players.GetPlayers(player).PlayerRace : -2;

                if (turnButton.CurrentPlayer == -1)
                {
                    turnButton.CurrentPlayer = 12;
                }

                turnButton.LastPlayer = -1;
            }

            UI.TaskBar.CurrentPlayerImage.Visible = strategicMap.PlayMode == PlayMode.Turn;
            UI.PlayerInfoWindow.UpdatePlayer();
            if (UI.RealmWindow.Window.Visible)
            {
                UI.RealmWindow.UpdateOverview();
            }
        }

        TheMapGemsChanged(player);
        TheMapIncomeChanged(player);
        TheMapPlayerMagicChanged(player);
        UI.TaskBar.PlayerIndicatorFrame.IsDrawn = false;
        UI.PlayerInfoWindow.UpdateEvents();
    }

    // aowMapEvents.pas:440
    public void TheMapShowMessage(ref readonly ShowMessageInfo info)
    {
        UI.TaskBar.WorldMessageEdit.TextColor = info.Color;
        UI.TaskBar.WorldMessageEdit.Text = info.Text;
    }

    // aowMapEvents.pas:446
    public void TheMapStructureChanged(Structure structure)
    {
        UpdateStructureInfo(UI.InfoWindow, structure);
        if (structure is not null)
        {
            UI.CityScreen.CityChanged(structure);
            UI.ProductionScreen.PlaceChanged(structure);
        }

        if (UI.RealmWindow.Window.Visible && UI.RealmWindow.HeaderTabs.Selected < 3)
        {
            UI.RealmWindow.UpdateOverview();
        }
    }

    // aowMapEvents.pas:457
    public void TheMapStructureDeselected()
    {
        _ = (UI.General.Sign?.ChangeText(UI.Engine.StrategicMap.SeatedPlayer, text: UI.InfoWindow.SignTextMemo.Items));

        UI.General.Structure = null;
        UI.General.City = null;
        UI.General.ProductionPlace = null;
        UI.General.ProductionControl = null;
        UI.General.Sign = null;
        UI.InfoWindow.StructureNameLabel.Text = "";
        UI.InfoWindow.StructureLine.Visible = false;
        UI.InfoWindow.MainWindow.Visible = false;
        UI.TaskBar.StructureButton.Visible = false;
    }

    // aowMapEvents.pas:467
    public void TheMapStructureDestroyed(Structure structure)
    {
        if (structure is not null && structure == UI.General.Structure)
        {
            TheMapStructureDeselected();
        }

        if (UI.RealmWindow.Window.Visible)
        {
            if (UI.RealmWindow.HeaderTabs.Selected is 2 or 1)
            {
                UI.RealmWindow.UpdateOverview();
            }
        }
    }

    // aowMapEvents.pas:473
    public void TheMapStructureSelected(Structure structure)
    {
        UI.General.PreviousStructure = UI.General.Structure;
        UI.General.Structure = structure;
        UI.General.ProductionControl = null;
        ShowStructureInfo(UI.InfoWindow, structure);
    }

    // aowMapEvents.pas:481
    public void TheMapItemsDeselected() => HideItemSelection(UI.InfoWindow);

    // aowMapEvents.pas:484
    public void TheMapItemsSelected(ItemHexSprite items) => ShowItemSelection(UI.InfoWindow, items);

    // aowMapEvents.pas:487
    public void TheMapTargetSelectionChange(TargetSelectionControl control, TargetSelectionChange change) => ShowTargetSelection(UI.TargetSelectionDialog, control, change);

    // aowMapEvents.pas:490
    public void TheMapUnitChanged(Troop U)
    {
        if (U == UI.General.SelectedUnit)
        {
            if (UI.UnitWindow.MainWindow.Visible)
            {
                UI.UnitWindow.ShowUnit();
            }

            if (UI.UnitBanner.BannerMenu.Visible)
            {
                UI.UnitBanner.BannerPopupShow();
            }
        }

        UI.SpellBook.UnitChanged(U);
    }

    // aowMapEvents.pas:500. The caster view key selects the dialog in the catalog.
    public void OpenSpellDialog(SpellCaster caster)
    {
        if (SpellCasterScreens.TryGet(caster.InputView, out SpellCasterScreen? screen))
        {
            screen.Open(this, caster);
        }
    }

    // aowMapEvents.pas:507
    public void TheMapHexSpriteChanged(HexSprite hexSprite)
    {
        if (hexSprite is ItemHexSprite itemHexSprite)
        {
            UpdateItemSelection(UI.InfoWindow, items: itemHexSprite);
        }
    }

    // aowMapEvents.pas:512
    public void TheMapRelationsChanged() => RefreshRelations(UI.RelationWindow);

    // aowMapEvents.pas:515
    public void TheMapDiplomaticChange() => RefreshRelations(UI.RelationWindow);

    // aowMapEvents.pas:518
    public void TheMapStructureDoubleClick(Structure structure)
    {
        if (structure == UI.General.Structure && structure is not null)
        {
            if (StructureScreens.TryGet(structure.DoubleClick(UI.Engine.StrategicMap.SeatedPlayer), out Action<MapEvents, Structure>? open))
            {
                open(this, structure);
            }
        }
    }

    // aowMapEvents.pas:176. The offline transport has no connection to release.
    public void TheMapDeactivateHexSpriteMap()
    {
        try
        {
            UI.General.SaveLayout();
            UI.General.HideWindows();
            UI.MapWindow.MapViewer.HexSpriteMap = null;
            if (UI.SetupEvents.LobbyGame)
            {
                // A game from a lobby runs in the main window.
                _ = GameHost.MainForm!.CloseRequested();
            }
        }
        catch (Exception error)
        {
            HostLog.CaughtFailureAtSite(RtlHost.Logger, error: error, text: "Error during close");
            ShowMessage("Error during close");
        }
    }

    private static readonly string s_dayFormat = "Day %d";
    private static readonly string s_pickupText = "Pickup";

    internal static string UnlimitedText { get; } = "Unlimited";

    private static readonly string s_upkeepText = "Upkeep";

    private static void ShowStructureInfo(InfoWindow dialog, Structure structure)
    {
        InfoWindow.StructurePanels[structure.InfoPanel(dialog.UI.Engine.StrategicMap.SeatedPlayer)].Invoke(dialog, structure);
        if (!dialog.UI.TaskBar.StructureButton.Visible)
        {
            dialog.UI.InfoWindow.MainWindow.Visible = true;
        }
        dialog.UI.TaskBar.StructureButton.Visible = true;
    }

    private static void UpdateStructureInfo(InfoWindow dialog, Structure? structure)
    {
        if (!dialog.MainWindow.Visible)
        {
            return;
        }
        if (structure is null)
        {
            structure = dialog.UI.General.Structure;
            if (structure is not null && !structure.Selected)
            {
                structure = null;
            }
        }
        if (structure is not null && structure.Selected)
        {
            ShowStructureInfo(dialog, structure);
        }
    }

    private static void ShowItemSelection(InfoWindow dialog, ItemHexSprite items)
    {
        ResetStructureInfo(dialog);
        string text = dialog.UI.Engine.TranslateResourceString(GameText.ItemBagText);
        dialog.TitleLabel.Text = text;
        dialog.ItemBag = items;
        dialog.ItemPanel.Visible = true;
        dialog.MainWindow.Visible = true;
        dialog.StructureNameLabel.Text = "";
        LibraryImage? imageTop = dialog.UI.Graphics.MiscArt[35];
        dialog.StructureLine.ImageTop = imageTop;
        LibraryImage? imageMiddle = dialog.UI.Graphics.MiscArt[36];
        dialog.StructureLine.ImageMiddle = imageMiddle;
        LibraryImage? imageBottom = dialog.UI.Graphics.MiscArt[37];
        dialog.StructureLine.ImageBottom = imageBottom;
        ArmyHexSprite? armyHexSprite = items.Owner.GetArmyHexSprite();
        if (armyHexSprite is not null && armyHexSprite.Army.Player == dialog.UI.Engine.StrategicMap.SeatedPlayer)
        {
            dialog.ItemBagMemo.Visible = false;
            Hero? hero = armyHexSprite.Army.Hero(255, types: RosterTables.AllHeroTypes);
            dialog.MainButton.Visible = hero is not null;
            string text2 = dialog.UI.Engine.TranslateResourceString(s_pickupText);
            dialog.MainButton.Text = text2;
            dialog.ItemBagList.Visible = true;
            dialog.ItemBagList.Items.Clear();
            dialog.ItemBagScrollBar.Visible = true;
            int i = 0;
            // A bag on the map has its item list.
            for (int number = items.Items!.Count - 1; i <= number; i++)
            {
                _ = dialog.ItemBagList.Items.Add("");
            }
            dialog.ItemsInBagLabel.Visible = true;
        }
        else
        {
            dialog.ItemBagMemo.Visible = true;
            dialog.ItemBagList.Visible = false;
            dialog.ItemsInBagLabel.Visible = false;
            dialog.ItemBagScrollBar.Visible = false;
            dialog.MainButton.Visible = false;
        }
    }

    private static void UpdateItemSelection(InfoWindow dialog, ItemHexSprite items)
    {
        if (dialog.MainWindow.Visible && items == dialog.ItemBag)
        {
            ShowItemSelection(dialog, items: dialog.ItemBag);
        }
    }

    internal static void ResetStructureInfo(InfoWindow dialog)
    {
        dialog.StructureLine.Visible = true;
        dialog.StructureLine.Sized = false;
        dialog.MainWindow.Aligned = false;
        dialog.CityPanel.Visible = false;
        dialog.CityBorderPanel.Visible = false;
        dialog.ProductionPlacePanel.Visible = false;
        dialog.SignPanel.Visible = false;
        dialog.NotYoursPanel.Visible = false;
        dialog.SingleButtonPanel.Visible = false;
        dialog.MainButton.Visible = true;
        dialog.RazeButton.Visible = true;
        dialog.ExplorationSitePanel.Visible = false;
        dialog.AltarPanel.Visible = false;
        dialog.IncomePanel.Visible = false;
        dialog.ItemPanel.Visible = false;
        dialog.ConstructionPanel.Visible = false;
        dialog.ProductionOrb.Visible = false;
        dialog.ProductionOrbTimeImage.Visible = false;
        dialog.ProductionOrbTurnsLabel.Visible = false;
        dialog.RazePanel.Visible = false;
        dialog.MainButton.Visible = false;
        dialog.SingleButtonMemo.Items.Clear();
        dialog.PopulationRaceLabel.Visible = false;
        dialog.PopulationLabel.Visible = false;
        string text = dialog.UI.Engine.TranslateResourceString(GameText.StructureText);
        dialog.TitleLabel.Text = text;
    }

    private static void ShowTargetSelection(TargetSelectionDialog dialog, TargetSelectionControl control, TargetSelectionChange change)
    {
        switch (change)
        {
            case TargetSelectionChange.Activated:
                {
                    dialog.HeaderLabel.Text = control.Title;
                    dialog.MainButton.Text = control.CancelText;
                    dialog.DefaultMemo.Items.Assign((Persistent)(object)control.Text);
                    dialog.Window.Visible = true;
                    if (!control.TargetMode.Contains(TargetSelectionModes.ValidateDistance))
                    {
                        string text = dialog.UI.Engine.TranslateResourceString(UnlimitedText);
                        dialog.TargetLabel.Text = LowerCase(text);
                    }
                    else
                    {
                        dialog.TargetLabel.Text = control.Range.ToString(CultureInfo.InvariantCulture);
                    }
                    dialog.BorderLine.ImageTop = control.SourceImage;
                    dialog.BorderLine.ImageMiddle = control.ValidTargetImage;
                    dialog.BorderLine.ImageBottom = control.InvalidTargetImage;
                    dialog.UI.General.Manager.OverlayPriority = 49;
                    Window mapWindow = dialog.UI.MapWindow.MainWindow;
                    mapWindow.Modal = true;
                    mapWindow.Priority = 500;
                    dialog.UI.ScannerWindow.MainWindow.Priority = dialog.Window.Priority;
                    break;
                }
            case TargetSelectionChange.Deactivated:
                dialog.Window.Visible = false;
                dialog.UI.MapWindow.MainWindow.Priority = 0;
                dialog.UI.MapWindow.MainWindow.Modal = false;
                dialog.UI.ScannerWindow.MainWindow.Priority = 10;
                dialog.UI.General.Manager.OverlayPriority = 0;
                break;
            case TargetSelectionChange.None:
            case TargetSelectionChange.Selected:
            default:
                break;
        }
    }

    internal static void ShowUnitSpellCaster(CastUnitSpellDialog dialog, UnitSpellCaster caster)
    {
        _ = (dialog.CasterOrNull?.Release());
        _ = caster.AddRef();
        dialog.Caster = caster;
        Hero? hero = dialog.UI.Engine.StrategicMap.UnitControl.FindUnitInPlay<Hero>(dialog.Caster.CasterSourceId);
        if (hero is null)
        {
            dialog.Window.Visible = false;
            dialog.ClearCaster();
            return;
        }

        string name = hero.GetName();
        dialog.CasterNameLabel.Text = name;
        int castingPoints = hero.GetCastingPoints();
        string text = dialog.UI.Engine.TranslateResourceString(GameText.CastingPointsText);
        int castingPointsMax = hero.GetCastingPointsMax();
        dialog.CastingPointsLabel.Text = string.Concat(new string[5]
        {
            text,
            ": ",
            castingPoints.ToString(CultureInfo.InvariantCulture),
            "/",
            castingPointsMax.ToString(CultureInfo.InvariantCulture)
        });
        Spell? spell = dialog.UI.Engine.GamePack.SpellControl[dialog.Caster.CasterSpellId];
        dialog.SpellNameLabel.Text = spell.SpellName;
        int number = hero.CastingMana(spell);
        string text2 = dialog.UI.Engine.TranslateResourceString(GameText.CastingCostText);
        string text3 = dialog.UI.Engine.TranslateResourceString(GameText.ManaText);
        dialog.SpellManaLabel.Text = string.Concat(new string[5]
        {
            text2,
            ": ",
            number.ToString(CultureInfo.InvariantCulture),
            " ",
            text3
        });
        string text4 = dialog.UI.Engine.TranslateResourceString(s_upkeepText);
        string text5 = dialog.UI.Engine.TranslateResourceString(GameText.ManaText);
        dialog.SpellUpkeepLabel.Text = string.Concat(new string[5]
        {
            text4,
            ": ",
            spell.ManaUpkeep.ToString(CultureInfo.InvariantCulture),
            " ",
            text5
        });
        Player? players = dialog.UI.Engine.StrategicMap.Players.GetPlayers(hero.Player);
        string text6 = dialog.UI.Engine.TranslateResourceString(GameText.ManaText);
        dialog.CastingManaLabel.Text = $"{text6}: {players.MagicControl.Mana.ToString(CultureInfo.InvariantCulture)}";
        dialog.Unit1CheckBox.Checked = false;
        dialog.Unit2CheckBox.Checked = false;
        dialog.Unit3CheckBox.Checked = false;
        dialog.Unit4CheckBox.Checked = false;
        dialog.Unit5CheckBox.Checked = false;
        dialog.Unit6CheckBox.Checked = false;
        dialog.Unit7CheckBox.Checked = false;
        dialog.Unit8CheckBox.Checked = false;
        dialog.SelectionInfoLabel.Text = "";
        dialog.Window.HasSubject = () => dialog.CasterOrNull is null || dialog.Caster.Valid();
        dialog.Window.Visible = true;
    }

    private static void RefreshRelations(RelationWindow dialog)
    {
        if (!dialog.MainWindow.Visible)
        {
            return;
        }
        dialog.FillPlayers();
        dialog.RelationPanel.Aligned = false;
        dialog.MainWindow.IsDrawn = false;
        if (dialog.SelectedPlayer is not null)
        {
            dialog.HighlightPlayer(dialog.SelectedPlayer);
        }
        if (dialog.InfoPlayer is not null)
        {
            if (dialog.NewActionPanel.Visible)
            {
                dialog.ShowPlayerActions(dialog.InfoPlayer);
            }
            else
            {
                dialog.ShowPlayerInformation(dialog.InfoPlayer);
            }
        }
        else if (dialog.SelectedRace != -1)
        {
            dialog.HighlightRace(dialog.SelectedRace);
        }
        if (dialog.InfoRace != -1)
        {
            dialog.ShowRaceInformation(dialog.InfoRace.TruncateToByte());
        }
    }

    private static void HideItemSelection(InfoWindow window)
    {
        window.MainWindow.Visible = false;
        window.ItemBag = null;
    }

    private static void MagicPlayerChanged(MagicWindow window, PlayerId? player)
    {
        if (window.Window.Visible && player == window.UI.Engine.StrategicMap.SeatedPlayer)
        {
            MagicWindow.RefreshMagicWindow(window);
        }
    }

    private static void GlobalMagicChanged(MagicWindow window)
    {
        if (window.Window.Visible)
        {
            MagicWindow.RefreshGlobalMagic(window);
        }
    }
}

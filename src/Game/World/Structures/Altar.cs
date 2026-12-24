// Translated from Altar.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

using Aow.Rtl;

namespace Aow.Game.World.Structures;

// { ot=1 }
// Storm, Mode, RechargeDays
public partial class Altar(CustomNode? owner) : PlayerStructure(owner)
{

    // Altar.pas:59
    public new const int ClassId = 132_081;

    // The storm that runs in the event of the altar.
    private Storm? _runningStorm;
    // The storm whose hexes the target selection shows. The original keeps both in one field
    // (deviations.md section 181).
    private Storm? _previewStorm;

    public AltarMode Mode { get; set; }
    public int RechargeDays { get; private set; }

    // Altar.pas:226
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        RechargeDays = CountDomain.RequireLoaded(
            persister,
            field: "RechargeDays",
            value: persister.Byte("RechargeDays", value: RechargeDays.TruncateToByte()),
            minimum: CountDomain.AltarRechargeMinimum,
            maximum: CountDomain.AltarRechargeMaximum,
            objectName: "Altar");
        Mode = persister.Enum("Mode", value: Mode);
    }

    // Altar.pas:248
    public override void SetRazed(bool value)
    {
        if (value)
        {
            SetPlayer(null);
            Mode = AltarMode.Razed;
        }
        else
        {
            Mode = AltarMode.Idle;
        }

        ApplyStoredTerrainImage();
    }

    // Altar.pas:243
    public override bool GetRazed() => Mode == AltarMode.Razed;

    // Altar.pas:78
    // The game catches a failure of the event and goes on, so the storm ends first (deviations.md section 180).
    public override ExecuteResult ExecuteTokenEvent(StructureTokenEvent tokenEvent, TokenExecutor executor)
    {
        try
        {
            return RunTokenEvent(tokenEvent, executor);
        }
        catch
        {
            EndStorm(ref _runningStorm);
            throw;
        }
    }

    private static void EndStorm(ref Storm? field)
    {
        Storm? storm = field;
        field = null;
        storm?.Dispose();
    }

    private ExecuteResult RunTokenEvent(StructureTokenEvent tokenEvent, TokenExecutor executor)
    {
        ExecuteResult result = base.ExecuteTokenEvent(tokenEvent, executor);
        if (tokenEvent.Action == 0)
        {
            string reason = "";
            if (executor.ExecuteCount == 0 && CanTarget(ref reason))
            {
                _runningStorm = CreateStorm();
                StrategicMap strategicMap = GetEngine().StrategicMap;
                Player? player = strategicMap.Players.GetPlayers(Player);
                int targetMana = TargetMana();
                strategicMap.Players.GetPlayers(Player).MagicControl.SetMana(player.MagicControl.Mana - targetMana);
                RechargeDays = 0;
                // A choice that showed a lower price ends, so no click pays the new one (deviations.md section 181).
                if (_previewStorm is not null && TargetMana() != targetMana)
                {
                    _ = CancelTargeting();
                }

                _runningStorm.InitializeStorm(Player, (tokenEvent.Param & 0xFF).TruncateToSByte(), ((tokenEvent.Param >>> 8) & 0xFF).TruncateToSByte(), mapLevel: ((tokenEvent.Param >>> 16) & 0xFF).TruncateToSByte());
            }

            if (_runningStorm is not null)
            {
                if (!_runningStorm.UpdateStorm())
                {
                    _runningStorm.FinalizeStorm();
                    EndStorm(ref _runningStorm);
                    result = ExecuteResult.Done;
                    Update();
                }
                else
                {
                    return ExecuteResult.Retry;
                }
            }
            else
            {
                return ExecuteResult.DoneHalt;
            }
        }

        return result;
    }

    // Altar.pas:220
    public override void NewDay()
    {
        base.NewDay();
        if (GetRechargeDays() != RechargeDays)
        {
            RechargeDays = CountDomain.StepUpToCeiling(RechargeDays, ceiling: GetRechargeDays());
        }
    }

    // Altar.pas:70
    public override string GetCurrentActivityText()
    {
        if (GetRechargeDays() != RechargeDays)
        {
            string formatDaysLeftString = DurationText.FormatDaysLeftString(GetEngine(), days: GetRechargeDays() - RechargeDays);
            return $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_chargingText)} ({formatDaysLeftString})";
        }
        else
        {
            return AbilityRules.TranslateResourceString(GetEngine(), S: s_readyText);
        }
    }

    // Altar.pas:259
    public override bool ExecuteAI(PlayerId? player, int phase)
    {
        if (player == Player && (phase is 1 or 2))
        {
            Storm storm = CreateStorm();
            int hexLevel = HexLevel;
            int hexY = HexY;
            if (storm.GetBestTarget(player, HexX, hexY, mapLevel: hexLevel, range: 12, out MapCoordinate target, info: out StormDamageInfo damage))
            {
                int netDamage = damage.EnemyDamage - damage.FriendlyDamage;
                if (netDamage > TargetMana() * 0.75)
                {
                    StrategicMap requestMap = GetEngine().StrategicMap;
                    Player? budgetPlayer = requestMap.Players.GetPlayers(player);
                    int targetMana = TargetMana();
                    if (requestMap.Players.GetPlayers(player).AIBudget.RequestBudgetExpense(0, mana: targetMana, budget: budgetPlayer.AIBudget.DefaultBudget, usePool: true))
                    {
                        BattleFieldInfo.SetupBattleFieldInfo(out BattleFieldInfo friendly, player, relation: 0, requests: BattleFieldInfoRequests.None, damageTypes: AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                        friendly.EnemyRelations = DiplomaticRelations.None;
                        int hexLevel2 = HexLevel;
                        int hexY2 = HexY;
                        int hexX = HexX;
                        requestMap.RetrieveBattleFieldInfo(hexX, hexY2, hexLevel2, radius: 1, info: ref friendly);
                        BattleFieldInfo.SetupBattleFieldInfo(out BattleFieldInfo enemy, player, relation: 0, requests: BattleFieldInfoRequests.None, damageTypes: AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                        int hexLevel3 = HexLevel;
                        int hexY3 = HexY;
                        int hexX2 = HexX;
                        GetEngine().StrategicMap.RetrieveBattleFieldInfo(hexX2, hexY3, hexLevel3, radius: 8, info: ref enemy);
                        if (friendly.FriendlyStrength < enemy.Strength || netDamage > 100)
                        {
                            if (StormTargetSelected(target.X, target.Y, mapLevel: target.MapLevel))
                            {
                                StrategicMap expenseMap = GetEngine().StrategicMap;
                                Player? expensePlayer = expenseMap.Players.GetPlayers(player);
                                int targetMana2 = TargetMana();
                                _ = expenseMap.Players.GetPlayers(player).AIBudget.BudgetExpenseMade(0, mana: targetMana2, budget: expensePlayer.AIBudget.DefaultBudget, mode: AIBudgetManager.ExpenseMode.PoolThenBudget);
                            }
                        }
                    }
                }
            }

            storm.Dispose();
        }

        return false;
    }

    // Altar.pas:233
    public override void SetPlayer(PlayerId? player)
    {
        if (player != Player)
        {
            base.SetPlayer(player);
            if (player == Player && this == GetEngine().StrategicMap.TargetSelection.Source)
            {
                GetEngine().StrategicMap.TargetSelection.Deactivate();
            }
        }
    }

    // Altar.pas:65
    public override int DefaultAITargetPriority => (RechargeDays * 10) + 10;

    // Altar.pas:62
    // Every altar of the game overrides this. The plain altar has no storm, and its readers fail on
    // that as the original does.
    public virtual Storm CreateStorm() => null!;

    // Altar.pas:110
    public virtual bool StormTargetSelected(int x, int y, int mapLevel)
    {
        string reason = "";
        if (CanTarget(ref reason) && !GetEngine().StrategicMap.Players.GetPlayers(Player).GetBusy())
        {
            // The initialization below sets it.
            TokenControl? eventControl = null;
            StructureTokenEvent tokenEvent = RefCountedInitialization.Run(
                CreateTokenEvent,
                initialize: built =>
                {
                    SetupTokenEvent(built);
                    built.Param = x + (y << 8) + (mapLevel << 16);
                    built.Action = 0;
                    eventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(Player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => eventControl!.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Altar.pas:212
    public virtual int GetRechargeDays() => CountDomain.AltarRechargeMaximum;

    // Altar.pas:153
    public virtual bool CanTarget(ref string reason)
    {
        if (TargetMana() <= GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.Mana)
        {
            return true;
        }
        else
        {
            reason = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NotEnoughManaText);
        }

        return false;
    }

    // Altar.pas:164
    public virtual bool Target()
    {
        string reason = "";
        StrategicMap strategicMap = GetEngine().StrategicMap;
        TargetSelectionControl selection = strategicMap.TargetSelection;
        if (!GetRazed() && PlayerIdExtensions.ToOriginal(Player) >= 0 && TargetMana() <= strategicMap.Players.GetPlayers(Player).MagicControl.Mana && CanTarget(ref reason) && _previewStorm is null && _runningStorm is null)
        {
            selection.Initialize(this);
            selection.TargetMode |= TargetSelectionModes.ValidateDistance | TargetSelectionModes.ExternalFloater;
            selection.SourceLocation = new MapCoordinate(HexX, HexY, HexLevel);
            selection.Range = 12;
            selection.Changed += TargetSelection_Changed;
            _previewStorm = CreateStorm();
            _previewStorm.UpdateTargetSelection(GetEngine().StrategicMap.TargetSelection);
            string name = _previewStorm.Name();
            string format = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.SelectTargetLocationForOnMapFormat), args: [name]);
            selection.Text.Text = format;
            selection.Title = EditName();
            selection.CancelText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CancelText);
            selection.SourceImage = GetTopBorderImage();
            selection.ValidTargetImage = GetMiddleBorderImage();
            selection.InvalidTargetImage = GetBottomBorderImage();
            selection.Activate();
            Update();
        }
        else
        {
            // { Original reports success even when targeting cannot start. }
            return true;
        }

        return true;
    }

    // Altar.pas:202
    public virtual bool CancelTargeting()
    {
        if (Targeting)
        {
            GetEngine().StrategicMap.TargetSelection.Deactivate();
            return true;
        }
        else
        {
            return false;
        }
    }

    // Altar.pas:215
    public virtual int TargetMana() => (GetRechargeDays() - RechargeDays) * 50;

    // Altar.pas:128
    public void TargetSelection_Changed(object? sender, TargetSelectionChangedEventArgs e)
    {
        TargetSelectionControl selection = (TargetSelectionControl)sender!;
        switch (e.Change)
        {
            case TargetSelectionChange.Deactivated:
                EndStorm(ref _previewStorm);
                selection.Changed -= TargetSelection_Changed;
                Update();
                break;
            case TargetSelectionChange.Selected:
                // A refused target leaves the choice open, and the next click counts (deviations.md section 181).
                if (StormTargetSelected(selection.Target.X, selection.Target.Y, mapLevel: selection.Target.MapLevel))
                {
                    selection.Deactivate();
                }

                break;
            case TargetSelectionChange.None:
            case TargetSelectionChange.Activated:
            default:
                break;
        }
    }

    // Altar.pas:196
    public bool Targeting => GetEngine().StrategicMap.TargetSelection.Status.Contains(TargetSelectionStatuses.Activated) && this == GetEngine().StrategicMap.TargetSelection.Source;

    private static readonly string s_chargingText = "Charging";
    private static readonly string s_readyText = "Ready";

}

public enum AltarMode : byte
{
    Idle = 0, Razed = 1, Rebuilding = 2
}

// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;

using Aow.Game.Combat;
using Aow.Game.Commands;

using Aow.Game.Magic.Abilities;

using Aow.Game.Net;

using Aow.Game.Session;

using Aow.Game.Units;

using Aow.Game.World.Map;

using Aow.Rtl;
using Aow.Rtl.Host;

using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.World.Structures;

// change event, update count, queue, loop queue, unit productions, status, settings
public partial class ProductionControl : EngineObject
{

    // Structur.PAS:191
    public ProductionControl(CustomNode? owner) : base(owner)
    {
        Settings = new ProductionSettings(null) { Holder = CreationHolder() };
        UnitProductions = new UnitProductionList(null) { Holder = CreationHolder() };
        Queue = new ProductionQueue(null)
        {
            Holder = CreationHolder(),
            ProductionControl = this
        };
        Status = ProductionControlStatus.Idle;
        Clear();
    }

    private event EventHandler? Changed;

    public int UpdateCount { get; private set; }
    public ProductionQueue Queue { get; }

    public bool LoopQueue { get; private set; }

    public UnitProductionList UnitProductions { get; }

    public ProductionControlStatus Status { get; set; }

    public ProductionSettings Settings { get; }

    // Structur.PAS:202
    public override void Dispose()
    {
        Settings.Dispose();
        UnitProductions.Dispose();
        Queue.Dispose();
        base.Dispose();
    }

    // Structur.PAS:783
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Queue", objectValue: Queue);
        persister.Object("UnitProductions", objectValue: UnitProductions);
        persister.Object("Settings", objectValue: Settings);
        Status = persister.Enum("Status", value: Status);
        LoopQueue = persister.Boolean("LoopQueue", value: LoopQueue);
    }

    // Structur.PAS:261
    public virtual int CancelProductionReturnGold()
    {
        return Status == ProductionControlStatus.Producing
            ? Settings.TurnsTotal != 0 ? Round((double)(Settings.TurnsLeft * Settings.Gold) / Settings.TurnsTotal) : 0
            : 0;
    }

    // Structur.PAS:270
    public virtual int CancelProductionReturnMana()
    {
        return Status == ProductionControlStatus.Producing
            ? Settings.TurnsTotal != 0 ? Round((double)(Settings.TurnsLeft * Settings.Mana) / Settings.TurnsTotal) : 0
            : 0;
    }

    // Structur.PAS:295
    public virtual void ExecuteCancelProduction()
    {
        if (Status == ProductionControlStatus.Producing)
        {
            Queue.GetItem(0).Order.Cancel(this);
            if (Settings.GroupId != 0)
            {
                UnregisterGroupProduction();
            }

            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
            if (playerNumber > -1)
            {
                Player? player = GetEngine().StrategicMap.Players.GetPlayers(playerNumber);
                int cancelProductionReturnGold = CancelProductionReturnGold();
                GetEngine().StrategicMap.Players.GetPlayers(playerNumber).SetGems(player.Gems + cancelProductionReturnGold);
                Player? playerForMana = GetEngine().StrategicMap.Players.GetPlayers(playerNumber);
                int cancelProductionReturnMana = CancelProductionReturnMana();
                GetEngine().StrategicMap.Players.GetPlayers(playerNumber).MagicControl.SetMana(playerForMana.MagicControl.Mana + cancelProductionReturnMana);
            }

            Settings.Clear();
            Status = ProductionControlStatus.Waiting;
            Update();
        }
    }

    // Structur.PAS:483
    public virtual bool ExecuteAIProduction(int index, int groupId)
    {
        ExecuteDeleteProductions();
        ProductionItem item = new(null)
        {
            Holder = CreationHolder(),
            Order = new ProduceUnit(index, groupId)
        };
        ExecuteAddProduction(item);
        item.Dispose();
        return true;
    }

    // Structur.PAS:497
    public virtual bool ExecuteAIResearch(int index)
    {
        if (!UnitProductions.GetItem(index).Researched)
        {
            ExecuteDeleteProductions();
            ProductionItem item = new(null)
            {
                Holder = CreationHolder(),
                Order = new ResearchSpell(index)
            };
            ExecuteAddProduction(item);
            item.Dispose();
            return true;
        }
        else
        {
            return true;
        }
    }

    // Structur.PAS:392
    public virtual bool ExecuteProduction(ProductionItem item)
    {
        string reason = "";
        if (CanExecuteProduction(item, ref reason))
        {
            using (BeginUpdate())
            {
                ExecuteCancelProduction();
                Status = ProductionControlStatus.Waiting;
                item.Order.Execute(this);
            }
            item.Order.Executed(this);
            return true;
        }
        else
        {
            Status = ProductionControlStatus.Waiting;
            return false;
        }
    }

    // Structur.PAS:450
    public virtual void ExecuteAddProduction(ProductionItem item)
    {
        using HeldLock update = BeginUpdate();
        ProductionItem newItem = item.Copy<ProductionItem>(GetEngine());
        newItem.SetOwner(Queue);
        if (Queue.Count == 1)
        {
            _ = ExecuteProduction(newItem);
        }
    }

    // Structur.PAS:461
    public virtual void ExecuteDeleteProduction(int index)
    {
        using HeldLock update = BeginUpdate();
        if (index == 0)
        {
            ExecuteCancelProduction();
            Queue.GetItemOrNull(index)?.Dispose();
            if (Queue.Count != 0)
            {
                _ = ExecuteProduction(Queue.GetItem(0));
            }
            else
            {
                Status = ProductionControlStatus.Idle;
            }
        }
        else
        {
            Queue.GetItemOrNull(index)?.Dispose();
        }
    }

    // Structur.PAS:475
    public virtual void ExecuteDeleteProductions()
    {
        using HeldLock update = BeginUpdate();
        ExecuteCancelProduction();
        Queue.Clear();
    }

    // Structur.PAS:514
    public virtual ExecuteResult ExecuteProductionTokenEvent(ProductionTokenEvent tokenEvent)
    {
        switch (tokenEvent.Command)
        {
            case 0:
                using (BeginUpdate())
                {
                    if (!tokenEvent.Queue)
                    {
                        ExecuteDeleteProductions();
                    }

                    // This command carries the item to add.
                    ExecuteAddProduction(tokenEvent.Item!);
                }

                break;
            case 1:
                ExecuteDeleteProduction(tokenEvent.Index);
                return ExecuteResult.Done;
            case 2:
                ExecuteDeleteProductions();
                return ExecuteResult.Done;
            case 3:
                if (Queue.Count != 0 && Status == ProductionControlStatus.Waiting)
                {
                    _ = ExecuteProduction(Queue.GetItem(0));
                }

                return ExecuteResult.Done;
            case 4:
                LoopQueue = tokenEvent.Index == 1;
                Update();
                return ExecuteResult.Done;
            default:
                return ExecuteResult.Done;
        }

        return ExecuteResult.Done;
    }

    // Structur.PAS:551
    public virtual ProductionTokenEvent CreateProductionTokenEvent()
    {
        return RefCountedInitialization.Run(
            () => new ProductionTokenEvent(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
                _ = built.Location.X;
                _ = built.Location.Y;
                _ = built.Location.MapLevel;
                MapCoordinate location = Location;
                int x = location.X;
                int y = location.Y;
                int mapLevel = location.MapLevel;
                built.Location = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
                built.Player = GetPlayer();
            });
    }

    // Structur.PAS:776
    public virtual MapCoordinate Location => MapCoordinate.None;

    // intf_P1_02.inc:133
    public virtual PlayerId? GetPlayer() => throw AbstractErrorException.Create("Abstract Error");

    // Structur.PAS:279
    public virtual int QueueSizeMax => 5;

    // Structur.PAS:282
    public virtual bool GetQueueLocked()
    {
        int index = Queue.Count;
        bool result = index >= QueueSizeMax;
        while (!result && index != 0)
        {
            index -= 1;
            result = LockQueueProduction(Queue.GetItem(index));
        }

        return result;
    }

    // Structur.PAS:837
    public virtual bool LoopableProduction(ProductionItem item) => item.Order.Loopable(this);

    // Structur.PAS:834
    public virtual bool LockQueueProduction(ProductionItem item) => item.Order.LocksQueue(this);

    // Structur.PAS:561
    public virtual bool UnitProduced() => false;

    // Structur.PAS:636
    public virtual void UnitResearched() => UnitProductions.GetItem(Settings.UnitProductionIndex).Researched = true;

    // Structur.PAS:219
    public virtual void Update()
    {
        if (UpdateCount == 0)
        {
            Changed?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // Structur.PAS:564
    public virtual Unit? CreateUnitProduction(int index)
    {
        if (UnitProductions.GetItemOrNull(index) is not null)
        {
            Unit unit = new(null) { Holder = CreationHolder() };
            UnitProduction? unitProduction = UnitProductions.GetItem(index);
            unit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(unitProduction.UnitIndex));
            return unit;
        }
        else
        {
            return null;
        }
    }

    // Structur.PAS:225
    public virtual void Activate() => RegisterGroupProduction();

    // Structur.PAS:228
    public virtual void Deactivate() => UnregisterGroupProduction();

    // Structur.PAS:804
    public virtual void NewTurn(PlayerId player)
    {
        if (Status == ProductionControlStatus.Waiting && player == GetPlayer())
        {
            if (Queue.Count != 0)
            {
                _ = ExecuteProduction(Queue.GetItem(0));
            }
            else
            {
                Status = ProductionControlStatus.Idle;
            }
        }
        else
        {
            if (Status == ProductionControlStatus.Producing && player == Settings.Player)
            {
                if (Settings.TurnsLeft > 0)
                {
                    Settings.TurnsLeft = CountDomain.StepDownSigned(Settings.TurnsLeft);
                }

                if (Settings.TurnsLeft == 0)
                {
                    Queue.GetItem(0).Order.Complete(this, player);
                }
            }
        }

        // City.pas:496, PrdPlace.pas:231
        if (Status == ProductionControlStatus.Producing && player == Settings.Player && Settings.TurnsLeft == 0)
        {
            Queue.GetItem(0).Order.Completed(this);
        }
    }

    // Structur.PAS:347
    public virtual void PlayerChanged()
    {
        for (int i = Queue.Count - 1; i >= 1; i--)
        {
            Queue.GetItemOrNull(i)?.Dispose();
        }

        UnregisterGroupProduction();
        LoopQueue = false;
        if (Queue.Count != 0 && Status != ProductionControlStatus.Producing)
        {
            Queue.GetItemOrNull(0)?.Dispose();
            Status = ProductionControlStatus.Idle;
        }
    }

    // Structur.PAS:361
    public virtual bool CanExecuteProduction(ProductionItem item, ref string reason) => item.Order.CanExecute(this, ref reason);

    // Structur.PAS:710
    public virtual bool DeleteProduction(int index)
    {
        bool canDelete = index >= 0 && index < Queue.Count;
        if (canDelete)
        {
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
            canDelete = !GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GetBusy();
        }
        if (canDelete)
        {
            ProductionTokenEvent tokenEvent = CreateProductionTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Command = 1;
                tokenEvent.Index = index;
                sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(playerNumber)).AddEvent(tokenEvent);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    // Structur.PAS:726
    public virtual bool DeleteProductions()
    {
        bool canDelete = Queue.Count != 0;
        if (canDelete)
        {
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
            canDelete = !GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GetBusy();
        }
        if (canDelete)
        {
            ProductionTokenEvent tokenEvent = CreateProductionTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Command = 2;
                sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(playerNumber)).AddEvent(tokenEvent);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    // Structur.PAS:840
    public virtual string GetProductionName(ProductionItem item) => item.Order.Name(this);

    // Structur.PAS:865
    public virtual string GetProductionNameProgressive(ProductionItem item) => item.Order.NameProgressive(this);

    // Structur.PAS:577
    public virtual int UnitProductionGold(int index)
    {
        int unitIndex = UnitProductions.GetItem(index).UnitIndex;
        return GetEngine().GamePack.UnitResources.GetUnitResource(unitIndex).ObtainValue;
    }

    // Structur.PAS:590
    public virtual int UnitProductionMana(int index) => 0;

    // Structur.PAS:585
    public virtual int UnitProductionGoldUpkeep(int index)
    {
        UnitProduction? unitProduction = UnitProductions.GetItem(index);
        return (GetEngine().GamePack.UnitResources.GetUnitResource(unitProduction.UnitIndex).Level + 1) * 2;
    }

    // Structur.PAS:593
    public virtual int UnitProductionManaUpkeep(int index) => 0;

    // Structur.PAS:596
    public virtual int UnitProductionTime(int index)
    {
        int unitIndex = UnitProductions.GetItem(index).UnitIndex;
        return GetEngine().GamePack.UnitResources.GetUnitResource(unitIndex).Level;
    }

    // Structur.PAS:604
    public virtual (bool Allowed, string Reason) CanProduceUnit(int index, bool queue) => (true, "");

    // Structur.PAS:607
    public virtual bool ProduceUnit(int index, int groupId, bool queue)
    {
        bool canProduce = CanProduceUnit(index, queue).Allowed;
        if (canProduce)
        {
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
            canProduce = !GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GetBusy();
        }
        if (canProduce)
        {
            ProductionTokenEvent tokenEvent = CreateProductionTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Command = 0;
                tokenEvent.Queue = queue;
                tokenEvent.Item = new ProductionItem(null)
                {
                    Holder = CreationHolder(),             // { explicit item receiver }
                    Order = new ProduceUnit(index, groupId)
                };

                sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(playerNumber)).AddEvent(tokenEvent);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    // Structur.PAS:631
    public virtual bool ProduceUnit(int index, bool queue) => ProduceUnit(index, groupId: 0, queue);

    // Structur.PAS:641
    public virtual int UnitResearchGold(int index)
    {
        int unitIndex = UnitProductions.GetItem(index).UnitIndex;
        return GetEngine().GamePack.UnitResources.GetUnitResource(unitIndex).ObtainValue;
    }

    // Structur.PAS:649
    public virtual int UnitResearchMana(int index) => 0;

    // Structur.PAS:652
    public virtual int UnitResearchTime(int index)
    {
        int unitIndex = UnitProductions.GetItem(index).UnitIndex;
        return GetEngine().GamePack.UnitResources.GetUnitResource(unitIndex).Level;
    }

    // Structur.PAS:660
    public virtual bool CanResearchUnit(int index, bool queue, ref string reason)
    {
        if (!queue || Queue.IndexOf(new ResearchSpell(index)) == -1)
        {
            return true;
        }
        else
        {
            reason = AbilityRules.TranslateResourceString(GetEngine(), S: s_actionAlreadyQueuedText);
        }

        return false;
    }

    // Structur.PAS:670
    public virtual bool ResearchUnit(int index, bool queue)
    {
        string reason = "";
        bool canResearch = CanResearchUnit(index, queue, ref reason);
        if (canResearch)
        {
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
            canResearch = !GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GetBusy();
        }
        if (canResearch)
        {
            ProductionTokenEvent tokenEvent = CreateProductionTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Command = 0;
                tokenEvent.Queue = queue;
                tokenEvent.Item = new ProductionItem(null)
                {
                    Holder = CreationHolder(),             // { explicit item receiver }
                    Order = new ResearchSpell(index)
                };

                sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(playerNumber)).AddEvent(tokenEvent);
            });
            // { Original returns False after successfully queueing research. }
            return false;
        }
        else
        {
            return true;
        }
    }

    // Structur.PAS:210
    public HeldLock BeginUpdate()
    {
        UpdateCount += 1;
        return new HeldLock("production update", release: EndUpdate);
    }

    // Structur.PAS:213
    private void EndUpdate()
    {
        UpdateCount -= 1;
        if (UpdateCount == 0)
        {
            Update();
        }
    }

    // Structur.PAS:316
    public void RegisterGroupProduction()
    {
        if (Status == ProductionControlStatus.Producing && Settings.GroupId != 0)
        {
            AIGroup? group = GetEngine().StrategicMap.AIGroupManager.Groups.FindId(Settings.GroupId);
            // Only a unit in production carries a group id.
            group?.Productions.Add(this, troop: Settings.Unit!);
        }
    }

    // Structur.PAS:327
    public void UnregisterGroupProduction()
    {
        if (Status == ProductionControlStatus.Producing && Settings.GroupId != 0)
        {
            AIGroup? group = GetEngine().StrategicMap.AIGroupManager.Groups.FindId(Settings.GroupId);
            // Only a unit in production carries a group id.
            group?.Productions.DeleteUnit(Settings.Unit!);

            Settings.GroupId = 0;
        }
    }

    // Structur.PAS:339
    public void GroupProductionProduced(Troop troop, int groupId)
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
        AIGroup? group = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).AIGroups.FindId(groupId);
        group?.UnitProduced(this, troop);
    }

    // Structur.PAS:693
    public bool Produce(ProductionItem item, bool queue)
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
        if (!GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GetBusy())
        {
            ProductionTokenEvent tokenEvent = CreateProductionTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Command = 0;
                tokenEvent.Queue = queue;
                tokenEvent.Item = item.Copy<ProductionItem>(GetEngine());
                sbyte playerNumberForEvent = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(playerNumberForEvent)).AddEvent(tokenEvent);
            });
            // { Original returns False after successfully queueing production. }
            return false;
        }
        else
        {
            return true;
        }
    }

    // Structur.PAS:741
    public bool RetryProductionExecution(ref string reason)
    {
        bool canRetry = Queue.Count != 0 && Status == ProductionControlStatus.Waiting;
        if (canRetry)
        {
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
            canRetry = !GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GetBusy();
        }
        if (canRetry)
        {
            if (CanExecuteProduction(Queue.GetItem(0), ref reason))
            {
                ProductionTokenEvent tokenEvent = CreateProductionTokenEvent();
                RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
                {
                    tokenEvent.Command = 3;
                    sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                    GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(playerNumber)).AddEvent(tokenEvent);
                });
                return true;
            }
            else
            {
                return false;
            }
        }
        else
        {
            return false;
        }
    }

    // Structur.PAS:760
    public bool SetLoopQueueTo(bool isLooped)
    {
        bool canChange = isLooped != LoopQueue;
        if (canChange)
        {
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
            canChange = !GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GetBusy();
        }
        if (canChange)
        {
            ProductionTokenEvent tokenEvent = CreateProductionTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Command = 4;
                tokenEvent.Index = isLooped ? 1 : 0;

                sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerId.FromOriginal(playerNumber)).AddEvent(tokenEvent);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    // Structur.PAS:793
    public void ProductionDone()
    {
        using HeldLock update = BeginUpdate();
        if (LoopQueue && LoopableProduction(Queue.GetItem(0)))
        {
            int count = Queue.Count;
            Queue.MoveChild(0, target: count - 1);
        }
        else
        {
            Queue.GetItemOrNull(0)?.Dispose();
        }

        if (Queue.Count != 0)
        {
            bool started = ExecuteProduction(Queue.GetItem(0));
            if (!started && !GateSwitches.EmulateOriginalBugs)
            {
                Settings.Clear();
            }
        }
        else
        {
            if (!GateSwitches.EmulateOriginalBugs)
            {
                Settings.Clear();
            }

            Status = ProductionControlStatus.Idle;
        }
    }

    private readonly record struct ResearchProduction(int ProductionIndex, int Priority);

    // Structur.PAS:890
    public int FindOptimalResearchProduction(CombatPredictor? predictor, int gold)
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
        Player? player = GetEngine().StrategicMap.Players.GetPlayers(playerNumber);
        Unit unit = new(null)
        {
            Holder = CreationHolder()
        };
        List<ResearchProduction> productions = [];
        for (int i = UnitProductions.Count - 1; i >= 0; i--)
        {
            if (!UnitProductions.GetItem(i).Researched)
            {
                bool isIncluded = UnitResearchGold(i) <= gold;
                int priority;
                if (predictor is not null)
                {
                    UnitProduction? unitProduction = UnitProductions.GetItem(i);
                    unit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(unitProduction.UnitIndex));
                    priority = predictor.Usefullness(unit);
                    // { Original replaces the affordability check here. }
                    isIncluded = (priority & 0b1000_0000_0000_0000_0000_0000) != 0;
                }
                else
                {
                    priority = RosterTables.GetUnitIndexAIPriority(UnitProductions.GetItem(i).UnitIndex, player: player.PlayerIndex, relation: 0, engine: GetEngine());
                }

                if (isIncluded)
                {
                    productions.Add(new ResearchProduction(i, Priority: priority));
                }
            }
        }

        int result;
        if (productions.Count != 0)
        {
            productions.SortDelphiDescending(key: production => production.Priority);
            result = 0;
            int minimum = Round(productions[0].Priority * 0.8);
            while (result + 1 < productions.Count && productions[result + 1].Priority >= minimum)
            {
                result += 1;
            }

            result = GetEngine().StrategicMap.Random(2) == 1 ? 0 : GetEngine().StrategicMap.Random(result + 1);

            result = productions[result].ProductionIndex;
        }
        else
        {
            result = -1;
        }
        unit.Dispose();
        return result;
    }

    private static readonly string s_actionAlreadyQueuedText = "Action already queued";
}

public enum ProductionControlStatus : byte
{
    Idle = 0, Waiting = 1, Producing = 2
}

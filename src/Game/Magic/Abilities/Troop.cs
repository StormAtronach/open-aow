// Translated from AoWE.pas.
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.ExceptionServices;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiRounding;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.Magic.Abilities;

// FRefCount. FUnitID. FGroupID. FGroup: TAIGroup. FUnitStatus
public partial class Troop : AbilityOwner, IOwned<TroopOwner>, IOwnedSink<TroopOwner>, IMasteryWatcher
{
    [SuppressMessage("Style", "IDE0290", Justification = "Hero.cs:746 and Hero.cs:759 read UnitId from CanActivate and Activate while an owner AddChild runs during the base constructor. Delphi sees 0, and FindId looks up that id. The constructor then stores -1.")]
    public Troop(CustomNode? owner) : base(owner)
    {
        GroupId = 0;
        UnitId = -1;
    }

    // A troop stands in an army or a unit list, or a hero stands in a hero list or a hero library
    // while no army holds it. TroopOwner reads that owner without a cast.
    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is Army or UnitList or UnitUserList or IHeroHolder;

    TroopOwner IOwned<TroopOwner>.Owner => TroopOwner.Of(Owner);

    void IOwnedSink<TroopOwner>.SetOwner(TroopOwner owner) => SetOwner(owner.Node);

    // AddRef and Release do not decide the end of a troop. A counted troop ends at RetireForLeavePlay
    // or at an explicit Dispose. A temporary ends at DiscardScope, at production detach, or with its
    // predictor slot. AddRef and Release return 1. They do not return -1. ReferenceNode.AddChild
    // throws when AddRef returns -1.
    // A marked troop was never activated or placed. A mark is one-way.
    // Whoever discards a scope troop goes last. A borrower lets go while the troop is still alive.
    private enum TroopUse : byte
    {
        Counted = 0,
        Scope = 1,
        Production = 2,
        Predictor = 3,
        Retired = 4,
    }

    // Active synchronous operation guards and temporary list pins defer disposal of a retired troop
    // until the outermost frame and every temporary event list release it.
    private int _operationPins;

    // Holder pins only. An operation frame shares _operationPins and stays out of this count, so a
    // leave-play catch can see a list or battle hold while that frame is still open.
    private int _holderPins;

    // A transfer raises this so a battle unit letting go does not retire the troop it is handing on.
    private int _suspendLeavePlay;

    // Per-thread so only the thread currently running Dispose bypasses ThrowIfDisposed for its own
    // re-entrant SetOwner(null) and Deactivate teardown.
    [ThreadStatic]
    private static Troop? s_disposingTroop;

    // Per-thread monotonic pin counter because ref struct OperationPin stays on the acquiring thread,
    // keeping double-dispose, copy, and ABA safety lock-free and free of identity hashes.
    [ThreadStatic]
    private static long s_nextOperationPinId;

    // Per-thread active pin set (peak depth 3 on large maps) owned by the acquiring thread with no locking.
    [ThreadStatic]
    private static List<long>? s_activeOperationPins;

    private TroopUse _use;
    private bool _productionHolds;
    private bool _predictorHolds;

    // A temporary sets this at the start of Dispose, before teardown. A counted troop sets it at the end of Dispose, after the re-entry from SetOwner.
    // The planned Persistent.IsDisposed replaces this member and keeps that timing.
    internal bool IsDisposed { get; private set; }

    internal bool IsScopeTemporary => _use == TroopUse.Scope;

    internal bool IsProductionPrototype => _use == TroopUse.Production;

    internal bool IsPredictorOwned => _use == TroopUse.Predictor;

    internal bool IsRetired => _use == TroopUse.Retired;

    internal bool CanRetire => !IsScopeTemporary && !IsProductionPrototype && !IsPredictorOwned && this is not Hero { Registered: true };

    private bool SkipsHolderCount => _use != TroopUse.Counted;

    /// <summary>
    /// Whether the troop is over for the player: disposed, retired, or a dead hero that the game still lists.
    /// A copy that an event log holds is not listed, and it can be shown.
    /// </summary>
    internal bool HasLeftGame => IsDisposed || IsRetired || (UnitStatus.Contains(UnitStatuses.Registered) && UnitStatus.Contains(UnitStatuses.Killed));

    // Guards operational entry points after disposal while allowing this troop's own Dispose
    // teardown to run SetOwner(null) and Deactivate.
    protected void ThrowIfDisposed()
        => ObjectDisposedException.ThrowIf(IsDisposed && !ReferenceEquals(this, s_disposingTroop), instance: this);

    // Guards re-entry and resurrection paths while pins defer disposal of a retired troop.
    protected void ThrowIfRetired()
    {
        if (IsRetired)
        {
            throw new InvalidOperationException("A retired troop cannot re-enter play.");
        }
    }

    // Zero-allocation, idempotent, copy-safe stack handle for operations that span a troop removal site.
    internal ref struct OperationPin : IDisposable
    {
        // Mutable so Dispose clears this variable's reference immediately after releasing the pin.
        private Troop? _troop;

        // Mutable so Dispose marks this variable consumed while copied handles stay guarded by TryConsumeOperationPin.
        private long _id;

        internal OperationPin(Troop troop, long id)
        {
            _troop = troop;
            _id = id;
        }

        internal readonly bool IsDisposed => _id == 0 || !IsOperationPinActive(_id);

        public void Dispose()
        {
            long id = _id;
            Troop? troop = _troop;
            if (id == 0 || troop is null)
            {
                return;
            }

            _id = 0;
            _troop = null;
            if (TryConsumeOperationPin(id))
            {
                troop.ReleaseOperationPin();
            }
        }

        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public override readonly bool Equals(object? obj)
            => throw new NotSupportedException("OperationPin does not support value equality or identity hashing (issue 417).");

        public override readonly int GetHashCode()
            => throw new NotSupportedException("OperationPin does not support identity hashing on the game thread (issue 417).");
    }

    // A transfer holds this across SetUnit so the troop stays in play. PossessCombatAction and
    // ExplorationSite.CombatExecuted are the holders. A ref struct keeps it off a hash collection (issue 417).
    internal ref struct LeavePlaySuspension : IDisposable
    {
        private Troop? _troop;

        internal LeavePlaySuspension(Troop troop)
        {
            troop._suspendLeavePlay += 1;
            _troop = troop;
        }

        public void Dispose()
        {
            Troop? troop = _troop;
            if (troop is null)
            {
                return;
            }

            _troop = null;
            if (troop._suspendLeavePlay > 0)
            {
                troop._suspendLeavePlay -= 1;
            }
        }

        public override readonly bool Equals(object? obj)
            => throw new NotSupportedException("LeavePlaySuspension does not support value equality or identity hashing (issue 417).");

        public override readonly int GetHashCode()
            => throw new NotSupportedException("LeavePlaySuspension does not support identity hashing on the game thread (issue 417).");
    }

    private static long AllocateOperationPinId()
    {
        long id = ++s_nextOperationPinId;
        if (id == 0)
        {
            id = ++s_nextOperationPinId;
        }

        List<long> active = s_activeOperationPins ??= [];
        active.Add(id);
        return id;
    }

    private static bool IsOperationPinActive(long id)
    {
        List<long>? active = s_activeOperationPins;
        if (active is null)
        {
            return false;
        }

        for (int i = active.Count - 1; i >= 0; i--)
        {
            if (active[i] == id)
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryConsumeOperationPin(long id)
    {
        List<long>? active = s_activeOperationPins;
        if (active is null)
        {
            return false;
        }

        for (int i = active.Count - 1; i >= 0; i--)
        {
            if (active[i] == id)
            {
                int last = active.Count - 1;
                if (i != last)
                {
                    active[i] = active[last];
                }

                active.RemoveAt(last);
                return true;
            }
        }

        return false;
    }

    internal OperationPin PinOperation()
    {
        ThrowIfDisposed();
        long id = AllocateOperationPinId();
        _operationPins += 1;
        return new OperationPin(this, id: id);
    }

    private void ReleaseOperationPin()
    {
        if (_operationPins <= 0)
        {
            throw new InvalidOperationException("Troop operation pins underflowed.");
        }

        _operationPins -= 1;
        if (_operationPins == 0 && _use == TroopUse.Retired && !IsDisposed)
        {
            Dispose();
        }
    }

    internal bool AddHolderPin()
    {
        if (_use is TroopUse.Counted or TroopUse.Retired)
        {
            ThrowIfDisposed();
            _operationPins += 1;
            _holderPins += 1;
            return true;
        }

        return false;
    }

    internal bool ReleaseHolderPin()
    {
        if (_use is not (TroopUse.Counted or TroopUse.Retired))
        {
            return false;
        }

        if (_operationPins <= 0 || _holderPins <= 0)
        {
            throw new InvalidOperationException("Troop holder pins underflowed.");
        }

        _operationPins -= 1;
        _holderPins -= 1;
        if (_operationPins == 0 && _use == TroopUse.Retired && !IsDisposed)
        {
            Dispose();
            return true;
        }

        return false;
    }

    // Clears one leftover holder pin during cleanup of a troop disposed outside its holder.
    internal void DropDisposedHolderPin()
    {
        if (_operationPins > 0)
        {
            _operationPins -= 1;
        }

        if (_holderPins > 0)
        {
            _holderPins -= 1;
        }
    }

    // True while a battle unit or another holder still pins this troop.
    internal bool HasHolderPin => _holderPins > 0;

    // The battle units whose Troop points at this troop. CombatUnit.SetUnit raises it through
    // AddBattlePin and lowers it through ReleaseBattlePin.
    private int _battlePins;

    // True while some CombatUnit.Troop points at this troop.
    internal bool IsHeldByBattle => _battlePins > 0;

    // Takes a battle unit's pin: the battle count, plus a holder pin for a counted or retired troop,
    // so a retirement while the battle unit holds the troop waits for the unit to let go.
    // Returns whether the holder pin was taken.
    internal bool AddBattlePin()
    {
        ThrowIfDisposed();
        bool holdsPin = AddHolderPin();
        _battlePins += 1;
        return holdsPin;
    }

    // Gives back a battle unit's pin. The holder pin goes back first, so an underflow of the
    // battle count throws only after the unit's own pin is released. Returns true when the troop
    // is disposed, before or by this release, so the unit skips Release.
    internal bool ReleaseBattlePin(bool holdsPin)
    {
        bool isDisposed;
        if (IsDisposed)
        {
            if (holdsPin)
            {
                DropDisposedHolderPin();
            }

            isDisposed = true;
        }
        else
        {
            isDisposed = holdsPin && ReleaseHolderPin();
        }

        if (_battlePins <= 0)
        {
            throw new InvalidOperationException("Troop battle pins underflowed.");
        }

        _battlePins -= 1;
        return isDisposed;
    }

    internal void Retire()
    {
        ThrowIfDisposed();
        if (this is Hero { Registered: true })
        {
            throw new InvalidOperationException("A registered hero cannot be retired.");
        }

        if (IsScopeTemporary || IsProductionPrototype || IsPredictorOwned)
        {
            throw new InvalidOperationException("Only an in-play troop can be retired.");
        }

        _use = TroopUse.Retired;
        if (_operationPins == 0)
        {
            Dispose();
        }
    }

    // Shape (a), issue 334 package 5. The troop has left play. A combat predictor that still names
    // it does not keep it. This method is the whole of that rule. Shape (b) replaces this body
    // with a holder pin taken by the predictor, and the predictor release retires the troop.
    // heldBattlePin is true only from CombatUnit.SetUnit, which still holds one battle pin.
    // Every other caller leaves play only when no battle unit names the troop.
    internal void RetireForLeavePlay(bool heldBattlePin = false)
    {
        bool battleStillHolds = heldBattlePin ? _battlePins > 1 : _battlePins > 0;
        if (_suspendLeavePlay > 0 || IsDisposed || IsRetired || !CanRetire || battleStillHolds)
        {
            return;
        }

        DetachAiGroup();
        Retire();
    }

    // The creator's initial hold. Release no longer ends the troop, so each creator calls this
    // where it used to release that hold. A troop that still has an owner, a battle hold, or a
    // holder pin stays. CanRetire keeps a scope temporary, a prototype, a predictor, and a
    // registered hero.
    internal void EndCreationHold()
    {
        if (IsDisposed)
        {
            return;
        }

        _ = Release();
        if (IsRetired || Owner is not null || IsHeldByBattle || HasHolderPin)
        {
            return;
        }

        RetireForLeavePlay();
    }

    internal LeavePlaySuspension SuspendLeavePlay() => new(this);

    // Army.Clear and UnitList.Clear. A battle hold stays for the battle unit. A registered hero
    // and a temporary stay on their own paths. Every other troop leaves play here.
    internal void ReleaseFromClearingHolder()
    {
        if (IsDisposed)
        {
            return;
        }

        if (IsHeldByBattle || !CanRetire)
        {
            SetOwner(null);
            DiscardScope();
            return;
        }

        using OperationPin pin = PinOperation();
        RetireForLeavePlay();
        SetOwner(null);
        DiscardScope();
    }

    private void DetachAiGroup()
    {
        AIGroup? group = Group;
        if (group is not null)
        {
            _ = group.DeleteUnit(this);
        }
    }

    public int UnitId { get; set; }

    public int GroupId { get; set; }

    public AIGroup? Group { get; set; }

    // group
    public PlayerId? Player { get; set; } = PlayerId.Independent;

    public UnitStatuses UnitStatus { get; set; }

    public override string ToString() => Describe(() =>
    {
        UnitResource? resource = (this as Unit)?.UnitResourceOrNull;
        string kind = resource is null ? "no-resource" : string.Create(CultureInfo.InvariantCulture, handler: $"{resource.UnitType} race={resource.Race} L{resource.Level}");
        string location = Owner is Army army ? string.Create(CultureInfo.InvariantCulture, handler: $" ({army.Location.X},{army.Location.Y} L{army.Location.MapLevel})") : "";
        return string.Create(CultureInfo.InvariantCulture, handler: $"Unit#{UnitId} P{PlayerIdExtensions.ToOriginal(Player)} {kind}{location}");
    });

    public int MoraleValue { get; set; }

    private readonly byte[] _offensiveStrength = new byte[10];

    public int MaxOffensiveStrength { get; private set; }

    [SuppressMessage("Style", "IDE0032:Use auto property", Justification = "Construction snapshots record this field, and an auto property changes the recorded name.")]
    private int _defensiveStrength;

    // Test fixture writer for offensive strength bytes in selected army facts.
    internal Span<byte> OffensiveStrengths => _offensiveStrength;

    // Test fixture writer for defensive strength values in selected army facts.
    internal int DefensiveStrength
    {
        get => _defensiveStrength;
        set => _defensiveStrength = value;
    }

    public int LegacyGroupBehavior { get; private set; }

    // Unit.PAS:108
    public override void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        Troop? previousDisposing = s_disposingTroop;
        s_disposingTroop = this;
        try
        {
            // The group lets go before teardown. A later group clear then never calls a disposed troop.
            DetachAiGroup();

            // A counted troop still re-enters from SetOwner while this runs. That re-entry is port behavior.
            // The Delphi destructor notifies once (Unit.PAS:108). A temporary or retired troop is disposed once, and a second call returns.
            if (SkipsHolderCount)
            {
                IsDisposed = true;
            }

            if (UnitStatus.Contains(UnitStatuses.Activated))
            {
                Deactivate();
            }

            // The original tested the global map. This tests the map of the engine the troop reaches, and a
            // troop that reaches no engine takes the original's branch for no map.
            FindEngine()?.StrategicMapOrNull?.NotifyUnitDestroyed(this);

            base.Dispose();
            IsDisposed = true;
        }
        finally
        {
            s_disposingTroop = previousDisposing;
        }
    }

    // Unit.PAS:518
    // When the new owner's AddChild returns -1, the owner is cleared. Release does not end the troop.
    // A leave-play caller retires it through RetireForLeavePlay. A temporary stays alive with no owner
    // until its holder discards it. UnitList.AddChild can return -1. ReferenceNode.AddChild throws
    // when AddRef returns -1, and AddRef does not return -1.
    public override void SetOwner(CustomNode? owner)
    {
        ThrowIfDisposed();
        if (owner is not null)
        {
            ThrowIfRetired();
        }

        if (owner != Owner)
        {
            using OperationPin pin = PinOperation();
            _ = AddRef();
            CustomNode? previousOwner = Owner;
            ExceptionDispatchInfo? failure = null;
            try
            {
                _ = previousOwner?.RemoveChild(this);
            }
            catch (Exception error)
            {
                if (IsListedBy(previousOwner!))
                {
                    throw;
                }

                // The old army let the troop go and failed after that. The move goes on, so the troop has an army.
                failure = ExceptionDispatchInfo.Capture(error);
            }

            SetOwnerWithoutNotify(owner);
            if (Owner is not null)
            {
                try
                {
                    if (Owner.AddChild(this) == -1)
                    {
                        SetOwnerWithoutNotify(null);
                    }
                }
                catch
                {
                    // A troop that did not get into the new army is in none, or it is back in the old one
                    // (deviations.md section 260).
                    if (!IsDisposed && !IsListedBy(owner!))
                    {
                        SetOwnerWithoutNotify(null);
                        if (previousOwner is Army previousArmy)
                        {
                            ReturnTo(previousArmy);
                        }
                    }

                    throw;
                }
            }

            _ = Release();
            failure?.Throw();
        }
    }

    private bool IsListedBy(CustomNode holder) => holder is not ObservableNode { IsDisposed: true } && holder.FindChildIndex(this) != -1;

    // The failure of the move is the one to report.
    private void ReturnTo(Army army)
    {
        try
        {
            army.TakeBack(this);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    // Unit.PAS:1762
    public override void PersistFields(IPersister persister)
    {
        ThrowIfDisposed();
        base.PersistFields(persister);
        GroupId = persister.Int32("GroupId", value: GroupId);
        UnitId = persister.Int32("UnitId", value: UnitId, fallback: -1);
        MoraleValue = persister.UnsignedByte(name: "MoraleValue", value: MoraleValue);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
        if (persister.Loading)
        {
            try
            {
                EngineObject? legacy = null;
                legacy = persister.Created("LegacyGroup", objectValue: legacy);
                LegacyGroupBehavior = legacy is not null ? (byte)((GroupControl)(object)legacy).Behavior() : 0;
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }
        }
        else
        {
            // { Original retains the obsolete object loaded for behavior conversion. }
            LegacyGroupBehavior = 0;
        }
    }

    // Unit.PAS:127
    // The count is gone. AddRef only rejects use after Dispose.
    public override int AddRef()
    {
        ThrowIfDisposed();
        return 1;
    }

    // Unit.PAS:132
    // The count is gone. Release only rejects use after Dispose. It does not dispose the troop.
    public override int Release()
    {
        ThrowIfDisposed();
        return 1;
    }

    internal void MarkScopeTemporary() => Mark(TroopUse.Scope);

    internal void MarkProductionPrototype() => Mark(TroopUse.Production);

    internal void MarkPredictorOwned() => Mark(TroopUse.Predictor);

    internal void DiscardScope()
    {
        if (_use != TroopUse.Scope || IsDisposed)
        {
            return;
        }

        Dispose();
    }

    internal void ProductionAttached()
    {
        if (_use != TroopUse.Production || IsDisposed || _productionHolds)
        {
            throw new InvalidOperationException("A production prototype is stored once.");
        }

        _productionHolds = true;
    }

    internal void ProductionDetached()
    {
        if (_use != TroopUse.Production || IsDisposed || !_productionHolds)
        {
            throw new InvalidOperationException("A production prototype is stored once.");
        }

        _productionHolds = false;
        DiscardProductionIfIdle();
    }

    internal void ProductionPredictorAttached()
    {
        if (_use != TroopUse.Production || IsDisposed || _predictorHolds)
        {
            throw new InvalidOperationException("A production prototype joins one predictor slot.");
        }

        _predictorHolds = true;
    }

    internal void ProductionPredictorDetached()
    {
        if (_use != TroopUse.Production || IsDisposed || !_predictorHolds)
        {
            throw new InvalidOperationException("A production prototype joins one predictor slot.");
        }

        _predictorHolds = false;
        DiscardProductionIfIdle();
    }

    private void Mark(TroopUse use)
    {
        Debug.Assert(!UnitStatus.Contains(UnitStatuses.Activated), message: "A marked troop was never activated.");
        Debug.Assert(Owner is not Army, message: "A marked troop is not in an army.");
        if (IsDisposed || _use != TroopUse.Counted)
        {
            throw new InvalidOperationException("A temporary starts as a new troop.");
        }

        _use = use;
    }

    private void DiscardProductionIfIdle()
    {
        if (!_productionHolds && !_predictorHolds)
        {
            Dispose();
        }
    }

    // Unit.PAS:1494. Every notice checks the troop is alive, and a new day or turn pins it while
    // the notice runs through it, so a retirement inside waits for the end.
    protected internal override void GuardWalk(EngineNotice notice, Action walkNode)
    {
        ThrowIfDisposed();
        if (notice == ITurnCycle.StartDayNotice || notice == ITurnCycle.StartTurnNotice)
        {
            using OperationPin pin = PinOperation();
            walkNode();
            return;
        }

        walkNode();
    }

    // Unit.PAS:1494
    public override void StartDayAfterChildren()
    {
        base.StartDayAfterChildren();
        if (IsRetired)
        {
            return;
        }

        NewDay();
    }

    // Unit.PAS:1494
    public override void StartTurnAfterChildren(PlayerId? player)
    {
        base.StartTurnAfterChildren(player);
        if (IsRetired)
        {
            return;
        }

        NewTurn(player ?? PlayerId.FromInt32(PlayerId.NoneValue));
    }

    // Unit.PAS:1499
    public override void CompleteTurnStartAfterChildren(PlayerId? player)
    {
        base.CompleteTurnStartAfterChildren(player);
        NewTurnDone(player ?? PlayerId.FromInt32(PlayerId.NoneValue));
    }

    // Unit.PAS:1501
    public virtual void ValidateLifeMasteryAfterChildren() => ValidateLifeMastery();

    // Unit.PAS:1502
    public virtual void ValidateDeathMasteryAfterChildren() => ValidateDeathMastery();

    // Unit.PAS:590
    public override string GetOwnerName() => AbilityRules.TranslateResourceString(GetEngine(), S: GameText.InherentText);

    // Unit.PAS:171
    public override AbilitySelectionTypes GetAbilitySelectionTypes() => TroopConstants.DefaultAbilitySelectionTypes;

    public virtual void RefreshStrengthCache()
    {
        UpdateOffensiveStrength();
        UpdateDefensiveStrength();
        UpdateEnchanted();
    }

    // Unit.PAS:1411
    public override void Changed()
    {
        ThrowIfDisposed();
        if (UnitStatus.Contains(UnitStatuses.Activated))
        {
            _ = (sbyte)UpdateMoraleValue();
            UpdateOffensiveStrength();
            UpdateDefensiveStrength();
            UpdateEnchanted();
            FindEngine()?.StrategicMapOrNull?.NotifyUnitChanged(this);
        }

        if (UnitHolder is { } holder)
        {
            holder.NotifyChildChanged(this);
        }
    }

    // Unit.PAS:791
    public virtual int GetUpkeep() => !GetAbilityEnabled(AbilityId.Summoned) ? CountDomain.FitByte(checked((UnitLevel + 1) * 2)) : 0;

    // Unit.PAS:809
    public virtual int UnitLevel => 0;

    // Unit.PAS:200
    public virtual int GetRace() => -1;

    // Unit.PAS:866
    public virtual int GetInherentAttack() => 0;

    // Unit.PAS:874
    public virtual int GetInherentDefense() => 0;

    // Unit.PAS:882
    public virtual int GetInherentDamage() => 0;

    // Unit.PAS:890
    public virtual int InherentResistance => 0;

    // Unit.PAS:534
    public virtual bool GetInherentAbility(AbilityId abilityId) => GetAbilitySetAt(abilityId) && GetEngine().GamePack.AbilityControl[abilityId].GetInherent(this);

    // Unit.PAS:543
    public virtual int GetInherentAbilityLevel(AbilityId abilityId) => GetAbilitySetAt(abilityId)
        ? GetEngine().GamePack.AbilityControl[abilityId].GetInherentLevel(this)
        : 0;

    // Unit.PAS:870
    public virtual int GetAttack() => 0;

    // Unit.PAS:878
    public virtual int GetDefense() => 0;

    // Unit.PAS:886
    public virtual int GetDamage() => 0;

    // Unit.PAS:894
    public virtual int GetResistance() => 0;

    // Unit.PAS:898
    public virtual int GetHits() => 0;

    // Unit.PAS:902
    public virtual int Moves => 0;

    // Unit.PAS:817
    public virtual int GetMovePoints() => 0;

    // Unit.PAS:821
    public virtual void SetMovePoints(int value)
    {
    }

    // Unit.PAS:823
    public virtual int GetHitPoints() => 0;

    // Unit.PAS:827
    public virtual void SetHitPoints(sbyte value) => UpdateDefensiveStrength();

    // Unit.PAS:973
    public virtual MoveTypes GetMoveTypes() => GetAbilityMoveTypesAll();

    // Unit.PAS:852
    public virtual DamageTypes GetImmunityTypes() => GetAbilityImmunityTypesAll() | DamageTypes.Wall;

    // Unit.PAS:858
    public virtual DamageTypes GetProtectionTypes() => GetAbilityProtectionTypesAll();

    // Unit.PAS:977
    public virtual LibraryImage? GetFace() => null;

    // Unit.PAS:981
    public virtual string GetName() => "";

    // Unit.PAS:787
    public virtual Alignment GetAlignment() => Alignment.Neutral;

    // Unit.PAS:985
    public virtual LibraryImage? GetPreviewImage() => null;

    // Unit.PAS:813
    public virtual int GetTransportCapacity() => 0;

    // Unit.PAS:846
    public virtual bool GetTransporter() => GetTransportCapacity() != 0;

    // Unit.PAS:1205
    public virtual UnitGender Gender => UnitGender.Neutral;

    // Unit.PAS:119
    public virtual BloodType BloodType => BloodType.Red;

    // Unit.PAS:862
    public virtual UnitType GetUnitType() => UnitType.Humanoid;

    // Unit.PAS:989
    public virtual int UnitGraphicsResourceIndex => -1;

    // Unit.PAS:1480
    public virtual bool CanAddToList(UnitCollection list) => true;

    // Unit.PAS:179
    public virtual WallCombatFeatures GetWallCombatFeatures()
    {
        WallCombatFeatures result = WallCombatFeatures.None;
        if (GetAbilityEnabled(AbilityId.Flying) || GetAbilityEnabled(AbilityId.WindWalking) || GetAbilityEnabled(AbilityId.WallClimbing) || GetAbilityEnabled(AbilityId.PassWall))
        {
            result |= WallCombatFeatures.WallPassing | WallCombatFeatures.Participate;
        }

        if (GetAbilityEnabled(AbilityId.WallCrushing) || GetAbilityEnabled(AbilityId.HurlBoulder) || GetAbilityEnabled(AbilityId.SelfDestruct) || GetAbilityEnabled(AbilityId.FireCannon))
        {
            result |= WallCombatFeatures.WallBreaching | WallCombatFeatures.Participate;
        }

        return result;
    }

    // Unit.PAS:123
    public virtual int GetCampaignTransferPoints() => GetObtainValue();

    // Unit.PAS:910
    public virtual int GetCastingPointsMax() => 0;

    // Unit.PAS:914
    public virtual int GetCastingPoints() => 0;

    // Unit.PAS:918
    public virtual void SetCastingPoints(int value)
    {
    }

    // Only heroes cast spells. The casting members below let spell code work on
    // any troop: a troop that casts nothing answers that it cannot cast.
    public virtual SpellId? GetCastingSpellId() => null;

    public virtual bool CanCastSpell(SpellId spellId, ref string reason) => false;

    public virtual bool CanCastSpellInstantly(SpellId spellId, int mana, ref string reason) => false;

    public virtual bool ExecuteStartCasting(SpellId spellId) => false;

    // The sphere doubling is a property of the spell and the global
    // enchantments, not of the caster, so every troop shares it.
    public virtual int CastingMana(Spell spell) => spell.GetCastingMana();

    // Unit.PAS:906
    public virtual int GetPowerGeneration() => 0;

    // Unit.PAS:1484
    public virtual void NewDay()
    {
    }

    // Unit.PAS:1355
    public virtual void NewTurn(PlayerId player)
    {
        if (player == Player)
        {
            SetMovePoints(Moves);
            if (GetHits() != GetHitPoints() && !GetAbilityEnabled(AbilityId.Cursed))
            {
                int heal;
                if (!GetAbilityEnabled(AbilityId.Regeneration))
                {
                    heal = Round(GetHits() * 0.1).TruncateToSByte();
                    if (heal == 0)
                    {
                        heal = 1;
                    }
                }
                else
                {
                    heal = GetHits();
                }

                SetHitPoints((sbyte)(GetHitPoints() + heal));
            }

            if (GetAbilityEnabled(AbilityId.PathOfFrost))
            {
                UpdatePathOfFrost();
            }
        }
    }

    // Unit.PAS:1375
    public virtual void NewTurnDone(PlayerId player)
    {
        if (player == Player && PlayerIdExtensions.ToOriginal(Player) > 0)
        {
            if (GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.ActiveEnchantments.Contains(PlayerEnchantmentTypes.FireMastery))
            {
                SetFireMasteryProtection();
            }

            if (GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.ActiveEnchantments.Contains(PlayerEnchantmentTypes.EarthMastery))
            {
                SetEarthMasteryStoneSkin();
            }

            if (GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.ActiveEnchantments.Contains(PlayerEnchantmentTypes.LifeMastery))
            {
                SetLifeMasteryBlessing();
            }

            if ((((byte)GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.EnemyEnchantments) & 16) != 0)
            {
                ExecuteLifeMasteryFearRole();
            }

            if ((((byte)GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.EnemyEnchantments) & 32) != 0)
            {
                ExecuteDeathMasteryCurseRole();
            }
        }
    }

    // Unit.PAS:578
    public virtual int GetAbilityLevel(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetLevel(this);

    // Unit.PAS:552
    public virtual bool GetAbilityEnabled(AbilityId abilityId) => GetAbilitySet(abilityId) && GetEngine().GamePack.AbilityControl[abilityId].GetEnabled(this);

    // Unit.PAS:574
    public virtual string GetAbilityName(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetName(this);

    // Unit.PAS:582
    public virtual AbilityOwner? GetAbilityOwner(AbilityId abilityId) => GetAbilitySetAt(abilityId) ? this : (AbilityOwner?)null;

    // Unit.PAS:530
    public virtual int GetAbilityCount() => AbilityCount;

    // Unit.PAS:747
    public virtual int GetExperience() => 0;

    // Unit.PAS:751
    public virtual void SetExperience(int value)
    {
    }

    // Unit.PAS:753
    public virtual int GetNextLevelExperience() => 0;

    // Unit.PAS:739
    public virtual DelphiStringCollection? Description => null;

    // Unit.PAS:494
    public virtual void SetPlayer(PlayerId? player)
    {
        ThrowIfDisposed();
        if (player != Player)
        {
            using OperationPin pin = PinOperation();
            _ = AddRef();
            ResetLifeMasteryBlessing();
            ResetLifeMasteryFear();
            ResetEarthMasteryStoneSkin();
            ResetFireMasteryProtection();
            AIGroup? list = Group;
            _ = (list?.DeleteUnit(this));

            Player = player;
            _ = Release();
        }
    }

    // Unit.PAS:513
    public virtual int GetIndependentRelation() => GetRace() >= 0 ? GetRace() : AlignmentTables.AlignmentToIndependentRelation(GetAlignment());

    // Unit.PAS:350
    public virtual int GetObtainValue() => 0;

    // Unit.PAS:346
    public virtual UnitSize UnitSize => UnitSize.Medium;

    // Unit.PAS:260
    public virtual int GetUnitMoraleValue(PlayerId? player, int independentRelation)
    {
        int morale;
        if (PlayerIdExtensions.ToOriginal(player) >= 0 && GetUnitType() != UnitType.Machine && !GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            int race = GetRace();
            morale = GetRelationValue(player, independentRelation);
            if (race != -1)
            {
                MapCoordinate coordinate45 = GetLocation();
                int hexX = coordinate45.X;
                int hexY = coordinate45.Y;
                int hexLevel = coordinate45.MapLevel;
                if (hexX != -1)
                {
                    int rawTerrain = GetEngine().StrategicMap.MapContainer.GetField(hexX, hexY, hexLevel).TerrainNumber.TruncateToByte();
                    int raceIndex = race;
                    TerrainType terrainType = (TerrainType)rawTerrain;
                    if (City.RaceTerrain[raceIndex].Penalty.Contains(terrainType.ToFlag()))
                    {
                        // { Read the original shared table, not the private copy. }
                        morale -= 10;
                    }

                    if (City.RaceTerrain[raceIndex].Bonus.Contains(terrainType.ToFlag()))
                    {
                        morale += 10;
                    }
                }
            }

            if (GetAbilityEnabled(AbilityId.HolyFear))
            {
                morale -= 40;
            }

            if (GetAbilityEnabled(AbilityId.Panicked))
            {
                morale -= 80;
            }

            if (morale < 0)
            {
                morale = 0;
            }

            if (morale > 100)
            {
                morale = 100;
            }
        }
        else
        {
            morale = 50;
        }

        return morale;
    }

    // Unit.PAS:743
    public virtual bool CanActivate() => true;

    // Unit.PAS:761
    public virtual void Activate()
    {
        ThrowIfDisposed();
        ThrowIfRetired();
        UnitStatus |= UnitStatuses.Activated;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.UnitControl.RegisterUnit(this);
        if (GroupId != 0 && PlayerIdExtensions.ToOriginal(Player) >= 0)
        {
            AIGroup? group = strategicMap.AIGroupManager.Groups.FindId(GroupId);
            if (group is not null)
            {
                _ = group.AddUnit(this);
            }
            else
            {
                GroupId = 0;
            }
        }
        else
        {
            GroupId = 0;
        }

        RegisterEnchantments();
        Changed();
    }

    // Unit.PAS:777
    public virtual void Deactivate()
    {
        ThrowIfDisposed();
        AIGroup? group = Group;
        _ = (group?.DeleteUnit(this));

        GetEngine().StrategicMap.UnitControl.UnregisterUnit(this);
        UnitStatus &= ~UnitStatuses.Activated;
        UnregisterEnchantments();
    }

    // Unit.PAS:1100
    public virtual void MovedTo(MapField? oldField, MapField newField, int maxCost)
    {
        int cost = newField.TerrainNumber < 0
            ? -1
            : MovePointCost(terrainType: newField.TerrainNumber, overlayType: newField.OverlayType.ToOriginal());
        if (cost < 0)
        {
            cost = maxCost;
        }
        else
        {
            if (cost > maxCost)
            {
                cost = maxCost;
            }
        }

        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.UnlimitedMoves || strategicMap.Players.GetPlayers(Player).PlayerType != PlayerType.Human)
        {
            if (cost > GetMovePoints())
            {
                SetMovePoints(0);
            }
            else
            {
                SetMovePoints((GetMovePoints() - cost).TruncateToSByte());
            }
        }

        if (newField.TerrainNumber == TerrainType.Earth.ToOriginal())
        {
            _ = strategicMap.ChangeTerrain(null, newField.HexX, newField.HexY, L: newField.HexLevel, radius: 0, terrainType: (int)TerrainType.Dirt);
        }

        if (oldField is not null)
        {
            EngineObject? army = Owner;
            bool transported = army is Army armyValue && armyValue.Transporter(255) is not null;
            if (!transported)
            {
                if (oldField.HexLevel == 0)
                {
                    if (GetAbilityEnabled(AbilityId.PathOfLife))
                    {
                        _ = GetEngine().StrategicMap.ChangeTerrain(null, oldField.HexX, oldField.HexY, L: oldField.HexLevel, radius: 1, changeTerrainProc: PathOfLifeTerrainChange, terrainChangedProc: null);
                    }
                    else
                    {
                        if (GetAbilityEnabled(AbilityId.PathOfDecay))
                        {
                            _ = GetEngine().StrategicMap.ChangeTerrain(null, oldField.HexX, oldField.HexY, L: oldField.HexLevel, radius: 1, changeTerrainProc: PathOfDecayTerrainChange, terrainChangedProc: null);
                        }
                    }
                }

                if (GetAbilityEnabled(AbilityId.PathOfFrost))
                {
                    _ = GetEngine().StrategicMap.ChangeTerrain(null, oldField.HexX, oldField.HexY, L: oldField.HexLevel, radius: 1, changeTerrainProc: PathOfFrostTerrainChange, terrainChangedProc: PathOfFrostTerrainChanged);
                }
            }

            if (GetAbilityEnabled(AbilityId.TrailOfDarkness))
            {
                ExecuteTrailOfDarkness(oldField);
            }
        }
    }

    // Unit.PAS:1890
    public virtual (bool Allowed, string Reason) CanDisband()
    {
        bool result = GetEngine().StrategicMap.SeatedPlayer == Player;
        // ArmyOwner is Owner as an army, which the condition tests.
        return (result && GetTransporter() && Owner is Army ? ArmyOwner!.UnitsInTransporter() == 0 : result, "");
    }

    // Unit.PAS:1796
    public virtual bool CanJoin(PlayerId? player)
    {
        bool condition = Group is null;
        if (!condition)
        {
            // The condition is false only for a troop with a group.
            GroupBehavior behavior = Group!.GroupClass.Behavior;
            condition = behavior is not (GroupBehavior.Guard or GroupBehavior.GuardArea);
        }

        bool result;
        if (condition)
        {
            if (GetRace() == -1)
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                Player players = strategicMap.Players.GetPlayers(player);
                Alignment alignment = GetEngine().GamePack.RaceResources.GetRaceResource(players.PlayerRace).Alignment;
                if (GetAlignment() != Alignment.Unaligned)
                {
                    DiplomaticRelation relation = AlignmentTables.AlignmentToDiplomaticRelation(GetAlignment(), alignment);
                    if (relation == DiplomaticRelation.Unknown && this is Unit unit)
                    {
                        result = false;
                        int i = strategicMap.Races.Count;
                        while (!result && i != 0)
                        {
                            i -= 1;
                            bool test = GetEngine().StrategicMap.Races.GetRace(i).GetPlayerRelation(player) >= Status.Polite;
                            if (test)
                            {
                                int unitResourceIndex = unit.UnitResource.UnitResourceIndex();
                                test = false;
                                foreach (CatalogSlot<int> unitRow in CatalogSequence.Forward(GetEngine().GamePack.RaceResources.GetRaceResource(i).UnitIndexes.Items))
                                {
                                    if (unitRow.Entry == unitResourceIndex)
                                    {
                                        test = true;
                                        break;
                                    }
                                }
                            }

                            result = test;
                        }
                    }
                    else
                    {
                        result = relation == DiplomaticRelation.Peace;
                    }
                }
                else
                {
                    result = true;
                }
            }
            else
            {
                int race = GetRace();
                result = GetEngine().StrategicMap.Races.GetRace(race).GetPlayerRelation(player) >= Status.Polite;
            }

            if (result && Group is not null && Group.HuntingPlayer(player))
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // Unit.PAS:1835
    public virtual int JoinAmount(PlayerId? player)
    {
        AIGroup? group = Group;
        return group is not null && group.GroupClass.Behavior == GroupBehavior.Refuge ? 0 : Round(GetObtainValue() * 0.75);
    }

    // Unit.PAS:1843
    public virtual bool OfferToJoin(PlayerId? player)
    {
        if (CanJoin(player))
        {
            if (GetRace() != -1)
            {
                int race = GetRace();
                return GetEngine().StrategicMap.Races.GetRace(race).GetPlayerRelation(player) >= Status.Polite;
            }
            else
            {
                AIGroup? group = Group;
                if (group is not null && group.GroupClass.Behavior == GroupBehavior.Refuge)
                {
                    Player players = GetEngine().StrategicMap.Players.GetPlayers(player);
                    Alignment alignment = GetEngine().GamePack.RaceResources.GetRaceResource(players.PlayerRace).Alignment;
                    return (GetAlignment() == Alignment.Unaligned && GetUnitType() != UnitType.Machine) || AlignmentTables.AlignmentToDiplomaticRelation(GetAlignment(), alignment) == DiplomaticRelation.Peace;
                }
                else
                {
                    return false;
                }
            }
        }
        else
        {
            return false;
        }
    }

    // Unit.PAS:1872
    public virtual void GetJoinMessage(PlayerId? player, int count, int amount, JoinMode mode, DelphiStringCollection messages)
    {
        messages.Clear();
        switch (mode)
        {
            case JoinMode.Default:
                AIGroup? group = Group;
                messages.Text = group is not null && group.GroupClass.Behavior == GroupBehavior.Refuge && amount == 0
                    ? count == 0
                        ? AbilityRules.TranslateResourceString(GetEngine(), S: GameText.RefugeJoinText)
                        : AbilityRules.TranslateResourceString(GetEngine(), S: GameText.RefugeesJoinText)
                    : count == 0
                        ? AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.BribeUnitJoinFormat), arguments: [amount.ToString(CultureInfo.InvariantCulture)])
                        : AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.BribeUnitsJoinFormat), arguments: [amount.ToString(CultureInfo.InvariantCulture)]);

                break;
            default:
                break;
        }
    }

    // Unit.PAS:844
    public virtual void UnitKilled()
    {
    }

    // Unit.PAS:1209
    public virtual void Killed()
    {
        ThrowIfDisposed();
        UnitStatus |= UnitStatuses.Killed;
        ResetLifeMasteryBlessing();
        ResetLifeMasteryFear();
        ResetEarthMasteryStoneSkin();
        ResetFireMasteryProtection();
        UnregisterEnchantments();
        if (!GateSwitches.EmulateOriginalBugs)
        {
            DetachEnchantmentsFromSource();
        }

        AIGroup? group = Group;
        _ = (group?.DeleteUnit(this));

        SetPlayer(null);
        Changed();
    }

    // Unit.PAS:1224
    public virtual void Resurrect()
    {
        ThrowIfDisposed();
        ThrowIfRetired();
        _ = ExpandAbility(AbilityId.Resurrected);
        UnitStatus &= ~UnitStatuses.Killed;
        SetHitPoints(1);
        SetPlayer(PlayerId.Independent);
    }

    // Unit.PAS:1231
    public virtual void Animate()
    {
        ThrowIfDisposed();
        ThrowIfRetired();
        _ = ExpandAbility(AbilityId.Animated);
        UnitStatus &= ~UnitStatuses.Killed;
        SetHitPoints(1);
        SetPlayer(PlayerId.Independent);
    }

    // Unit.PAS:152
    public void RetrieveDamageInfo(int attack, int damage, DamageTypes damageTypes, out int damageValue, out int obtainValue)
    {
        int maxDamage = GetHitPoints() * 100;
        damageValue = MeleeRound.StatisticsToDamageValue(attack, damage, damageTypes, defense: GetDefense(), resistance: GetResistance(), immunityTypes: GetImmunityTypes(), protectionTypes: GetProtectionTypes());
        if (maxDamage < damageValue)
        {
            damageValue = maxDamage;
        }

        obtainValue = damageValue > 0 && GetHitPoints() > 0
            ? maxDamage > damageValue ? Round(GetObtainValue() * ((double)(damageValue * 0.75) / maxDamage)) : GetObtainValue()
            : 0;
    }

    // The army this troop stands in, or null for every other owner: a hero list, a hero
    // library, a unit list, a unit user list, or no owner. The troop admits all of those owners,
    // so the read cannot cast. Callers treat a missing army as absent.
    internal Army? ArmyOwner => Owner as Army;

    // The army or unit list that holds this troop, or null for a hero list or no owner.
    internal IUnitHolder? UnitHolder => Owner as IUnitHolder;

    // The troops of the army or unit list that holds this troop. Without one it is the default
    // collection, which throws on use as the missing list did.
    internal UnitCollection OwnerUnits => UnitHolder?.Units ?? default;

    // Unit.PAS:189
    public MapCoordinate GetLocation() => UnitHolder is { } holder ? holder.GetLocation() : MapCoordinate.None;

    // Unit.PAS:231
    public int GetRelationValue(PlayerId? player, int independentRelation)
    {
        int race = GetRace();
        if (player != PlayerId.Independent)
        {
            if (race != -1 && !GetAbilityEnabled(AbilityId.Possessed))
            {
                return GetEngine().StrategicMap.Races.GetRace(race).GetPlayerRelationValue(player);
            }
            else
            {
                Player players = GetEngine().StrategicMap.Players.GetPlayers(player);
                Alignment playerAlignment = GetEngine().GamePack.RaceResources.GetRaceResource(players.PlayerRace).Alignment;
                Alignment unitAlignment = GetAlignment();
                return AlignmentTables.AlignmentToStatusValue[(int)unitAlignment][(int)playerAlignment];
            }
        }
        else
        {
            Alignment iRtoAlignment = AbilityRules.IndependentRelationToAlignment(independentRelation, engine: GetEngine());
            Alignment alignment = GetAlignment();
            return AlignmentTables.AlignmentToStatusValue[(int)alignment][(int)iRtoAlignment];
        }
    }

    // Unit.PAS:256
    public Status GetRelation(PlayerId? player, int independentRelation) => Race.StatusValueToStatus(GetRelationValue(player, independentRelation));

    // Unit.PAS:301
    public Status UnitRelation(Troop troop)
    {
        int race = GetRace();
        int otherRace = troop.GetRace();
        return race != -1 && otherRace != -1
            ? GetEngine().StrategicMap.Races.GetRace(race).GetRelation(otherRace)
            : AlignmentTables.AlignmentToStatus(otherAlignment: troop.GetAlignment(), alignment: GetAlignment());
    }

    // Unit.PAS:312
    public int UpdateMoraleValue()
    {
        int player = PlayerIdExtensions.ToOriginal(Player);
        int value = GetUnitMoraleValue(PlayerId.FromOriginal((sbyte)player), independentRelation: GetIndependentRelation());
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && GetUnitType() != UnitType.Machine && this is not Leader && Owner is Army)
        {
            if (GetUpkeep() != 0 && player > 0 && !GetAbilityEnabled(AbilityId.Summoned))
            {
                value += strategicMap.Players.GetPlayers(player).MoraleValue;
            }

            for (int i = Owner.Count - 1; i >= 0; i--)
            {
                Troop troop = OwnerUnits[i];
                if (troop.GetAbilityEnabled(AbilityId.BardsSkills) && troop != this)
                {
                    value += 30;
                }
                else
                {
                    if (UnitRelation(troop) is Status.Hostile or Status.Wary)
                    {
                        value -= 10;
                    }
                }
            }
        }

        MoraleValue = value > 125 ? 125 : value < -25 ? -25 : value.TruncateToSByte();

        return MoraleValue;
    }

    // Unit.PAS:342
    public Morale GetMorale() => AbilityRules.MoraleValueToMorale(MoraleValue);

    // Unit.PAS:358
    public void UpdateEnchanted()
    {
        AbilityTypeList list = GetEngine().GamePack.AbilityControl.AbilitiesByType[4];
        // The type list holds registered abilities only.
        bool enchanted = list.FindLastIndex(ability => GetAbilityEnabled(ability!.AbilityId)) != -1;

        UnitStatus = enchanted
            ? UnitStatus | UnitStatuses.Enchanted
            : UnitStatus & ~UnitStatuses.Enchanted;
    }

    // Unit.PAS:375
    public void RemoveEnchantments()
    {
        ThrowIfDisposed();
        using OperationPin pin = PinOperation();
        _ = AddRef();
        AbilityTypeList list = GetEngine().GamePack.AbilityControl.AbilitiesByType[4];
        for (int i = list.Count - 1; i >= 0; i--)
        {
            Ability ability = list.GetAbility(i);
            if (ability is UnitEnchantmentAbility && GetAbilityEnabled(ability.AbilityId))
            {
                _ = RemoveAbility(ability.AbilityId);
            }
        }

        _ = Release();
    }

    // Unit.PAS:391
    public void RemoveHandicaps()
    {
        ThrowIfDisposed();
        using OperationPin pin = PinOperation();
        _ = AddRef();
        _ = RemoveAbility(AbilityId.Cursed);
        _ = RemoveAbility(AbilityId.Vertigo);
        _ = RemoveAbility(AbilityId.HolyFear);
        _ = Release();
    }

    // Unit.PAS:403
    public void RegisterEnchantments()
    {
        AbilityTypeList list = GetEngine().GamePack.AbilityControl.AbilitiesByType[4];
        for (int i = list.Count - 1; i >= 0; i--)
        {
            Ability ability = list.GetAbility(i);
            if (ability is UnitEnchantmentAbility && GetAbilityEnabled(ability.AbilityId))
            {
                UnitEnchantmentAbilityData data = GetAbilityData<UnitEnchantmentAbilityData>(ability.AbilityId);
                if (data.Enchantment.Source > -1)
                {
                    _ = GetEngine().StrategicMap.Players.GetPlayers(data.Enchantment.Source).MagicControl.RegisterEnchantment(data.Enchantment);
                }
            }
        }
    }

    private void DetachEnchantmentsFromSource()
    {
        AbilityTypeList list = GetEngine().GamePack.AbilityControl.AbilitiesByType[4];
        for (int i = list.Count - 1; i >= 0; i--)
        {
            Ability ability = list.GetAbility(i);
            if (ability is UnitEnchantmentAbility && GetAbilityEnabled(ability.AbilityId))
            {
                UnitEnchantmentAbilityData data = GetAbilityData<UnitEnchantmentAbilityData>(ability.AbilityId);
                data.Enchantment.Source = -1;
            }
        }
    }

    // Unit.PAS:424
    public void UnregisterEnchantments()
    {
        AbilityTypeList list = GetEngine().GamePack.AbilityControl.AbilitiesByType[4];
        for (int i = list.Count - 1; i >= 0; i--)
        {
            Ability ability = list.GetAbility(i);
            if (ability is UnitEnchantmentAbility && GetAbilityEnabled(ability.AbilityId))
            {
                UnitEnchantmentAbilityData data = GetAbilityData<UnitEnchantmentAbilityData>(ability.AbilityId);
                if (data.Enchantment.Source > -1)
                {
                    _ = GetEngine().StrategicMap.Players.GetPlayers(data.Enchantment.Source).MagicControl.UnregisterEnchantment(data.Enchantment);
                }
            }
        }
    }

    // Unit.PAS:449
    public UnitEnchantment? AbilityToEnchantment(AbilityId abilityId)
    {
        Ability ability = GetEngine().GamePack.AbilityControl[abilityId];
        if (ability is UnitEnchantmentAbility && GetAbilityEnabled(ability.AbilityId))
        {
            UnitEnchantmentAbilityData? data = FindAbilityData<UnitEnchantmentAbilityData>(ability.AbilityId);
            return data?.EnchantmentOrNull;
        }
        else
        {
            return null;
        }
    }

    // Unit.PAS:463
    public bool CanDispelEnchantment(PlayerId? player)
    {
        AbilityTypeList list = GetEngine().GamePack.AbilityControl.AbilitiesByType[4];
        // The type list holds registered abilities only.
        return list.FindLastIndex(ability => AbilityToEnchantment(ability!.AbilityId) is UnitEnchantment enchantment && PlayerIdExtensions.ToOriginal(player) != enchantment.Source) != -1;
    }

    // Unit.PAS:481
    public void ListEnchantments(CustomNode list)
    {
        AbilityTypeList abilities = GetEngine().GamePack.AbilityControl.AbilitiesByType[4];
        for (int i = abilities.Count - 1; i >= 0; i--)
        {
            UnitEnchantment? enchantment = AbilityToEnchantment(abilities.GetAbility(i).AbilityId);
            if (enchantment is not null)
            {
                _ = list.AddChild(enchantment);
            }
        }
    }

    // Unit.PAS:620
    public void UpdateDefensiveStrength()
    {
        _defensiveStrength = (GetDefense() + 10 + GetResistance()) * (GetHitPoints() + 10);
        if (_defensiveStrength < 0)
        {
            _defensiveStrength = 1;
        }
    }

    // Unit.PAS:657
    public int GetStrength(DamageType damageType)
    {
        ThrowIfDisposed();
        if (!UnitStatus.Contains(UnitStatuses.Activated))
        {
            UpdateDefensiveStrength();
            UpdateOffensiveStrength();
        }

        int result = _offensiveStrength[(int)damageType];
        return result != 0 ? (result + 10) * _defensiveStrength : result;
    }

    // Unit.PAS:664
    public int GetStrengthMax(DamageTypes damageTypes)
    {
        if (!UnitStatus.Contains(UnitStatuses.Activated))
        {
            UpdateDefensiveStrength();
            UpdateOffensiveStrength();
        }

        int result;
        if (damageTypes != TroopConstants.AllDamageTypes)
        {
            result = 0;
            for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
            {
                DamageType damageType = (DamageType)damageTypeOrdinal;
                if (damageTypes.Contains(damageType.ToFlag()))
                {
                    if (result < _offensiveStrength[(int)damageType])
                    {
                        result = _offensiveStrength[(int)damageType];
                    }
                }
            }

            if (result != 0)
            {
                return (result + 10) * _defensiveStrength;
            }
        }
        else
        {
            return MaxOffensiveStrength != 0 ? (MaxOffensiveStrength + 10) * _defensiveStrength : 0;
        }

        return result;
    }

    // Unit.PAS:688
    public int GetCombatValue(Troop target, int mode)
    {
        AbilityDamageValues info = default;
        int result = 0;
        AbilityTypeList abilities = GetEngine().GamePack.AbilityControl.AbilitiesByType[(int)AbilityType.Combat];
        for (int i = abilities.Count - 1; i >= 0; i--)
        {
            Ability ability = abilities.GetAbility(i);
            if (GetAbilityEnabled(ability.AbilityId))
            {
                ability.GetDamageValues(this, defender: target, wallSituation: (WallSituation)mode, damageValues: ref info);
                if (info.SourceDamage > 0)
                {
                    int value = info.SourceDamage * info.SourceDamage / (info.TargetDamage + info.SourceDamage);
                    if (value <= 0)
                    {
                        value = 1;
                    }

                    if (value > result)
                    {
                        result = value;
                    }
                }
            }
        }

        return result;
    }

    // Unit.PAS:797
    public int GetManaUpkeep()
    {
        if (GetAbilityEnabled(AbilityId.Summoned))
        {
            Enchantment? enchantment = GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).EnchantmentOrNull;
            return enchantment is not null ? enchantment.Upkeep : 0;
        }
        else
        {
            return 0;
        }
    }

    // Unit.PAS:831
    public bool GetTransporting()
    {
        MapCoordinate coordinate46 = GetLocation();
        int hexX = coordinate46.X;
        int hexY = coordinate46.Y;
        int hexLevel = coordinate46.MapLevel;
        if (hexX != -1)
        {
            MapField mapField = GetEngine().StrategicMap.MapContainer.GetField(hexX, hexY, hexLevel);
            return !ValidTerrain(terrainType: mapField.TerrainNumber, overlayType: mapField.OverlayType.ToOriginal());
        }
        else
        {
            return false;
        }
    }

    // Unit.PAS:922
    public void CreateMovePointTable(out MovePointTable table)
    {
        MoveTypes moves = GetMoveTypes();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Combat is not null)
        {
            moves &= ~MoveTypes.Tunneling;
        }

        int moveTypesToInt32 = (byte)moves;
        table = MovementTables.MovePointTables[moveTypesToInt32];
        if (PlayerIdExtensions.ToOriginal(Player) > 0)
        {
            if (strategicMap.Players.GetPlayers(Player).MagicControl.ActiveEnchantments.Contains(PlayerEnchantmentTypes.EnchantedRoads))
            {
                for (int terrain = 0; terrain <= 15; terrain++)
                {
                    if (table[terrain][4 - MovementTables.FirstOverlay] != -1)
                    {
                        table[terrain][4 - MovementTables.FirstOverlay] = 2;
                    }
                }
            }

            if (GetAbilityEnabled(AbilityId.Sailing) || GetAbilityEnabled(AbilityId.Flying) || GetAbilityEnabled(AbilityId.WindWalking))
            {
                bool faster = strategicMap.Players.GetPlayers(Player).MagicControl.ActiveEnchantments.Contains(PlayerEnchantmentTypes.AirMastery);
                bool slower = (((byte)strategicMap.Players.GetPlayers(Player).MagicControl.EnemyEnchantments) & 4) != 0;
                if (faster && !slower)
                {
                    for (int overlay = -1; overlay <= 11; overlay++)
                    {
                        for (int terrain = 0; terrain <= 15; terrain++)
                        {
                            int value = table[terrain][overlay - MovementTables.FirstOverlay];
                            if (value > 2)
                            {
                                table[terrain][overlay - MovementTables.FirstOverlay] = (sbyte)((value + 1) >>> 1);
                            }
                        }
                    }
                }
                else
                {
                    if (!faster && slower)
                    {
                        for (int overlay = -1; overlay <= 11; overlay++)
                        {
                            for (int terrain = 0; terrain <= 15; terrain++)
                            {
                                if (table[terrain][overlay - MovementTables.FirstOverlay] >= 1)
                                {
                                    table[terrain][overlay - MovementTables.FirstOverlay] = (sbyte)(table[terrain][overlay - MovementTables.FirstOverlay] * 2);
                                }
                            }
                        }
                    }
                }
            }

            int points;
            if (GetAbilityEnabled(AbilityId.Haste))
            {
                for (int overlay = -1; overlay <= 11; overlay++)
                {
                    for (int terrain = 0; terrain <= 15; terrain++)
                    {
                        points = table[terrain][overlay - MovementTables.FirstOverlay];
                        if (points > 2)
                        {
                            points -= 1;
                            // { Original retains this redundant lower bound after Points > 2. }
                            if (points < 2)
                            {
                                points = 2;
                            }
                        }

                        table[terrain][overlay - MovementTables.FirstOverlay] = (sbyte)points;
                    }
                }
            }

            if (GetAbilityEnabled(AbilityId.Slow))
            {
                for (int overlay = -1; overlay <= 11; overlay++)
                {
                    for (int terrain = 0; terrain <= 15; terrain++)
                    {
                        points = table[terrain][overlay - MovementTables.FirstOverlay];
                        if (points > 0)
                        {
                            table[terrain][overlay - MovementTables.FirstOverlay] = (sbyte)(points + 2);
                        }
                    }
                }
            }
        }
    }

    // Unit.PAS:993
    public bool ValidTerrain(int terrainType, int overlayType)
    {
        // { Original retrieves the movement set twice and retains the first dead store. }
        _ = GetMoveTypes();
        int moveTypesToInt32 = (byte)GetMoveTypes();
        // Issue 501 (docs/specs/deviations.md section 21): terrain -1 is invalid. Unit.PAS:1000 reads one row
        // before the table there, an original bug.
        if (terrainType == -1)
        {
            return false;
        }

        int cost = MovementTables.MovePointTables.ItemRef(moveTypesToInt32)[terrainType][overlayType - MovementTables.FirstOverlay];
        return cost != -1 && cost <= Moves;
    }

    // Unit.PAS:1011
    public void ExecuteTrailOfDarkness(MapField mapField)
    {
        MapLevel level = mapField.Owner;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, mapField.HexX, mapField.HexY, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.X < level.Width && walk.Y >= 0 && walk.Y < level.Height)
            {
                MapField field = level.GetField(walk.X, walk.Y);
                if (field.TerrainNumber != TerrainType.Border.ToOriginal())
                {
                    for (int player = 1, last = GetEngine().StrategicMap.Players.Count - 1; player <= last; player++)
                    {
                        if (player != PlayerIdExtensions.ToOriginal(Player) && GetEngine().StrategicMap.Players.GetPlayers(Player).DiplomaticRelations.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)player)) == DiplomaticRelation.War && field.GetExplored(PlayerId.FromOriginal(player)) && !GetEngine().StrategicMap.VisibleForPlayer(walk.X, walk.Y, mapField.HexLevel, player: PlayerId.FromOriginal((sbyte)player)))
                        {
                            field.SetExplored(PlayerId.FromOriginal(player), value: false);
                        }
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        GetEngine().StrategicMap.MapChangedRadius(mapField.HexX, mapField.HexY, L: mapField.HexLevel, radius: 1);
    }

    // Unit.PAS:1038
    public void PathOfLifeTerrainChange(MapField mapField, ref sbyte terrainType, in sbyte overlayType)
    {
        if (terrainType is not (int)TerrainType.Ice and not (int)TerrainType.Water && mapField.HexLevel == 0)
        {
            terrainType = (int)TerrainType.Grass;
        }
    }

    // Unit.PAS:1043
    public void PathOfDecayTerrainChange(MapField mapField, ref sbyte terrainType, in sbyte overlayType)
    {
        if (terrainType is not (int)TerrainType.Ice and not (int)TerrainType.Water && mapField.HexLevel == 0)
        {
            terrainType = (int)TerrainType.Wasteland;
        }
    }

    // Unit.PAS:1048
    public void PathOfFrostTerrainChange(MapField mapField, ref sbyte terrainType, in sbyte overlayType)
    {
        if (terrainType is ((int)TerrainType.Water) or ((int)TerrainType.UndergroundWater))
        {
            terrainType = terrainType == (int)TerrainType.Water ? (sbyte)(int)TerrainType.Ice : (sbyte)(int)TerrainType.UndergroundIce;
        }
        else
        {
            if (terrainType is (sbyte)TerrainType.Ice or (sbyte)TerrainType.UndergroundIce)
            {
                FrozenWaterHexSprite? ice = mapField.FindOwnedHexSprite<FrozenWaterHexSprite>();
                if (ice is not null)
                {
                    ice.DaysRemaining = 2;
                    ice.CasterPlayer = Player;
                }
            }
            else
            {
                if (terrainType is (sbyte)TerrainType.Grass or (sbyte)TerrainType.Desert or (sbyte)TerrainType.Steppe or (sbyte)TerrainType.Wasteland && mapField.HexLevel == 0)
                {
                    terrainType = (int)TerrainType.Snow;
                }
            }
        }
    }

    // Unit.PAS:1066. The original tests the stored terrain number, and -1 falls outside 6 and 13.
    public void PathOfFrostTerrainChanged(MapField mapField, sbyte originalTerrainType, sbyte originalOverlayType)
    {
        if (mapField.TerrainNumber is (sbyte)TerrainType.Ice or (sbyte)TerrainType.UndergroundIce && (byte)originalTerrainType is not (6 or 13))
        {
            FrozenWaterHexSprite? ice = mapField.FindOwnedHexSprite<FrozenWaterHexSprite>();
            if (ice is null)
            {
                ice = new FrozenWaterHexSprite(null) { Holder = CreationHolder() };
                _ = GetEngine().StrategicMap.PlaceHex(ice, mapField.HexX, mapField.HexY, L: mapField.HexLevel);
            }

            ice.DaysRemaining = 2;
            ice.CasterPlayer = Player;
        }
    }

    // Unit.PAS:1082
    public void UpdatePathOfFrost()
    {
        MapCoordinate coordinate47 = GetLocation();
        int hexX = coordinate47.X;
        int hexY = coordinate47.Y;
        int hexLevel = coordinate47.MapLevel;
        if (hexX > -1)
        {
            MapField field = GetEngine().StrategicMap.MapContainer.GetField(hexX, hexY, hexLevel);
            if (field.TerrainNumber is (sbyte)TerrainType.Ice or (sbyte)TerrainType.UndergroundIce)
            {
                FrozenWaterHexSprite? ice = field.FindOwnedHexSprite<FrozenWaterHexSprite>();
                if (ice is not null)
                {
                    ice.DaysRemaining = 2;
                    ice.CasterPlayer = Player;
                }
            }
        }
    }

    // Unit.PAS:1134
    public bool ConcealedOnMapField(MapField field)
    {
        bool result;
        if (!GetAbilityEnabled(AbilityId.Invisibility) && !field.GetConcealmentActive())
        {
            result = GetAbilityEnabled(AbilityId.UndergroundConcealment) && field.HexLevel != 0;
            if (field.OverlayType != OverlayType.DenseVegetation || !(GetAbilityEnabled(AbilityId.Concealment) || GetAbilityEnabled(AbilityId.ConcealmentEnchantment)))
            {
                // { Original terrain branches overwrite the underground concealment result. }
                switch ((short)field.TerrainNumber)
                {
                    case 1:
                        return GetAbilityEnabled(AbilityId.GrassConcealment);
                    case 3:
                        return GetAbilityEnabled(AbilityId.SnowConcealment);
                    case 2:
                        return GetAbilityEnabled(AbilityId.DesertConcealment);
                    case 5:
                        return GetAbilityEnabled(AbilityId.WastelandConcealment);
                    case 0:
                    case 10:
                        return GetAbilityEnabled(AbilityId.WaterConcealment);
                    case 4:
                        return GetAbilityEnabled(AbilityId.SteppeConcealment);
                    default:
                        break;
                }
            }
            else
            {
                return true;
            }
        }
        else
        {
            return true;
        }

        return result;
    }

    // Unit.PAS:1154
    public int ExecuteStormDamage(StormType storm, int distance)
    {
        MoveTypes moves = GetMoveTypes();
        bool doubleDamage = GetAbilityEnabled(AbilityId.Sailing);
        if (!doubleDamage && moves.Contains(MoveTypes.Flying))
        {
            MapCoordinate coordinate48 = GetLocation();
            int hexX = coordinate48.X;
            int hexY = coordinate48.Y;
            int hexLevel = coordinate48.MapLevel;
            if (hexX != -1)
            {
                MapField field = GetEngine().StrategicMap.MapContainer.GetField(hexX, hexY, hexLevel);
                int terrain = field.TerrainNumber;
                int overlay = field.OverlayType.ToOriginal();
                moves &= ~MoveTypes.Flying;
                int moveTypesToInt32 = (byte)moves;
                doubleDamage = MovementTables.Cost(moveTypesToInt32, terrain: terrain, overlay: overlay) == 0;
            }
        }

        int result;
        int attack;
        switch (storm)
        {
            case StormType.Ice:
                attack = 7;
                result = 5;
                break;
            case StormType.Lightning:
                attack = 8;
                result = 7;
                break;
            case StormType.Death:
                attack = 7;
                result = 4;
                break;
            case StormType.Holy:
                attack = 7;
                result = 5;
                break;
            case StormType.Fire:
                attack = 7;
                result = 5;
                break;
            case StormType.Pestilence:
                attack = 4;
                result = 3;
                break;
            case StormType.None:
            default:
                attack = 0;
                result = 0;
                break;
        }

        if (doubleDamage)
        {
            result *= 2;
        }

        result = ExecuteDamageRole(attack, damage: result, damageTypes: Army.StormDamageType[(int)storm].ToFlag());
        if (result > GetHitPoints())
        {
            result = GetHitPoints();
        }

        if (result > 0)
        {
            switch (storm)
            {
                case StormType.Death:
                    _ = ExecuteDamageEffects(DamageTypes.Death);
                    break;
                case StormType.Pestilence:
                    _ = ExecuteDamageEffects(DamageTypes.Poison);
                    break;
                case StormType.None:
                case StormType.Fire:
                case StormType.Holy:
                case StormType.Ice:
                case StormType.Lightning:
                default:
                    break;
            }
        }

        SetHitPoints((sbyte)(GetHitPoints() - result));
        return result;
    }

    // Unit.PAS:1198
    public int MovePointCost(int terrainType, int overlayType)
    {
        CreateMovePointTable(out MovePointTable table);
        return table[terrainType][overlayType - MovementTables.FirstOverlay];
    }

    // Unit.PAS:1238
    public void ResetEarthMasteryStoneSkin()
    {
        if (GetAbilityEnabled(AbilityId.StoneSkin))
        {
            if (GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.StoneSkin).Enchantment.Source == -2)
            {
                _ = RemoveAbility(AbilityId.StoneSkin);
            }
        }
    }

    // Unit.PAS:1246
    public void SetEarthMasteryStoneSkin()
    {
        if (GetUnitType() != UnitType.Machine && !GetAbilityEnabled(AbilityId.StoneSkin))
        {
            if (ExpandAbility(AbilityId.StoneSkin))
            {
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.StoneSkin).Enchantment.SetUpkeep(0);
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.StoneSkin).Enchantment.SetSource(PlayerId.FromOriginal(-2));
                Spell spell = GetEngine().GamePack.SpellControl[SpellId.StoneSkin];
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.StoneSkin).Enchantment.DispelResistance = ((UnitSpell)spell).UnitDispelResistance.TruncateToSByte();
            }
        }
    }

    // Unit.PAS:1259
    public void ResetFireMasteryProtection()
    {
        if (GetAbilityEnabled(AbilityId.FireProtectionEnchantment))
        {
            if (GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.FireProtectionEnchantment).Enchantment.Source == -2)
            {
                _ = RemoveAbility(AbilityId.FireProtectionEnchantment);
            }
        }
    }

    // Unit.PAS:1265
    public void SetFireMasteryProtection()
    {
        if (!GetAbilityEnabled(AbilityId.FireProtection) && !GetAbilityEnabled(AbilityId.FireProtectionEnchantment))
        {
            if (ExpandAbility(AbilityId.FireProtectionEnchantment))
            {
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.FireProtectionEnchantment).Enchantment.SetUpkeep(0);
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.FireProtectionEnchantment).Enchantment.SetSource(PlayerId.FromOriginal(-2));
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.FireProtectionEnchantment).Enchantment.DispelResistance = 7;
            }
        }
    }

    // Unit.PAS:1278
    public void ResetLifeMasteryBlessing()
    {
        if (GetAbilityEnabled(AbilityId.Blessed))
        {
            if (GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Blessed).Enchantment.Source == -2)
            {
                _ = RemoveAbility(AbilityId.Blessed);
            }
        }
    }

    // Unit.PAS:1284
    public void SetLifeMasteryBlessing()
    {
        if (!GetAbilityEnabled(AbilityId.Blessed))
        {
            if (ExpandAbility(AbilityId.Blessed))
            {
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Blessed).Enchantment.SetUpkeep(0);
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Blessed).Enchantment.SetSource(PlayerId.FromOriginal(-2));
                Spell spell = GetEngine().GamePack.SpellControl[SpellId.Bless];
                GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Blessed).Enchantment.DispelResistance = ((UnitSpell)spell).UnitDispelResistance.TruncateToSByte();
            }
        }
    }

    // Unit.PAS:1305
    public void ExecuteLifeMasteryFearRole()
    {
        bool condition = !GetAbilityEnabled(AbilityId.HolyFear);
        if (condition)
        {
            Alignment alignment = GetAlignment();
            condition = alignment is Alignment.Evil or Alignment.PureEvil;
        }

        if (condition && !GetAbilityEnabled(AbilityId.Fearless) && !GetAbilityEnabled(AbilityId.Leadership) && HitChance.HitRole(4 - GetResistance(), engine: GetEngine()))
        {
            if (ExpandAbility(AbilityId.HolyFear))
            {
                DurationAbilityData data = GetAbilityData<DurationAbilityData>(AbilityId.HolyFear);
                data.Source = 1;
                data.Duration = 0;
            }
        }
    }

    // Unit.PAS:1319
    public void ValidateLifeMastery()
    {
        sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(Player);
        if (player > 0)
        {
            if (!GetEngine().StrategicMap.Players.GetPlayers(player).MagicControl.ActiveEnchantments.Contains(PlayerEnchantmentTypes.LifeMastery))
            {
                ResetLifeMasteryBlessing();
            }

            if ((((byte)GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.EnemyEnchantments) & 16) == 0)
            {
                ResetLifeMasteryFear();
            }
        }
    }

    // Unit.PAS:1332
    public void ExecuteDeathMasteryCurseRole()
    {
        bool condition = !GetAbilityEnabled(AbilityId.Cursed);
        if (condition)
        {
            Alignment alignment = GetAlignment();
            condition = alignment is Alignment.PureGood or Alignment.Good;
        }

        if (condition && HitChance.HitRole(6 - GetResistance(), engine: GetEngine()))
        {
            if (ExpandAbility(AbilityId.Cursed))
            {
                DurationAbilityData data = GetAbilityData<DurationAbilityData>(AbilityId.Cursed);
                data.Source = 1;
            }
        }
    }

    // Unit.PAS:1344
    public void ValidateDeathMastery()
    {
        sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(Player);
        if (player > 0)
        {
            if ((((byte)GetEngine().StrategicMap.Players.GetPlayers(player).MagicControl.EnemyEnchantments) & 32) == 0)
            {
                if (GetAbilityEnabled(AbilityId.Cursed))
                {
                    if (GetAbilityData<DurationAbilityData>(AbilityId.Cursed).Source == 1)
                    {
                        _ = RemoveAbility(AbilityId.Cursed);
                    }
                }
            }
        }
    }

    // Unit.PAS:1391
    public int VisibilityRange()
    {
        int level = GetAbilityLevel(AbilityId.Vision);
        int result = level != 0 ? (level * 2) + 4 : 4;

        MapCoordinate coordinate49 = GetLocation();
        _ = coordinate49.X;
        _ = coordinate49.Y;
        int hexLevel = coordinate49.MapLevel;
        return (hexLevel != 0 && !GetAbilityEnabled(AbilityId.NightVision)) || (hexLevel == 0 && PlayerIdExtensions.ToOriginal(Player) > 0 && (((byte)GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.EnemyEnchantments) & 8) != 0)
            ? (result + 1) >>> 1
            : result;
    }

    // Unit.PAS:1404
    public int TrueVisionRange() => GetAbilityEnabled(AbilityId.TrueVision) ? VisibilityRange() : 1;

    // Unit.PAS:1428
    public bool CanPlace(int X, int Y, int L, PlayerId? player, UnitPlaceModes mode)
    {
        if (X >= 0 && Y >= 0 && X < GetEngine().StrategicMap.MapContainer.Width && Y < GetEngine().StrategicMap.MapContainer.Height)
        {
            // A field without a terrain yet passes -1 to the terrain test, as the original does (Unit.PAS:1428):
            // city defenders are placed on such fields in play.
            MapField field = GetEngine().StrategicMap.MapContainer.GetField(X, Y, L);
            sbyte fieldPlayer = (sbyte)PlayerIdExtensions.ToOriginal(field.GetPlayer());
            if (mode.Contains(UnitPlaceModes.NeglectEmptyPlayerLocation) || fieldPlayer == PlayerIdExtensions.ToOriginal(player) || fieldPlayer == -1 || player is null)
            {
                ArmyHexSprite? armyHexSprite = GetEngine().StrategicMap.MapContainer.GetField(X, Y, L).GetArmyHexSprite();
                return armyHexSprite is not null
                    ? !mode.Contains(UnitPlaceModes.CreateNewArmy) && (player is null || armyHexSprite.Army.Player == player) && armyHexSprite.Army.CanAddUnit(this)
                    : ValidTerrain(terrainType: field.TryGetTerrain(out TerrainType terrain) ? terrain.ToOriginal() : -1, overlayType: field.OverlayType.ToOriginal());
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

    /// <summary>Whether a hex that <see cref="Place"/> scans in this mode can take the unit.</summary>
    public bool CanPlaceNear(int X, int Y, int L, PlayerId? player, UnitPlaceModes mode)
    {
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while ((walk.Radius == 0 || mode.Contains(UnitPlaceModes.ScanArea)) && walk.Radius < PlaceScanRadius)
        {
            if (CanPlace(walk.X, walk.Y, L, player, mode))
            {
                return true;
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return false;
    }

    private const int PlaceScanRadius = 30;

    // Unit.PAS:1454
    public ArmyHexSprite? Place(int X, int Y, int L, PlayerId? player, UnitPlaceModes mode)
    {
        ThrowIfDisposed();
        ThrowIfRetired();
        ArmyHexSprite? result = null;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while (result is null && (walk.Radius == 0 || mode.Contains(UnitPlaceModes.ScanArea)) && walk.Radius < PlaceScanRadius)
        {
            if (CanPlace(walk.X, walk.Y, L, player, mode))
            {
                ArmyHexSprite? armyHexSprite = GetEngine().StrategicMap.MapContainer.GetField(walk.X, walk.Y, L).GetArmyHexSprite();
                if (armyHexSprite is null)
                {
                    armyHexSprite = new ArmyHexSprite(null) { Holder = CreationHolder() };
                    if (player is not null)
                    {
                        armyHexSprite.Army.SetPlayer(player);
                    }

                    if (!JoinNewArmy(armyHexSprite) || !GetEngine().StrategicMap.PlaceHex(armyHexSprite, walk.X, walk.Y, L))
                    {
                        // Detach before the sprite dispose. Army.Clear would otherwise retire the
                        // troop being placed, and a later scan hex could not take it.
                        if (ReferenceEquals(Owner, armyHexSprite.Army))
                        {
                            SetOwner(null);
                        }

                        armyHexSprite.Dispose();
                        armyHexSprite = null;
                    }

                    result = armyHexSprite;
                }
                else
                {
                    result = armyHexSprite.Army.AddUnit(this) ? armyHexSprite : null;
                }
            }

            if (result is null)
            {
                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }

        return result;
    }

    // An army that never got its hex takes no unit with it when it goes (deviations.md section 260).
    private bool JoinNewArmy(ArmyHexSprite armyHexSprite)
    {
        try
        {
            return armyHexSprite.Army.AddUnit(this);
        }
        catch
        {
            TeardownSequence leaving = new();
            if (Owner == armyHexSprite.Army)
            {
                leaving.Step("leave the new army", step: () => SetOwner(null));
            }

            leaving.Step("dispose the new army", step: armyHexSprite.Dispose);
            try
            {
                leaving.Finish();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            throw;
        }
    }

    // Unit.PAS:1486
    public void ValidateCrusader()
    {
        DurationAbilityData? data = FindAbilityData<DurationAbilityData>(AbilityId.Crusader);
        if (data is not null)
        {
            if (data.Duration <= 0)
            {
                Killed();
            }
        }
    }

    // Unit.PAS:1504
    public void Show(int X, int Y, in LockedSurface lockedSurface)
    {
        UnitShowInfo info = default;
        info.Direction = 3;
        info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank;
        info.Animation = UnitAnimation.StandStill;
        info.Frame = 0;
        info.Looped = false;
        _ = Show(X, Y, lockedSurface, info);
    }

    // Unit.PAS:1610
    public void ShowFace(in Rect R, in LockedSurface lockedSurface)
    {
        LibraryImage? image = GetFace();
        image?.ShowStretched(R, lockedSurface);

        if (GetAbilityEnabled(AbilityId.Animated))
        {
            if (FindEngine()?.StrategicMapOrNull is not null)
            {
                ImageDraw.Optional(GetEngine().GamePack.GeneralImages, index: 45)?.ShowStretched(R, lockedSurface);
            }
        }
    }

    // Unit.PAS:1623
    public int ExecuteDamageRole(int attack, int damage, DamageTypes damageTypes)
    {
        int result = 0;
        DamageTypes active = damageTypes & ~GetImmunityTypes();
        if (active != DamageTypes.None)
        {
            int attackDefense = attack - GetDefense();
            result = AbilityRules.ExecuteDamageRole(damage, attackDefense: attackDefense, engine: GetEngine());
            if ((active & ~GetProtectionTypes()) == DamageTypes.None)
            {
                return (result + 1) / 2;
            }
        }

        return result;
    }

    // Unit.PAS:1635
    public bool ExecuteResistanceRole(int attack, DamageType damageType)
    {
        if (!GetImmunityTypes().Contains(damageType.ToFlag()))
        {
            if (GetProtectionTypes().Contains(damageType.ToFlag()))
            {
                attack -= 2;
            }

            return HitChance.HitRole(attack - GetResistance(), engine: GetEngine());
        }
        else
        {
            return false;
        }
    }

    // Unit.PAS:1644
    public DamageTypes ExecuteDamageEffectsRole(DamageTypes damageTypes)
    {
        DamageTypes result = DamageTypes.None;
        DamageTypes active = damageTypes & ~GetImmunityTypes();
        if (active != DamageTypes.None)
        {
            int resistance = GetResistance();
            DamageTypes protection = GetProtectionTypes();
            int effectiveResistance;
            if (active.Contains(DamageTypes.Fire) && !GetAbilityEnabled(AbilityId.FireImmunity))
            {
                effectiveResistance = protection.Contains(DamageTypes.Fire) ? resistance + 2 : GetResistance();

                if (HitChance.HitRole(4 - effectiveResistance, engine: GetEngine()))
                {
                    result |= DamageTypes.Fire;
                }
            }

            if (active.Contains(DamageTypes.Lightning) && GetUnitType() != UnitType.Machine && !GetAbilityEnabled(AbilityId.LightningImmunity))
            {
                effectiveResistance = protection.Contains(DamageTypes.Lightning) ? resistance + 2 : GetResistance();

                if (HitChance.HitRole(6 - effectiveResistance, engine: GetEngine()))
                {
                    result |= DamageTypes.Lightning;
                }
            }

            if (active.Contains(DamageTypes.Poison) && !GetAbilityEnabled(AbilityId.PoisonImmunity))
            {
                effectiveResistance = protection.Contains(DamageTypes.Poison) ? resistance + 2 : GetResistance();

                if (HitChance.HitRole(3 - effectiveResistance, engine: GetEngine()))
                {
                    result |= DamageTypes.Poison;
                }
            }

            if (active.Contains(DamageTypes.Death) && !GetAbilityEnabled(AbilityId.DeathImmunity))
            {
                effectiveResistance = protection.Contains(DamageTypes.Death) ? resistance + 2 : GetResistance();

                if (HitChance.HitRole(4 - effectiveResistance, engine: GetEngine()))
                {
                    result |= DamageTypes.Death;
                }
            }

            if (active.Contains(DamageTypes.Holy) && !GetAbilityEnabled(AbilityId.HolyImmunity))
            {
                effectiveResistance = protection.Contains(DamageTypes.Holy) ? resistance + 2 : GetResistance();

                if (HitChance.HitRole(3 - effectiveResistance, engine: GetEngine()) && GetUnitType() != UnitType.Machine)
                {
                    result |= DamageTypes.Holy;
                }
            }

            if (active.Contains(DamageTypes.Cold) && !GetAbilityEnabled(AbilityId.ColdImmunity))
            {
                effectiveResistance = protection.Contains(DamageTypes.Cold) ? resistance + 2 : GetResistance();

                if (HitChance.HitRole(2 - effectiveResistance, engine: GetEngine()))
                {
                    result |= DamageTypes.Cold;
                }
            }
        }

        return result;
    }

    // Unit.PAS:1699
    public DamageTypes ExecuteDamageEffects(DamageTypes damageTypes)
    {
        DamageTypes result = DamageTypes.None;
        DamageTypes active = damageTypes & ~GetImmunityTypes();
        // { Preserve EBX allocation and byte membership tests. }
        if (active != DamageTypes.None)
        {
            if (active.Contains(DamageTypes.Poison) && ExpandAbility(AbilityId.Poisoned))
            {
                result |= DamageTypes.Poison;
            }

            if (active.Contains(DamageTypes.Death) && ExpandAbility(AbilityId.Cursed))
            {
                result |= DamageTypes.Death;
            }

            if (active.Contains(DamageTypes.Holy) && ExpandAbility(AbilityId.Vertigo))
            {
                result |= DamageTypes.Holy;
            }
        }

        return result;
    }

    // Unit.PAS:1747
    public DamageType OptimalDamageType(DamageTypes damageTypes)
    {
        DamageType result = DamageType.NonSpecific;
        DamageTypes active = damageTypes & ~GetImmunityTypes();
        if (active != DamageTypes.None)
        {
            DamageTypes protection = GetProtectionTypes();
            if (protection == DamageTypes.None || (active & ~protection) == DamageTypes.None)
            {
                while (!active.Contains(result.ToFlag()))
                {
                    result = (DamageType)((int)result - 1);
                }
            }
            else
            {
                while (!active.Contains(result.ToFlag()) || protection.Contains(result.ToFlag()))
                {
                    result = (DamageType)((int)result - 1);
                }
            }
        }

        return result;
    }

    // Unit.PAS:1899
    public bool Disband()
    {
        if (CanDisband().Allowed && !GetEngine().StrategicMap.Players.GetPlayers(Player).GetBusy())
        {
            // The initializer below sets it.
            TokenControl eventValueControl = null!;
            DisbandUnitTokenEvent eventValue = RefCountedInitialization.Run(
                () => new DisbandUnitTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.UnitId = UnitId;
                    built.Player = Player;
                    eventValueControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(Player);
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
            return true;
        }
        else
        {
            return false;
        }
    }

    // The producer ExecuteLifeMasteryFearRole writes the source marker on duration data.
    public void ResetLifeMasteryFear()
    {
        if (GetAbilityEnabled(AbilityId.HolyFear) && GetAbilityData<DurationAbilityData>(AbilityId.HolyFear).Source == 1)
        {
            _ = RemoveAbility(AbilityId.HolyFear);
        }
    }

    public virtual bool GetAbilitySet(AbilityId index) => (uint)index.Value < (uint)AbilityCount && (AbilityBits[index.Value >> 3] & (1 << (index.Value & 7))) != 0;

    public override bool RemoveAbility(AbilityId ability)
    {
        ThrowIfDisposed();
        using OperationPin pin = PinOperation();
        _ = AddRef();
        bool result = base.RemoveAbility(ability);
        _ = Release();
        return result;
    }

    // Unit.PAS:713. TP2AbilityCalls is a layout view, not an instance type.
    public void ListAbilityInfo(DelphiStringCollection names, DelphiStringCollection? types, DelphiStringCollection? sources)
    {
        names.Clear();
        sources?.Clear();
        for (int i = 0; i < GetAbilityCount(); i++)
        {
            if (!GetAbilitySet(AbilityId.FromInt32(i)))
            {
                continue;
            }

            // The troop has the ability, so one of its owners holds it.
            AbilityOwner owner = GetAbilityOwner(AbilityId.FromInt32(i))!;
            Ability ability = GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(i)];
            string name = ability.GetName(owner);
            if (!IsEmpty(name))
            {
                _ = names.AddObject(name, item: IntToObject(i));
            }

            _ = (types?.AddObject(AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.AbilityTypeTexts[(int)ability.GetAbilityType()]), item: IntToObject(i)));
            string source = ability.GetSourceName(owner);
            _ = (sources?.AddObject(source, item: IntToObject(i)));
        }
    }

    // Unit.PAS:1715. Native hard casts retain identity across the intermediate local type.
    public DamageTypes ExecuteCombatDamageEffects(Battle combat, DamageTypes damageTypes)
    {
        DamageTypes result = default;
        DamageTypes active = damageTypes & ~GetImmunityTypes();
        if (active == default)
        {
            return result;
        }

        if (active.Contains(DamageTypes.Fire) && ExpandAbility(AbilityId.Burning))
        {
            _ = RemoveAbility(AbilityId.Frozen);
            result |= DamageTypes.Fire;
        }
        if (active.Contains(DamageTypes.Cold) && ExpandAbility(AbilityId.Frozen))
        {
            UnitEnchantmentAbilityData? data = FindAbilityData<UnitEnchantmentAbilityData>(AbilityId.Frozen);
            data?.EnchantmentPlayerIndex = PlayerId.FromOriginal((sbyte)combat.CombatData.CurrentPlayer);

            _ = RemoveAbility(AbilityId.Burning);
            result |= DamageTypes.Cold;
        }
        if (active.Contains(DamageTypes.Lightning) && ExpandAbility(AbilityId.Stunned))
        {
            DurationAbilityData? data = FindAbilityData<DurationAbilityData>(AbilityId.Stunned);
            data?.PlayerIndex = PlayerId.FromInt32(combat.CombatData.CurrentPlayer);

            result |= DamageTypes.Lightning;
        }
        if (active.Contains(DamageTypes.Poison) && ExpandAbility(AbilityId.Poisoned))
        {
            result |= DamageTypes.Poison;
        }

        if (active.Contains(DamageTypes.Death) && ExpandAbility(AbilityId.Cursed))
        {
            result |= DamageTypes.Death;
        }

        if (active.Contains(DamageTypes.Holy) && ExpandAbility(AbilityId.Vertigo))
        {
            result |= DamageTypes.Holy;
        }

        return result;
    }

    public void UpdateOffensiveStrength()
    {
        AbilityTypeList abilities = GetEngine().GamePack.AbilityControl.AbilitiesByType[(int)AbilityType.Combat];
        MaxOffensiveStrength = 0;
        Array.Clear(_offensiveStrength);
        for (int i = abilities.Count - 1; i >= 0; i--)
        {
            Ability ability = abilities.GetAbility(i);
            if (!GetAbilityEnabled(ability.AbilityId))
            {
                continue;
            }

            int strength = 0;
            DamageTypes types = default;
            ability.GetOffensiveStrength(this, ref strength, ref types);
            if (strength > 255)
            {
                strength = 255;
            }

            if (types == default)
            {
                Assert(false, message: $"Ability: {ability.GetName(null)}", file: @"D:\AoWDev\AoWE\inc\Unit.PAS", line: 0xE2B4);
            }

            if (types == default)
            {
                continue;
            }

            if (MaxOffensiveStrength < strength)
            {
                MaxOffensiveStrength = strength.TruncateToByte();
            }

            for (int kind = (int)DamageType.Fire; kind <= (int)DamageType.NonSpecific; kind++)
            {
                if (types.Contains(((DamageType)kind).ToFlag()) && _offensiveStrength[kind] < strength)
                {
                    _offensiveStrength[kind] = (byte)strength;
                }
            }
        }
    }

    internal static int UnitStrikeDamageValue(Troop source, Troop target)
    {
        GamePack gamePack = source.GetEngine().GamePack;
        gamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike).MeleeRound.CalculateFreeUnitSwing(source, defender: target);
        return gamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike).MeleeRound.GetAttackerDamageValue();
    }

    public enum Morale : byte
    {
        Terrible = 0, Poor = 1, Ok = 2, Good = 3, High = 4
    }
}

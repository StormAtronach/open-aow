// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Events;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Magic;

// next ID, update count, active types, enchantments, double-mana counters, changed events
public sealed class GlobalMagicControl : EngineObject
{

    // Spells.PAS:2673
    public GlobalMagicControl(CustomNode? owner) : base(owner)
    {
        Enchantments = new GlobalEnchantmentList(null) { Holder = CreationHolder() };
        NextEnchantmentId = 1;
    }

    public int NextEnchantmentId { get; set; }

    private int _updateCount;

    public GlobalEnchantmentTypes ActiveEnchantments { get; set; }
    public GlobalEnchantmentList Enchantments { get; internal set; }

    public int[] DoubleSphereManaCount { get; } = new int[9];

    public event EventHandler? Changed;

    // Spells.PAS:2675
    public override void Dispose()
    {
        base.Dispose();
        Enchantments.Dispose();
        Changed = null;
    }

    // Spells.PAS:2677
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Enchantments", Enchantments);
        NextEnchantmentId = persister.Int32("NextEnchantmentId", NextEnchantmentId);
        if (NextEnchantmentId == 0 && persister.Loading && !persister.EmulatesOriginalBugs())
        {
            // 38 stock maps store no counter, and 0 is the id of an enchantment without one (deviations.md section 276).
            NextEnchantmentId = 1;
        }

        persister.Int32Array(name: "DoubleSphereManaCount", values: DoubleSphereManaCount);
        UpdateActiveEnchantments();
    }

    // Spells.PAS:2690
    protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
    {
        base.ForEachForward(notice, visit: visit, runAfterChildren: runAfterChildren);
        visit(Enchantments);
    }

    // Spells.PAS:2679
    public void IncrementDoubleSphereManaCount(MagicSphere sphere) => DoubleSphereManaCount[(int)sphere] += 1;

    // Spells.PAS:2681
    public void DecrementDoubleSphereManaCount(MagicSphere sphere) => DoubleSphereManaCount[(int)sphere] -= 1;

    // Spells.PAS:2683
    public bool GetSphereManaDoubled(MagicSphere sphere) => DoubleSphereManaCount[(int)sphere] != 0;

    // Spells.PAS:2685
    public void OutOfMana(PlayerId? player, int mana)
    {
        int index = 0;
        while (index != -1 && mana > 0 && Enchantments.GetCount() != 0)
        {
            index = GateSwitches.EmulateOriginalBugs ? OriginalOutOfManaIndex(player) : CheapestPaidEnchantmentIndex(player);

            if (index != -1)
            {
                GlobalEnchantment enchantment = Enchantments.GetEnchantments(index);
                int upkeep = enchantment.GetUpkeep();
                mana -= upkeep;
                PlayerMagicEventLog log = RefCountedInitialization.Run(
                    () => new PlayerMagicEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.Player = player;
                        built.Mode = PlayerMagicEventLog.EventMode.OutOfMana;
                        built.EnchantmentName = Enchantments.GetEnchantments(index).GetName();
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => EventLog.DistributeEventLog(log, execute: false));
                bool deactivated = enchantment.Deactivate(PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(player)));
                // Non-owned enchantments are disposed by their host inside Deactivate.
                if (enchantment.EnchantmentMode.Contains(GlobalEnchantmentModes.Owned) && enchantment.Owner is null)
                {
                    enchantment.Dispose();
                }

                // A receding flood stays in the list with no upkeep, and Deactivate then returns false.
                // The original picks it for ever. The freeze is not emulated (deviations.md section 123).
                if (upkeep == 0 && !deactivated)
                {
                    break;
                }
            }
        }
    }

    // The original starts from the last enchantment of the world, whoever owns it, and keeps it when the
    // player has no cheaper one (deviations.md section 123).
    private int OriginalOutOfManaIndex(PlayerId? player)
    {
        int index = Enchantments.GetCount() - 1;
        for (int i = index; i >= 0; i--)
        {
            GlobalEnchantment enchantment = Enchantments.GetEnchantments(i);
            if (enchantment.PlayerIndex == player && enchantment.GetUpkeep() < Enchantments.GetEnchantments(index).GetUpkeep())
            {
                index = i;
            }
        }

        return index;
    }

    // The player's own enchantment with the lowest upkeep, the last one among equals, or -1. One without
    // upkeep, such as a flood that recedes, covers no deficit and stays.
    private int CheapestPaidEnchantmentIndex(PlayerId? player)
    {
        int index = -1;
        int lowestUpkeep = 0;
        for (int i = Enchantments.GetCount() - 1; i >= 0; i--)
        {
            GlobalEnchantment enchantment = Enchantments.GetEnchantments(i);
            int upkeep = enchantment.GetUpkeep();
            if (enchantment.PlayerIndex == player && upkeep > 0 && (index == -1 || upkeep < lowestUpkeep))
            {
                index = i;
                lowestUpkeep = upkeep;
            }
        }

        return index;
    }

    // Spells.PAS:2688
    public void RemovePlayerEnchantments(PlayerId? player)
    {
        for (int i = Enchantments.GetCount() - 1; i >= 0; i--)
        {
            if (player == Enchantments.GetEnchantments(i).PlayerIndex)
            {
                _ = Enchantments.GetEnchantments(i).Remove(PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(player)));
            }
        }
    }

    // Spells.PAS:2692
    public HeldLock BeginUpdate()
    {
        _updateCount += 1;
        return new HeldLock("global magic control update", release: EndUpdate);
    }

    // Spells.PAS:2694
    public void EndUpdate()
    {
        _updateCount -= 1;
        if (_updateCount == 0)
        {
            Update();
        }
    }

    // Spells.PAS:2696
    public void TriggerChangedEvent()
    {
        if (_updateCount == 0)
        {
            EventHandler? handlers = Changed;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(Changed));
            handlers?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // Spells.PAS:2698
    public void Update()
    {
        UpdateActiveEnchantments();
        EventHandler? handlers = Changed;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(Changed));
        handlers?.Invoke(this, e: EventArgs.Empty);
    }

    // Spells.PAS:2700
    public int GetEnchantmentUpkeep(PlayerId? player) => Enchantments.Sum(enchantment => player == enchantment.PlayerIndex ? enchantment.GetUpkeep() : 0);

    // Spells.PAS:2702
    public void UpdateActiveEnchantments()
    {
        ActiveEnchantments = GlobalEnchantmentTypes.None;
        for (int i = Enchantments.GetCount() - 1; i >= 0; i--)
        {
            GlobalEnchantment enchantments = Enchantments.GetEnchantments(i);
            ActiveEnchantments |= enchantments.EnchantmentType.ToFlag();
        }
    }

    // Spells.PAS:2704
    public int IndexOfId(int id) => Enchantments.FindLastIndex(id, match: static (sought, enchantment) => sought == enchantment.EnchantmentId);

    // Spells.PAS:2706
    public bool ValidateEnchantmentId(GlobalEnchantment enchantment)
    {
        int id = enchantment.EnchantmentId;
        if (id > 0)
        {
            enchantment.EnchantmentId = 0;
            if (IndexOfId(id) != -1)
            {
                id = 0;
            }
        }

        if (id <= 0)
        {
            id = NextEnchantmentId;
            NextEnchantmentId += 1;
            if (NextEnchantmentId > 268435455)
            {
                NextEnchantmentId = 1;
            }

            while (IndexOfId(id) != -1)
            {
                id = NextEnchantmentId;
                NextEnchantmentId += 1;
                if (NextEnchantmentId > 268435455)
                {
                    NextEnchantmentId = 1;
                }
            }
        }

        enchantment.EnchantmentId = id;
        return true;
    }

    // Spells.PAS:2708
    public ChangeGlobalMagicTokenEvent CreateChangeMagicTokenEvent()
        => RefCountedInitialization.Run(
            () => new ChangeGlobalMagicTokenEvent(null),
            initialize: built => built.Holder = CreationHolder());

    // Spells.PAS:2710
    public bool ExecuteDispelEnchantment(PlayerId? player, int enchantmentId)
    {
        int index = IndexOfId(enchantmentId);
        return index != -1 && Enchantments.GetEnchantments(index).Dispel(PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(player)));
    }

    // Spells.PAS:2712
    public bool DispelEnchantment(PlayerId? player, GlobalEnchantment enchantment)
    {
        if (!GetEngine().StrategicMap.Players.GetPlayers(player).GetBusy() && IndexOfId(enchantment.EnchantmentId) != -1)
        {
            string reason = "";
            if (enchantment.CanDispel(player, ref reason))
            {
                // The initializer below sets it.
                TokenControl eventControl = null!;
                ChangeGlobalMagicTokenEvent eventValue = RefCountedInitialization.Run(
                    CreateChangeMagicTokenEvent,
                    initialize: built =>
                    {
                        built.Mode = ChangeGlobalMagicTokenEventMode.DispelEnchantment;
                        built.EnchantmentId = enchantment.EnchantmentId;
                        built.PlayerIndex = PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(player));
                        eventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(player);
                    });
                RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventControl.AddEvent(eventValue));
                return true;
            }
            else
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                if (player == strategicMap.SeatedPlayer)
                {
                    strategicMap.ShowWarning(reason);
                }

                return false;
            }
        }
        else
        {
            return false;
        }
    }

    // Spells.PAS:2714
    public bool ExecuteRemoveEnchantment(PlayerId? player, int enchantmentId)
    {
        int index = IndexOfId(enchantmentId);
        return index != -1 && Enchantments.GetEnchantments(index).Remove(PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(player)));
    }

    // Spells.PAS:2716
    public bool RemoveEnchantment(PlayerId? player, GlobalEnchantment enchantment)
    {
        if (!GetEngine().StrategicMap.Players.GetPlayers(player).GetBusy() && IndexOfId(enchantment.EnchantmentId) != -1)
        {
            string reason = "";
            if (enchantment.CanRemove(player, ref reason))
            {
                // The initializer below sets it.
                TokenControl eventControl = null!;
                ChangeGlobalMagicTokenEvent eventValue = RefCountedInitialization.Run(
                    CreateChangeMagicTokenEvent,
                    initialize: built =>
                    {
                        built.Mode = ChangeGlobalMagicTokenEventMode.RemoveEnchantment;
                        built.EnchantmentId = enchantment.EnchantmentId;
                        built.PlayerIndex = PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(player));
                        eventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(player);
                    });
                RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventControl.AddEvent(eventValue));
                return true;
            }
            else
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                if (player == strategicMap.SeatedPlayer)
                {
                    strategicMap.ShowWarning(reason);
                }

                return false;
            }
        }
        else
        {
            return false;
        }
    }
}

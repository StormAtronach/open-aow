// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine;

using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;

using Aow.Rtl;

using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Units;

// Changed. UpdateCount. HeroChanged. Heroes
public sealed class HeroControl : EngineObject, IEngineAttachment, IMapRelease
{
    // Hero.PAS:2413
    public HeroControl(CustomNode? owner) : base(owner) => _heroes = new HeroList(null) { Holder = CreationHolder() };

    public event EventHandler? Changed;

    private int _updateCount;

    public event EventHandler<HeroEventArgs>? HeroChanged;

    [SuppressMessage("Style", "IDE0032:Use auto property", Justification = "Construction snapshots record this field, and an auto property changes the recorded name.")]
    private readonly HeroList _heroes;

    internal HeroList Heroes => _heroes;

    // The stored hero order of a load. ApplyStoredLoad writes it after activation.
    private int[]? _pendingHeroOrder;

    // Hero.PAS:2421
    public override void Dispose()
    {
        BeginUpdate().KeepRaised();
        for (int i = _heroes.GetCount() - 1; i >= 0; i--)
        {
            Hero hero = _heroes[i];
            UnregisterHero(hero);
            // An army, a battle, or a holder pin still ends this hero. The control list is not a holder.
            // Retire leaves the dispose to the last open operation pin.
            if (!hero.IsDisposed && !HeroList.HasLiveHolder(hero, listBeingCleared: _heroes))
            {
                hero.RetireForLeavePlay();
            }
        }

        _heroes.Dispose();
        HeroChanged = null;
        Changed = null;
        base.Dispose();
    }

    // Hero.PAS:2435
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Heroes", objectValue: _heroes);
        // Hero.PAS:2440. AoWEPACK.dpl 0x5578A364 masks [smRead, smSetupCompare, smCompare] (0x61), so the translate stream sets Registered too.
        if (persister.Loading || persister.Translating())
        {
            for (int i = _heroes.GetCount() - 1; i >= 0; i--)
            {
                _heroes.GetHero(i).Registered = true;
            }
        }

        int[] heroIds = new int[_heroes.GetCount()];
        for (int index = 0; index < heroIds.Length; index++)
        {
            heroIds[index] = _heroes[index].UnitId;
        }

        _pendingHeroOrder = persister.PortIdList("HeroOrder", liveIds: heroIds);
    }

    /// <summary>Moves the stored hero ids to the front. An absent list leaves the live order.</summary>
    internal void ApplyStoredLoad()
    {
        int[]? order = _pendingHeroOrder;
        _pendingHeroOrder = null;
        if (order is null)
        {
            return;
        }

        StoredOrder.MoveToFront(
            count: _heroes.GetCount(),
            idAt: index => _heroes[index].UnitId,
            move: _heroes.MoveChild,
            storedIds: order);
    }

    /// <summary>Stages a stored hero order for a reorder test.</summary>
    internal void StageStoredLoad(int[] heroOrder) => _pendingHeroOrder = heroOrder;

    // Hero.PAS:2567
    public void AttachToEngineAfterChildren(GameEngine engine)
    {
        ValidateLibraryHeroes();
        Activate();
    }

    // Hero.PAS:2573
    public void ReleaseMapAfterChildren() => Deactivate();

    // Hero.PAS:2567. Every notice but the attach and the map release goes on to the heroes no
    // army or structure owns, from the last down, after this control's own handling.
    protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
    {
        runAfterChildren();
        if (notice == IEngineAttachment.AttachToEngineNotice || notice == IMapRelease.ReleaseMapNotice)
        {
            return;
        }

        for (int i = _heroes.GetCount() - 1; i >= 0; i--)
        {
            if (_heroes[i].Owner is null)
            {
                visit(_heroes[i]);
            }
        }
    }

    // Hero.PAS:2432
    public void NotifyChanged()
    {
        if (_updateCount == 0)
        {
            EventHandler? handlers = Changed;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(Changed));
            handlers?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // Hero.PAS:2444
    public HeldLock BeginUpdate()
    {
        _updateCount += 1;
        return new HeldLock("hero control update", release: EndUpdate);
    }

    // Hero.PAS:2447
    private void EndUpdate()
    {
        _updateCount -= 1;
        if (_updateCount == 0)
        {
            NotifyChanged();
        }
    }

    // Hero.PAS:2450
    public void UpdateLibraryHeroes()
    {
        using HeldLock update = BeginUpdate();
        for (int i = _heroes.GetCount() - 1; i >= 0; i--)
        {
            _heroes[i].UpdateFromLibrary();
        }
    }

    // Hero.PAS:2458
    public Hero this[int index] => _heroes[index];

    // Hero.PAS:2461
    public int GetCount() => _heroes.GetCount();

    internal EngineObject? GetRawChild(int index) => _heroes.GetChild(index);

    // Hero.PAS:2464
    public Hero? FindId(int id) => _heroes.FindHero(id);

    // Hero.PAS:2467
    public int IndexOf(Hero hero) => _heroes.IndexOfChild(hero);

    // Hero.PAS:2470
    public int IndexOfLibrary(string libraryName, int libraryId)
        => _heroes.FindLastIndex((libraryName, libraryId), match: static (sought, hero) =>
            hero.LibraryId == sought.libraryId && CompareText(hero.GetLibraryName(), sought.libraryName) == 0);

    // Hero.PAS:2483
    public void ValidateLibraryHeroes()
    {
        for (int i = _heroes.GetCount() - 1; i >= 0; i--)
        {
            Hero hero = _heroes[i];
            if (hero is not null && hero.LibraryId != -1 && GetEngine().GamePack.HeroLibraries.FindHero(hero.LibraryName, hero.LibraryId) is null)
            {
                if (hero.Owner is null)
                {
                    hero.Dispose();
                }
                else
                {
                    hero.LibraryId = -1;
                }
            }
        }
    }

    // Hero.PAS:2495
    public void Activate()
    {
        for (int i = _heroes.GetCount() - 1; i >= 0; i--)
        {
            Hero hero = _heroes[i];
            if (!hero.UnitStatus.Contains(UnitStatuses.Activated) && hero.Owner is null)
            {
                hero.Activate();
            }
        }
    }

    // Hero.PAS:2505
    public void Deactivate()
    {
        for (int i = _heroes.GetCount() - 1; i >= 0; i--)
        {
            Hero hero = _heroes[i];
            if (hero.UnitStatus.Contains(UnitStatuses.Activated) && hero.Owner is null)
            {
                hero.Deactivate();
            }
        }
    }

    // Hero.PAS:2515
    public bool RegisterHero(Hero hero)
    {
        if (!hero.Registered)
        {
            hero.Registered = true;
            _ = _heroes.AddChild(hero);
            NotifyChanged();
            return true;
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:2522
    public void UnregisterHero(Hero hero)
    {
        if (hero.Registered)
        {
            hero.Registered = false;
            _ = _heroes.RemoveChild(hero);
            NotifyChanged();
        }
    }

    // Hero.PAS:2528
    public void NotifyHeroChanged(Hero hero)
    {
        if (!GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            EventHandler<HeroEventArgs>? handlers = HeroChanged;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(HeroChanged));
            handlers?.Invoke(this, e: new HeroEventArgs(hero));
        }
    }

    // Hero.PAS:2531
    public int GetAverageFreeHeroLevel()
    {
        int result = 0;
        int count = 0;
        for (int i = _heroes.Count - 1; i >= 0; i--)
        {
            Hero hero = _heroes[i];
            if (!hero.HeroStatus.Contains(HeroStatuses.Died) && PlayerIdExtensions.ToOriginal(hero.Player) <= 0)
            {
                result += hero.GetLevel();
                count += 1;
            }
        }

        return count != 0 ? result / count : 0;
    }

    // Hero.PAS:2545
    public int GetMinFreeHeroLevel()
        => _heroes.Where(static hero => !hero.HeroStatus.Contains(HeroStatuses.Died) && PlayerIdExtensions.ToOriginal(hero.Player) <= 0)
            .Select(static hero => hero.GetLevel())
            .Prepend(30)
            .Min();

    // Hero.PAS:2557
    public void ListDeadHeroes(HeroList list)
    {
        for (int i = _heroes.Count - 1; i >= 0; i--)
        {
            Hero hero = _heroes[i];
            if (hero.HeroStatus.Contains(HeroStatuses.Died))
            {
                _ = list.AddChild(hero);
            }
        }
    }
}

// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;
using Aow.Rtl;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Units;

// The original's THeroLibrary derives from THeroList. The port's library holds its heroes as
// references in its node children and reads them through Heroes.
public sealed class HeroLibrary(CustomNode? owner) : Engine.Nodes.ReferenceNode(owner), IChildList<Hero>, IHeroHolder
{
    /// <summary>The heroes of this library, in their stored order.</summary>
    public HeroCollection Heroes => new(this);

    Hero IOwner<Hero>.this[int index] => Heroes[index];

    // A library takes heroes only.
    protected sealed override bool AcceptsChild(EngineObject child) => child is Hero;

    int IChildSink<Hero>.AddChild(Hero child) => AddChild(child);

    // Templates end with the library. Release no longer disposes them.
    public override void Clear()
    {
        while (Count > 0)
        {
            EngineObject? child = GetChild(Count - 1);
            if (child is Hero hero && !hero.IsDisposed && !HeroList.HasLiveHolder(hero, listBeingCleared: this))
            {
                hero.RetireForLeavePlay();
            }

            if (Count > 0 && ReferenceEquals(GetChild(Count - 1), child))
            {
                // A disposed hero stays on this library. Release rejects a disposed troop.
                _ = child is Hero { IsDisposed: true } ? DropChild(child) : RemoveChild(child);
            }
        }
    }

    public string LibraryName { get; set; } = "";

    private int _nextLibraryId;

    // Hero.PAS:2639
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        LibraryName = persister.String("LibraryName", value: LibraryName);
        _nextLibraryId = persister.Int32("NextLibraryId", value: _nextLibraryId);
    }

    // Hero.PAS:2592
    public override int AddChild(EngineObject? child)
    {
        CheckChild(child);
        // CheckChild refuses a non-hero. The cast names the child the library id is written on.
        // The library takes a hero, never an empty slot.
        Hero hero = (Hero)child!;
        // { Original checks unit IDs rather than library IDs for a collision. }
        if (hero.LibraryId == 0 || Heroes.FindHero(hero.LibraryId) is not null)
        {
            hero.LibraryId = CreateUniqueLibraryId();
        }

        // The library takes its reference before it stores the hero, so a stored hero always holds
        // it. The original stored first. After the reference only the store runs, and its check
        // repeats the one above.
        if (child!.AddRef() == -1)
        {
            throw new NotSupportedException("EObject doesn't support ReferenceCounting");
        }

        _ = AppendChild(child);
        return Heroes.Count - 1;
    }

    // Hero.PAS:2580
    public int CreateUniqueLibraryId()
    {
        do
        {
            _nextLibraryId += 1;
            if (_nextLibraryId > 268435455)
            {
                _nextLibraryId = 0;
            }
        }
        while (Heroes.FindIndex(_nextLibraryId, match: static (sought, hero) => hero.LibraryId == sought) >= 0);
        return _nextLibraryId;
    }

    // Hero.PAS:2602
    public Hero CreateHero()
    {
        Hero hero = new(null) { Holder = CreationHolder() };
        hero.SetHeroResourceIndex(0);
        hero.LibraryId = CreateUniqueLibraryId();
        hero.LibraryName = LibraryName;
        hero.SetOwner(this);
        hero.EndCreationHold();
        return hero;
    }

    // Hero.PAS:2614
    public string GetName()
    {
        string result = LibraryName;
        return IsEmpty(result) ? AbilityRules.TranslateResourceString(GetEngine(), S: GameText.SystemText) : result;
    }

    // Hero.PAS:2620
    public Hero? FindLibraryId(int id) => Heroes.FindLast(hero => id == hero.LibraryId);

    // Hero.PAS:2633
    public void LoadFromFile(string fileName, ICollection<DroppedObject>? dropped = null) => GetEngine().ReadFromFile(fileName, this, progress: null, profile: GameProfile.HeroList, dropped: dropped);

    // Hero.PAS:2636
    public void SaveToFile(string fileName) => GetEngine().WriteToFile(fileName, this, progress: null, profile: GameProfile.HeroList);

    Hero IReadOnlyList<Hero>.this[int index] => Heroes[index];
}

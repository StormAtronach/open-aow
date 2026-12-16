#nullable disable warnings
// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Magic.Abilities;

// ID, owner name, status, references, library ID, library name, value, name, type, spell ID,
// description, graphics index, hidden, availability, attack, defense, damage, resistance
public sealed class Item : AbilityOwner, IOwned<ItemOwner>, IOwnedSink<ItemOwner>, IEditorDropTarget
{
    [SuppressMessage("Style", "IDE0290", Justification = "LibraryId is stored after the base constructor. AddChild during that constructor reads LibraryId and stamps an id when the id is not positive, and the constructor then stores -1.")]
    public Item(CustomNode? owner) : base(owner)
    {
        _itemGraphicsIndex = -1;
        _description = [];
        LibraryId = -1;
    }

    public new const int ClassId = 131_688;

    // An item lies in an item list, a hero's inventory, the items a hero wears or an item
    // library. AcceptsOwner admits only those.
    protected sealed override bool AcceptsOwner(CustomNode owner)
        => owner is ItemList or HeroInventory or HeroItems or ItemLibrary;

    ItemOwner IOwned<ItemOwner>.Owner => ItemOwner.Of(Owner);

    void IOwnedSink<ItemOwner>.SetOwner(ItemOwner owner) => SetOwner(owner.Node);

    public int ItemId { get; set; }
    public string OwnerName { get; set; } = "";

    public ItemStatuses Status { get; set; }

    // Operational methods throw once the item has ended. A plain read does not. The call that is
    // ending the item still runs SetOwner and Deactivate.
    [ThreadStatic]
    private static Item? s_disposingItem;

    // True when a holder besides the registry has the item. Generation reads the opposite as the free pool.
    public bool IsSpawned => Owner is not null;

    internal bool IsDisposed { get; private set; }

    private void ThrowIfDisposed()
        => ObjectDisposedException.ThrowIf(IsDisposed && !ReferenceEquals(this, s_disposingItem), instance: this);

    // The creator or a non-owning slot is done with the item. It ends unless an owner or the registry keeps it.
    internal void DisposeIfUnheld()
    {
        if (!IsDisposed && Owner is null && !Status.Contains(ItemStatuses.Registered))
        {
            Dispose();
        }
    }

    public int LibraryId { get; set; }
    public string LibraryName { get; set; } = "";

    /// <summary>The library name and id this item names, as <see cref="ItemLibraryManager.FindItem(ItemKindKey)"/> takes them.</summary>
    public ItemKindKey KindKey => new(LibraryName, LibraryId: LibraryId);

    private int _obtainValue;

    public string Name { get; set; } = "";
    public ItemType ItemType { get; set; }

    private SpellId? _spellId = null;
    private readonly DelphiStringList _description;
    private int _itemGraphicsIndex;
    private bool _hidden;

    public ItemAvailability Availability { get; private set; }
    public int Attack { get; set; }
    public int Defense { get; private set; }
    public int Damage { get; private set; }
    public int Resistance { get; private set; }

    // Army.PAS:4220
    // One call ends the item. A second call returns.
    public override void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        Item? previousDisposing = s_disposingItem;
        s_disposingItem = this;
        try
        {
            IsDisposed = true;
            if (Status.Contains(ItemStatuses.Activated))
            {
                Deactivate();
            }

            if (Status.Contains(ItemStatuses.Registered))
            {
                GetEngine().StrategicMap.ItemControl.UnregisterItem(this);
            }

            base.Dispose();
        }
        finally
        {
            s_disposingItem = previousDisposing;
        }
    }

    // Army.PAS:4241
    // The registry does not own the item. Leaving the last holder of an unregistered item ends it.
    public override void SetOwner(CustomNode? owner)
    {
        ThrowIfDisposed();

        if (owner == Owner)
        {
            return;
        }

        _ = Owner?.RemoveChild(this);
        SetOwnerWithoutNotify(owner);
        if (Owner is not null && Owner.AddChild(this) == -1)
        {
            SetOwnerWithoutNotify(null);
        }

        if (ReferenceEquals(this, s_disposingItem))
        {
            return;
        }

        Changed();
        if (Owner is null && !Status.Contains(ItemStatuses.Registered))
        {
            Dispose();
        }
    }

    // Army.PAS:4448
    // The text-only branches of the original ReadWrite served the text and translate streams. The tree has no such mode.
    public override void PersistFields(IPersister persister)
    {
        ThrowIfDisposed();
        base.PersistFields(persister);
        // Under the text-only mode of the translate stream the original visits an item of a library
        // only for its owner name, and that only inside an item library, and never visits the
        // library name.
        bool translating = persister.Translating();
        if (!translating || !LibraryItem)
        {
            _itemGraphicsIndex = persister.Int32("ItemGraphicsIndex", value: _itemGraphicsIndex);
        }

        if (!translating || Owner is ItemLibrary || !LibraryItem)
        {
            OwnerName = persister.String("OwnerName", value: OwnerName);
        }

        if (translating && LibraryItem)
        {
            return;
        }

        Name = persister.String("Name", value: Name);
        Availability = persister.Enum("Availability", value: Availability);
        Attack = persister.UnsignedByte(name: "Attack", value: Attack.TruncateToSByte());
        Defense = persister.UnsignedByte(name: "Defense", value: Defense.TruncateToSByte());
        Damage = persister.UnsignedByte(name: "Damage", value: Damage.TruncateToSByte());
        Resistance = persister.UnsignedByte(name: "Resistance", value: Resistance.TruncateToSByte());
        ItemType = persister.Enum("ItemType", value: ItemType);
        _hidden = persister.Boolean("Hidden", value: _hidden);
        ItemId = persister.Int32("ItemId", value: ItemId);
        persister.Lines(name: "Description", lines: _description);
        _obtainValue = persister.Int32("ObtainValue", value: _obtainValue);
        _spellId = persister.OptionalId("SpellId", value: _spellId, width: IdWidth.Int32, fallback: 0);
        LibraryId = persister.Int32("LibraryId", value: LibraryId, fallback: -1);
        if (!translating)
        {
            LibraryName = persister.String("LibraryName", value: LibraryName);
        }
    }

    // Army.PAS:4510. Every notice checks the item is alive (#334), as every message did.
    protected internal override void GuardWalk(EngineNotice notice, Action walkNode)
    {
        ThrowIfDisposed();
        walkNode();
    }

    // Army.PAS:4513
    public void EditDropAfterChildren(EditorDrop drop)
        => /* TODO: Implement the managed record view field mapping. */ throw new NotImplementedException();

    // Army.PAS:4311
    public override void SetArrayOwner(CustomNode owner, int index)
    {
        ThrowIfDisposed();
        base.SetArrayOwner(owner, index);
        Changed();
    }

    // Army.PAS:4399
    public override string GetOwnerName() => OwnerName;

    // Army.PAS:4402
    public override AbilitySelectionTypes GetAbilitySelectionTypes()
    {
        return ItemType switch
        {
            ItemType.Head => AbilitySelectionTypes.HeadItem,
            ItemType.Torso => AbilitySelectionTypes.TorsoItem,
            ItemType.Attack => AbilitySelectionTypes.AttackItem,
            ItemType.Defense => AbilitySelectionTypes.DefenseItem,
            ItemType.Ring => AbilitySelectionTypes.RingItem,
            ItemType.Use => AbilitySelectionTypes.UseItem,
            ItemType.Scroll or _ => AbilitySelectionTypes.None,
        };
    }

    // Army.PAS:4345
    public override void Changed()
    {
        ThrowIfDisposed();
        if (Status.Contains(ItemStatuses.Registered))
        {
            GetEngine().StrategicMap.ItemControl.NotifyItemChanged(this);
        }
    }

    // Army.PAS:4276
    public bool CanUse(Hero hero, ref string reason)
    {
        ThrowIfDisposed();
        bool result;
        if (ItemType == ItemType.Scroll && _spellId is not null)
        {
            if (GetEngine().StrategicMap.Players.GetPlayers(hero.Player).MagicControl.Spells.IndexOf(SpellIdExtensions.ToOriginal(_spellId)) == -1)
            {
                return true;
            }
            else
            {
                result = false;
                Spell? spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(_spellId))];
                reason = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_itemSpellAlreadyResearchedFormat), arguments: [spell.SpellName]);
            }
        }
        else
        {
            result = false;
            reason = AbilityRules.TranslateResourceString(GetEngine(), S: s_itemNotUsableText);
        }

        return result;
    }

    // Army.PAS:4296
    public bool Use(Hero hero)
    {
        ThrowIfDisposed();
        string reason = "";
        if (CanUse(hero, ref reason) && !GetEngine().StrategicMap.Players.GetPlayers(hero.Player).GetBusy())
        {
            TokenControl eventValueControl = null;
            ItemTokenEvent eventValue = RefCountedInitialization.Run(
                () => new ItemTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.ItemId = ItemId;
                    built.HeroId = hero.UnitId;
                    eventValueControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(hero.Player);
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Army.PAS:4255
    public bool ExecuteUse(Hero hero)
    {
        ThrowIfDisposed();
        string reason = "";
        // { Original reports success even when CanUse rejects the item. }
        if (CanUse(hero, ref reason))
        {
            switch (ItemType)
            {
                case ItemType.Scroll:
                    _ = GetEngine().StrategicMap.Players.GetPlayers(hero.Player).MagicControl.ExecuteSpellResearched(SpellId.FromInt32(SpellIdExtensions.ToOriginal(_spellId)));
                    if (GetEngine().StrategicMap.SeatedPlayer == hero.Player)
                    {
                        _ = AudioPlayback.PlaySample("SFX\\ATTACK\\MAGICB01.WAV");
                        Spell? spell = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(_spellId))];
                        string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_itemSpellResearchedFormat), arguments: [spell.SpellName]);
                        GetEngine().StrategicMap.ShowMessage(format);
                    }

                    Dispose();
                    hero.Changed();
                    break;
                case ItemType.Head:
                case ItemType.Torso:
                case ItemType.Attack:
                case ItemType.Defense:
                case ItemType.Ring:
                case ItemType.Use:
                default:
                    break;
            }
        }

        return true;
    }

    // Army.PAS:4418
    public void Show(int X, int Y, in LockedSurface surface)
    {
        ThrowIfDisposed();
        ItemGraphics? graphics = GetEngine().GamePack.ItemGraphicsResources.GetItemGraphics(_itemGraphicsIndex);
        if (graphics is not null)
        {
            _ = graphics.AddRef();
            graphics.ItemImage.Show(X, Y, lockedSurface: surface);
            _ = graphics.Release();
        }
    }

    // Army.PAS:4331
    public void Activate()
    {
        ThrowIfDisposed();
        if (!Status.Contains(ItemStatuses.Activated))
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.Status.Contains(HexSpriteMapStatuses.Editting) || strategicMap.Day == 0)
            {
                UpdateFromLibrary();
                if (IsDisposed)
                {
                    return;
                }
            }

            Status |= ItemStatuses.Activated;
        }
    }

    // Army.PAS:4340
    public void Deactivate()
    {
        ThrowIfDisposed();
        if (Status.Contains(ItemStatuses.Activated))
        {
            Status &= ~ItemStatuses.Activated;
        }
    }

    // Army.PAS:4320
    public MapCoordinate GetLocation() => Owner is IItemHolder holder ? holder.GetLocation() : MapCoordinate.None;

    // Army.PAS:4353
    public int CampaignTransferPoints => ObtainValue;

    // Army.PAS:4356
    public LibraryImage? GetImage()
    {
        ThrowIfDisposed();
        ItemGraphics? graphics = GetEngine().GamePack.ItemGraphicsResources.GetItemGraphics(_itemGraphicsIndex);
        LibraryImage? result;
        if (graphics is not null)
        {
            _ = graphics.AddRef();
            result = graphics.ItemImage;
            _ = graphics.Release();
        }
        else
        {
            return null;
        }

        return result;
    }

    // Army.PAS:4369
    public bool LibraryItem => LibraryId != -1;

    // Army.PAS:4372
    public string GetLibraryName()
    {
        string result = "";
        if (LibraryId != -1)
        {
            result = LibraryName;
            if (IsEmpty(result))
            {
                return AbilityRules.TranslateResourceString(GetEngine(), S: s_itemSystemLibraryText);
            }
        }

        return result;
    }

    // Army.PAS:4381
    public void UpdateFromLibrary()
    {
        ThrowIfDisposed();
        if (LibraryId != -1)
        {
            Item? item = GetEngine().GamePack.ItemLibraries.FindItem(KindKey);
            if (item is not null)
            {
                int id = ItemId;
                Assign(item, engine: GetEngine());
                ItemId = id;
                Changed();
            }
            else
            {
                if (Owner is null)
                {
                    Dispose();
                }
                else
                {
                    LibraryId = -1;
                }
            }
        }
    }

    // Army.PAS:4415
    public void SetItemGraphicsIndex(int value)
    {
        ThrowIfDisposed();
        _itemGraphicsIndex = value;
    }

    // Army.PAS:4430
    public void SetItemType(ItemType value)
    {
        ThrowIfDisposed();
        Attack = 0;
        Defense = 0;
        Resistance = 0;
        Damage = 0;
        ItemType itemType = value;
        ItemType = itemType;
        _itemGraphicsIndex = GetEngine().GamePack.ItemGraphicsResources.FindItemTypeGraphics(itemType);
        Clear();
    }

    // Army.PAS:4443
    public int ObtainValue => _obtainValue > 10 ? _obtainValue : 10;

    // Army.PAS:4474. The border test reads the stored terrain number, as Army.PAS:4479 does, so a field
    // with no terrain (-1) takes the item.
    public bool PlaceOnMap(GameMap? map, sbyte x, sbyte y, sbyte level)
    {
        ThrowIfDisposed();
        if (x >= 0 && y >= 0 && level >= 0 && x < map.MapContainer.Width && y < map.MapContainer.Height && level < map.MapContainer.LevelCount && map.MapContainer.GetField(x, y, level).TerrainNumber != TerrainType.Border.ToOriginal())
        {
            ItemHexSprite? hexSprite = map.MapContainer.GetField(x, y, level).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
            if (hexSprite is null)
            {
                hexSprite = new ItemHexSprite(null) { Holder = CreationHolder() };
                if (!map.PlaceHex(hexSprite, x, y, L: level))
                {
                    hexSprite?.Dispose();
                    hexSprite = null;
                }
            }

            if (hexSprite is not null)
            {
                SetOwner(hexSprite.Items);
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

    private static readonly string s_itemSpellResearchedFormat = "%s researched";
    private static readonly string s_itemSpellAlreadyResearchedFormat = "%s already researched";
    private static readonly string s_itemNotUsableText = "This is not an usable item";
    private static readonly string s_itemSystemLibraryText = "System";
}

public enum ItemAvailability : byte
{
    Exceptional = 0, Rare = 1, Common = 2, Frequent = 3
}

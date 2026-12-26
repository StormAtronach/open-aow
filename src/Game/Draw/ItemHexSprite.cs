// Translated from AoWE.pas.

using System.Diagnostics.CodeAnalysis;
using Aow.Formats.Tree;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;
using static Aow.Rtl.DelphiRandom;
namespace Aow.Game.Draw;

// items, generation mode
public partial class ItemHexSprite : SingleHexSprite, ITurnCycle
{

    public new const int ClassId = 131_697;

    // Created with the sprite. Null after Dispose, for which a reader asks ItemsOrNull.
    [AllowNull]
    public ItemHSList Items { get; private set; }

    public ItemHSList? ItemsOrNull => Items;

    private ItemHexSpriteGenerateMode _generateMode;

    // Army.PAS:5221
    public override void Dispose()
    {
        TeardownSequence teardown = new();
        teardown.Step("item sprite", step: base.Dispose);
        teardown.Step("items", step: () => ItemsOrNull?.Dispose());
        Items = null;
        teardown.Finish();
    }

    // Army.PAS:5278
    public override void PersistFields(IPersister persister)
    {
        using (Items.BeginUpdate())
        {
            base.PersistFields(persister);
            persister.Object("Items", objectValue: Items);
            _generateMode = persister.Enum("GenerateMode", value: _generateMode);
        }
    }

    // Army.PAS:5321
    public virtual void StartDayAfterChildren()
    {
        if (GetEngine().StrategicMap.Day == 1)
        {
            GenerateItems();
        }
    }

    // Army.PAS:5235
    public override int Level => 26;

    // Army.PAS:5240
    public override int GetShowPriority()
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        int result = 1_744_830_464 + ((pixelY + 33) << 13) + pixelX + 16;
        HexSprite? hexSprite = Owner.GetMaxLevelNoneTransparentHexSprite();
        if (hexSprite != this && hexSprite is not null)
        {
            if (result <= hexSprite.GetShowPriority())
            {
                return hexSprite.GetShowPriority() + 1;
            }
        }

        return result;
    }

    // Army.PAS:5287
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        GameEngine engine = GetEngine();
        if (!GetSelected() || (engine.StrategicMap.Frame & 0b0110) != 0b0110)
        {
            HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
            ImageDraw.Required(engine.GamePack.GeneralImages, index: 0).Show(pixelX - pixelXSurface, pixelY - pixelYSurface, lockedSurface);
        }
    }

    // Army.PAS:5267
    public override void Activate()
    {
        base.Activate();
        Items.RegisterItems();
    }

    // Army.PAS:5273
    public override void Deactivate() => base.Deactivate();

    // Army.PAS:5260
    public override bool CanSelect(int pixelX, int pixelY) => Owner.FogCount != 0 || !GetEngine().StrategicMap.FogEnabled;

    // Army.PAS:5255
    public override string EditName() => AbilityRules.TranslateResourceString(GetEngine(), S: GameText.ItemBagText);

    // Army.PAS:5297
    public override bool CanPlace(MapContainer map, int hexX, int hexY, int hexLevel) => base.CanPlace(map, hexX, hexY, hexLevel);

    // Army.PAS:5228
    public void ItemsChanged(object sender)
    {
        if (Items.Count == 0 && (_generateMode == ItemHexSpriteGenerateMode.UserDefined || GetEngine().StrategicMap.Day > 0))
        {
            Dispose();
        }
        else
        {
            Changed();
        }
    }

    // Army.PAS:5302
    public void GenerateItems()
    {
        if (_generateMode != ItemHexSpriteGenerateMode.UserDefined)
        {
            GameEngine engine = GetEngine();
            RandSeed = engine.StrategicMap.Random(16777215);
            Items.SetChangedHandler(null);
            if (_generateMode == ItemHexSpriteGenerateMode.Random)
            {
                _generateMode = (ItemHexSpriteGenerateMode)(engine.StrategicMap.Random(3) + 1);
            }

            Items.Clear();
            for (int itemNumber = 1, last = (int)_generateMode; itemNumber <= last; itemNumber++)
            {
                int checkedItemNumber = itemNumber.TruncateToByte();
                Item? item = engine.StrategicMap.ItemControl.GenerateItem(ItemTypes.Head | ItemTypes.Torso | ItemTypes.Attack | ItemTypes.Defense | ItemTypes.Ring | ItemTypes.Use, 0, 65535);
                item?.SetOwner(Items);
            }

            Items.SetChangedHandler(ItemsChanged);
            ItemsChanged(Items);
        }
    }
}

public enum ItemHexSpriteGenerateMode : byte
{
    UserDefined = 0, Low = 1, Average = 2, High = 3, Random = 4
}

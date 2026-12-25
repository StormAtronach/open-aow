// Translated from aowIntGfxMod.pas.
using Aow.Game.Draw.Images;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

public sealed partial class UIGraphics : DataModule
{
    public UIGraphics() : base(null)
    { }

    // InitializeComponent sets every layout member before the module runs.
    public InterfaceImageLibrary GenericTextures { get; private set; } = null!;
    public InterfaceImageLibrary GenericFrames { get; private set; } = null!;
    public InterfaceImageLibrary CelticDecorations { get; private set; } = null!;
    public InterfaceImageLibrary Cursors { get; private set; } = null!;
    public InterfaceImageLibrary ScannerTiles { get; private set; } = null!;
    public InterfaceImageLibrary ScannerFog { get; private set; } = null!;
    public InterfaceImageLibrary ScannerHighlights { get; private set; } = null!;
    public InterfaceImageLibrary UnitBackgrounds { get; private set; } = null!;
    public InterfaceImageLibrary FastBattleWindow { get; private set; } = null!;
    public InterfaceImageLibrary Menus { get; private set; } = null!;
    public InterfaceImageLibrary DragonMenu { get; private set; } = null!;
    public InterfaceImageLibrary ScannerWindow { get; private set; } = null!;
    public InterfaceImageLibrary GenericIcons { get; private set; } = null!;
    public InterfaceImageLibrary UnitWindow { get; private set; } = null!;
    public InterfaceImageLibrary UnitIcons { get; private set; } = null!;
    public InterfaceImageLibrary TurnButton { get; private set; } = null!;
    public InterfaceImageLibrary TaskBar { get; private set; } = null!;
    public InterfaceImageLibrary BookLeftPage { get; private set; } = null!;
    public InterfaceImageLibrary BookRightPage { get; private set; } = null!;
    public InterfaceImageLibrary FactionWindow { get; private set; } = null!;
    public InterfaceImageLibrary RelationWindow { get; private set; } = null!;
    public InterfaceImageLibrary WorldMap { get; private set; } = null!;
    public InterfaceImageLibrary BookWindow { get; private set; } = null!;
    public InterfaceImageLibrary TitleScreen { get; private set; } = null!;
    public InterfaceImageLibrary Shields { get; private set; } = null!;
    public InterfaceImageLibrary ProductionWindow { get; private set; } = null!;
    public InterfaceImageLibrary MiscArt { get; private set; } = null!;
    public InterfaceImageLibrary Units { get; private set; } = null!;
    public InterfaceImageLibrary SoundWindow { get; private set; } = null!;
    public InterfaceImageLibrary TitleIcons { get; private set; } = null!;
    public InterfaceImageLibrary MoveIcons { get; private set; } = null!;
    public InterfaceImageLibrary ListIcons { get; private set; } = null!;
    public InterfaceImageLibrary EventIcons { get; private set; } = null!;
    public InterfaceImageLibrary ProductionIcons { get; private set; } = null!;
    public InterfaceImageLibrary GenericButtons { get; private set; } = null!;
    public InterfaceImageLibrary GenericEdits { get; private set; } = null!;
    public InterfaceImageLibrary GenericScrollBars { get; private set; } = null!;
    public InterfaceImageLibrary VictoryFrames { get; private set; } = null!;
    public InterfaceImageLibrary EndScene { get; private set; } = null!;
    public InterfaceImageLibrary PyreFrames { get; private set; } = null!;
    public InterfaceImageLibrary CityWindow { get; private set; } = null!;
    public InterfaceImageLibrary CampaignTransfer { get; private set; } = null!;
    public ImageLibrary ScannerObjects { get; private set; } = null!;
    public InterfaceImageLibrary PlayerIcons { get; private set; } = null!;
}

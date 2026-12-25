// Translated from FontMod.pas.
using Aow.Game.Draw.Images;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

public sealed partial class UIFonts : DataModule
{
    public UIFonts() : base(null)
    { }

    // InitializeComponent sets every layout member before the module runs.
    public ImageLibraryFont Age8 { get; private set; } = null!;
    public ImageLibraryFont Age10 { get; private set; } = null!;
    public ImageLibraryFont Age16Shadow { get; private set; } = null!;
    public ImageLibraryFont Age10Shadow { get; private set; } = null!;
    public ImageLibraryFont Age8Shadow { get; private set; } = null!;
    public ImageLibraryFont Age14Gold { get; private set; } = null!;
    public ImageLibraryFont Age15WhiteOnGrey { get; private set; } = null!;
    public ImageLibraryFont Age15BlackOnBrown { get; private set; } = null!;
    public ImageLibraryFont Age10List { get; private set; } = null!;
    public ImageLibraryFont Age10Bold { get; private set; } = null!;
    public ImageLibraryFont Age10BoldShadow { get; private set; } = null!;
    public ImageLibraryFont TaskbarDigits { get; private set; } = null!;
}

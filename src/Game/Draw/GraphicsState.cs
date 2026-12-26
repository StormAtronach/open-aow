namespace Aow.Game.Draw;

public static class GraphicsState
{
    // Initialize sets the tables and the class list before the first draw. Finalize also runs for a game
    // that failed before that.
    public static LookupBlendTableCollection100 AlphaBlendTable { get; set; } = null!;

    public static LookupBlendTableCollection100 IntensityBlendTable { get; set; } = null!;

    public static LookupBlendTableCollection100 BrightenBlendTable { get; set; } = null!;

    public static LookupBlendTableCollection100 ShadowBlendTable { get; set; } = null!;

    public static LookupBlendTableCollection100 LinearAlphaBlendTable { get; set; } = null!;

    internal static void RegisterImageFileClasses(ReadOnlySpan<ImageFileClass> classes)
    {
        for (int i = 0, last = classes.Length - 1; i <= last; i++)
        {
            string extension = classes[i].Extension;
            _ = ImageFileClassList.FindClass(extension) is null
                ? ImageFileClassList.Add(classes[i])
                : throw new InvalidOperationException($"ImageFile class with {classes[i].Extension} extension is already registered");
        }
    }

    internal static PixelFormat ForcedPixelFormatId { get; set; }

    internal static ImageFileClassList ImageFileClassList { get; private set; } = null!;

    internal static void InitializeBlendTables(int bits, int count)
    {
        _ = AlphaBlendTable.GenerateLookupTables(bits, generateTable: BlendTable.GenerateAlphaBlendTable, count);
        _ = IntensityBlendTable.GenerateLookupTables(bits, generateTable: BlendTable.GenerateIntensityBlendTable, count);
        _ = BrightenBlendTable.GenerateLookupTables(bits, generateTable: BlendTable.GenerateBrightenBlendTable, count);
        _ = ShadowBlendTable.GenerateLookupTables(bits, generateTable: BlendTable.GenerateShadowBlendTable, count);
        _ = LinearAlphaBlendTable.GenerateLookupTables(bits, generateTable: BlendTable.GenerateLinearAlphaBlendTable, count);
    }

    public static void Initialize()
    {
        AlphaBlendTable = new LookupBlendTableCollection100();
        IntensityBlendTable = new LookupBlendTableCollection100();
        BrightenBlendTable = new LookupBlendTableCollection100();
        ShadowBlendTable = new LookupBlendTableCollection100();
        LinearAlphaBlendTable = new LookupBlendTableCollection100();
        InitializeBlendTables(5, count: 31);
        ForcedPixelFormatId = PixelFormat.None;
        ImageFileClassList = [];
        RegisterImageFileClasses([ImageFileClass.Of<BmpImageFile>()]);
    }

    public static void Finalize()
    {
        AlphaBlendTable?.Dispose();
        IntensityBlendTable?.Dispose();
        BrightenBlendTable?.Dispose();
        ShadowBlendTable?.Dispose();
        LinearAlphaBlendTable?.Dispose();
        ImageFileClassList?.Dispose();
    }
}

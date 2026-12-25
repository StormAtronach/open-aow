namespace Aow.Formats;

/// <summary>
/// A document kind (own-formats.md 1.1 and 2.9): the $kind name, the extension of its original
/// files and the extension of its own documents, an "o" before the original one. A profile holds
/// several kinds with different extensions (world-hsm holds saves, maps and campaign maps), so
/// both extensions belong to the kind. An extension only selects candidates, the content decides
/// what a file holds.
/// </summary>
public sealed class DocumentKind
{
    private const string ConvertAgain = "Convert the original file again.";
    private const string WrittenByTheGame = "An older version of the game wrote this file, and this version cannot read it.";
    private const string WrittenOrConverted = $"{WrittenByTheGame} If it comes from an original file, convert that file again.";

    private DocumentKind(string name, string originalExtension, string olderAdvice = ConvertAgain)
    {
        Name = name;
        OlderAdvice = olderAdvice;
        OriginalExtension = originalExtension;
        OwnExtension = $".o{originalExtension[1..]}";
    }

    /// <summary>The $kind name.</summary>
    public string Name { get; }

    /// <summary>
    /// What a player reads about a file of an older version. The game writes the saves, so a save
    /// has no original file. A list comes from the game or from a conversion, and the document
    /// does not say from which. The other kinds come from a conversion.
    /// </summary>
    internal string OlderAdvice { get; }

    /// <summary>The extension of the original files, with its dot, in lower case.</summary>
    public string OriginalExtension { get; }

    /// <summary>The extension the port gives its own documents of this kind.</summary>
    public string OwnExtension { get; }

    public static DocumentKind Save { get; } = new("save", originalExtension: ".asg", olderAdvice: WrittenByTheGame);
    public static DocumentKind Map { get; } = new("map", originalExtension: ".hsm");
    public static DocumentKind CampaignMap { get; } = new("campaign-map", originalExtension: ".csm");
    public static DocumentKind Campaign { get; } = new("campaign", originalExtension: ".cam");
    public static DocumentKind CampaignSave { get; } = new("campaign-save", originalExtension: ".acg", olderAdvice: WrittenByTheGame);
    public static DocumentKind ScenarioSet { get; } = new("scenario-set", originalExtension: ".hss");
    public static DocumentKind HeroList { get; } = new("hero-list", originalExtension: ".ahl", olderAdvice: WrittenOrConverted);
    public static DocumentKind ItemList { get; } = new("item-list", originalExtension: ".ail", olderAdvice: WrittenOrConverted);

    public static IReadOnlyList<DocumentKind> All { get; } = [Save, Map, CampaignMap, Campaign, CampaignSave, ScenarioSet, HeroList, ItemList];

    public static DocumentKind? Find(string name) => All.FirstOrDefault(kind => kind.Name == name);

    /// <summary>The kind whose original or own extension this is, without regard to case.</summary>
    public static DocumentKind? ForExtension(string? extension)
        => All.FirstOrDefault(kind => kind.HasExtension(extension));

    /// <summary>The kind whose original extension this is, without regard to case.</summary>
    public static DocumentKind? ForOriginalExtension(string? extension)
        => All.FirstOrDefault(kind => string.Equals(extension, kind.OriginalExtension, comparisonType: StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the extension is this kind's original or own extension.</summary>
    public bool HasExtension(string? extension, StringComparison comparison = StringComparison.OrdinalIgnoreCase)
        => string.Equals(extension, OriginalExtension, comparisonType: comparison) || string.Equals(extension, OwnExtension, comparisonType: comparison);

    /// <summary>Whether the extension is this kind's own extension, without regard to case.</summary>
    public bool IsOwnExtension(string? extension) => string.Equals(extension, OwnExtension, comparisonType: StringComparison.OrdinalIgnoreCase);

    /// <summary>The name with this kind's own extension in place of its extension.</summary>
    public string OwnName(string name) => ChangeExtension(name, extension: OwnExtension);

    /// <summary>The name with this kind's original extension in place of its extension.</summary>
    public string OriginalName(string name) => ChangeExtension(name, extension: OriginalExtension);

    /// <summary>Replaces the extension after the last separator, or appends one to a name without it.</summary>
    private static string ChangeExtension(string name, string extension)
    {
        int separator = name.LastIndexOfAny(['\\', '/', ':']);
        int dot = name.LastIndexOf('.');
        return (dot > separator ? name[..dot] : name) + extension;
    }

    public override string ToString() => Name;
}

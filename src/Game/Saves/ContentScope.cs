#nullable enable
using Aow.Formats;
using Aow.Formats.Json;

namespace Aow.Game.Saves;

/// <summary>
/// What a rule sees: the validation context and the identity domains of the document, each
/// collected once.
/// </summary>
public sealed class ContentScope(ValidationContext context, JsonObject root, DocumentNodePath rootPath)
{
    // Found by reference. A table keyed by the domain takes its identity hash on the game thread
    // (issue 417). A document has a few domains.
    private readonly List<(ReferenceDomain Domain, IReadOnlySet<long> Identities)> _domains = [];

    public ValidationContext Context { get; } = context;

    /// <summary>
    /// The root of the map document the checked values belong to: the document's own root, or
    /// the root of a nested map such as a campaign save's Map, whose references never reach the
    /// outer document.
    /// </summary>
    public JsonObject Root { get; } = root;

    public DocumentNodePath RootPath { get; } = rootPath;

    public IReadOnlySet<long> Identities(ReferenceDomain domain)
    {
        foreach ((ReferenceDomain collected, IReadOnlySet<long> identities) in _domains)
        {
            if (ReferenceEquals(collected, domain))
            {
                return identities;
            }
        }

        IReadOnlySet<long> added = domain.Collect(Root);
        _domains.Add((domain, added));
        return added;
    }
}

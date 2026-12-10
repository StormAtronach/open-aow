namespace Aow.Rtl.Tests;

/// <summary>
/// Colliding stored names are qualified in the length and CP1252 order already built for owners.
/// The reverse of that order gives the short qualification to the other type.
/// </summary>
public sealed class AssignStoredOrderTests
{
    [Fact]
    public void CollidingStoredNamesFollowTheOrderedList()
    {
        string table = """
            kind,delphi,current
            type,TBb,Bb.Shared.Widget
            type,TAa,Aa.Shared.Widget
            """;
        using (NameTable.Install(table))
        {
            Assert.Equal("Shared.Widget", NameTable.ResolveStored("TAa"));
            Assert.Equal("Bb.Shared.Widget", NameTable.ResolveStored("TBb"));
        }
    }
}

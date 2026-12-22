namespace Aow.Game.Tests;

/// <summary>
/// The link-creation and link-inspection decisions. The functions take the evidence and return
/// skip, fail, or a look result. They do not create a link, so the same facts run on Windows,
/// Linux and macOS.
/// </summary>
public sealed class DirectoryLinkTests
{
    [Theory]
    [InlineData(1, "You do not have sufficient privilege to perform this operation.", null, true)]
    [InlineData(1, "A required privilege is not held by the client.", null, true)]
    [InlineData(1, "Access is denied.", null, false)]
    [InlineData(1, "", null, false)]
    [InlineData(1, "You do not have sufficient privilege to perform this operation.", 5, false)]
    [InlineData(1, "Access is denied.", 1_314, true)]
    [InlineData(0, "You do not have sufficient privilege to perform this operation.", null, false)]
    [InlineData(1_314, "", null, false)]
    [InlineData(0, "Access is denied.", 1_314, true)]
    public void OnlyAProvenPrivilegeRefusalSkips(int exitCode, string standardError, int? windowsError, bool skip)
    {
        LinkCreateDecision expected = skip ? LinkCreateDecision.Skip : LinkCreateDecision.Fail;
        Assert.Equal(
            expected,
            DirectoryLinks.DecisionForFailedCreate(exitCode, standardError: standardError, windowsError: windowsError));
    }

    [Theory]
    [InlineData(null, true, "link")]
    [InlineData(null, false, "not")]
    [InlineData(nameof(FileNotFoundException), false, "not")]
    [InlineData(nameof(DirectoryNotFoundException), true, "not")]
    [InlineData(nameof(IOException), false, "failed")]
    [InlineData(nameof(UnauthorizedAccessException), false, "failed")]
    [InlineData(nameof(OverflowException), false, "failed")]
    public void AFailedLookIsNotReportedAsNoLink(string? exceptionName, bool foundLink, string decision)
    {
        LinkInspectionDecision expected = decision switch
        {
            "link" => LinkInspectionDecision.Link,
            "not" => LinkInspectionDecision.NotLink,
            "failed" => LinkInspectionDecision.Failed,
            _ => throw new ArgumentOutOfRangeException(nameof(decision)),
        };
        Assert.Equal(
            expected,
            DirectoryLinks.DecisionForInspection(exceptionType: ExceptionType(exceptionName), foundLink: foundLink));
    }

    [Fact]
    public void AMissingPathIsNotALink()
    {
        string path = Path.Combine(Path.GetTempPath(), "openaow-missing-link-" + Guid.NewGuid().ToString("N"));
        Assert.False(DirectoryLinks.IsLink(path));
    }

    private static Type? ExceptionType(string? name) => name switch
    {
        null => null,
        nameof(FileNotFoundException) => typeof(FileNotFoundException),
        nameof(DirectoryNotFoundException) => typeof(DirectoryNotFoundException),
        nameof(IOException) => typeof(IOException),
        nameof(UnauthorizedAccessException) => typeof(UnauthorizedAccessException),
        nameof(OverflowException) => typeof(OverflowException),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
}

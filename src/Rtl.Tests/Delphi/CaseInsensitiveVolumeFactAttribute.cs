namespace Aow.Rtl.Tests;

// Windows keeps the spelling the caller gave, and this attribute skips there.
// On any other host it asks the directory listing. One stored name means the
// volume is case-insensitive and the fact runs. Two stored names mean the
// volume is case-sensitive, and the fact skips. The skip text names that
// absence. ListedName covers the lookup with a listing that differs in case.
public sealed class CaseInsensitiveVolumeFactAttribute : FactAttribute
{
    public CaseInsensitiveVolumeFactAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Windows keeps the given spelling. This host has no non-Windows case-insensitive volume. ListedName covers a listing that differs in case.";
            return;
        }

        if (!VolumeStoresOneSpelling(out string? failure))
        {
            Skip = failure;
        }
    }

    private static bool VolumeStoresOneSpelling(out string? failure)
    {
        failure = "A case-insensitive volume is not available on this host. ListedName covers a listing that differs in case.";
        string root = Path.Combine(AppContext.BaseDirectory, "case-probe-" + Guid.NewGuid().ToString("N"));
        string first = Path.Combine(root, "MiXeD");
        string second = Path.Combine(root, "mixed");
        try
        {
            _ = Directory.CreateDirectory(first);
            _ = Directory.CreateDirectory(second);
            int count = 0;
            foreach (string entry in Directory.EnumerateFileSystemEntries(root))
            {
                string? name = Path.GetFileName(entry);
                if (name is not null && name.Equals("mixed", comparisonType: StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
            }

            if (count == 1)
            {
                failure = null;
                return true;
            }

            failure = "This volume stores both spellings of one name. A case-insensitive volume is not available on this host. ListedName covers a listing that differs in case.";
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            failure = "The case probe failed to read this volume. A case-insensitive volume is not available on this host. ListedName covers a listing that differs in case.";
            return false;
        }
        finally
        {
            TryDeleteDirectory(second);
            TryDeleteDirectory(first);
            TryDeleteDirectory(root);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path) && new DirectoryInfo(path).LinkTarget is null)
            {
                Directory.Delete(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}

using System.Reflection;

namespace Aow.Rtl.Tests;

// Disposing the older probe first waits. The newer dispose restores the directory from before
// both probes and deletes each probe directory. A second dispose does nothing.
public sealed class ProbeDirectoryTests
{
    [Fact]
    public void OutOfOrderDisposeRestoresTheDirectoryAndDeletesBothRoots()
    {
        string before = Directory.GetCurrentDirectory();
        string? outerRoot = null;
        string? innerRoot = null;
        try
        {
            ProbeDirectory outer = new();
            outerRoot = outer.Root;
            ProbeDirectory inner = new();
            innerRoot = inner.Root;
            outer.Dispose();
            inner.Dispose();
            outer.Dispose();
            Assert.Equal(before, Directory.GetCurrentDirectory());
            Assert.False(Directory.Exists(outerRoot));
            Assert.False(Directory.Exists(innerRoot));
        }
        finally
        {
            RestoreDirectory(before);
            DeleteIfPresent(innerRoot);
            DeleteIfPresent(outerRoot);
        }
    }

    // The newer probe's delete throws once. Dispose still restores the directory from before
    // both probes and deletes the older root. The first failure is the result. A file lock
    // does not stop the delete on every host, so the throw is the delete step itself.
    [Fact]
    public void AFailedDeleteStillRestoresTheOlderProbe()
    {
        string before = Directory.GetCurrentDirectory();
        string? outerRoot = null;
        string? innerRoot = null;
        try
        {
            ProbeDirectory outer = new();
            outerRoot = outer.Root;
            ProbeDirectory inner = new();
            innerRoot = inner.Root;
            outer.Dispose();
            ProbeDirectory.DeletesToFail = 1;
            Exception? thrown = null;
            try
            {
                inner.Dispose();
            }
            catch (Exception exception)
            {
                thrown = exception;
            }

            Assert.NotNull(thrown);
            Assert.Equal(before, Directory.GetCurrentDirectory());
            Assert.False(Directory.Exists(outerRoot));
            Assert.True(Directory.Exists(innerRoot));
        }
        finally
        {
            ProbeDirectory.DeletesToFail = 0;
            RestoreDirectory(before);
            ClearProbeStack();
            DeleteIfPresent(innerRoot);
            DeleteIfPresent(outerRoot);
        }
    }

    private static void ClearProbeStack()
    {
        FieldInfo? field = typeof(ProbeDirectory).GetField(name: "s_stack", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic);
        if (field?.GetValue(null) is Stack<ProbeDirectory> stack)
        {
            stack.Clear();
        }
    }

    private static void RestoreDirectory(string before)
    {
        try
        {
            Directory.SetCurrentDirectory(before);
        }
        catch (IOException)
        {
            // A deleted process directory refuses the move. The dispose failure stays the test result.
        }
    }

    private static void DeleteIfPresent(string? path)
    {
        if (path is not null && Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}

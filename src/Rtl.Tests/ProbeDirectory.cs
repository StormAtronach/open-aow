namespace Aow.Rtl.Tests;

// Dispose marks this probe finished. It restores the process directory and deletes its own
// directory only when it is the newest probe, then finishes any older probe that was already
// disposed. A second dispose does nothing. Disposing an older probe first waits, so the
// directory ends as it was before both.
internal sealed class ProbeDirectory : IDisposable
{
    private static readonly Stack<ProbeDirectory> s_stack = [];

    // The next deletes throw, then the count is zero. A fact uses one throw so the
    // newer probe fails and the older probe still restores its directory and deletes.
    internal static int DeletesToFail { get; set; }

    private readonly string _previous;
    private bool _disposed;

    internal string Root { get; }

    internal ProbeDirectory()
    {
        _previous = Directory.GetCurrentDirectory();
        Root = Path.Combine(AppContext.BaseDirectory, "probe-temp", Guid.NewGuid().ToString("N"));
        s_stack.Push(this);
        try
        {
            _ = Directory.CreateDirectory(Root);
            Directory.SetCurrentDirectory(Root);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (s_stack.Count == 0 || !ReferenceEquals(s_stack.Peek(), this))
        {
            return;
        }

        Exception? first = null;
        while (s_stack.Count > 0 && s_stack.Peek()._disposed)
        {
            ProbeDirectory top = s_stack.Pop();
            try
            {
                Directory.SetCurrentDirectory(top._previous);
            }
            catch (Exception exception)
            {
                first ??= exception;
            }

            try
            {
                top.DeleteRoot();
            }
            catch (Exception exception)
            {
                first ??= exception;
            }
        }

        if (first is not null)
        {
            throw first;
        }
    }

    private void DeleteRoot()
    {
        if (DeletesToFail > 0)
        {
            DeletesToFail--;
            throw new IOException("Probe delete failed.");
        }

        if (!Directory.Exists(Root))
        {
            return;
        }

        foreach (string entry in Directory.EnumerateFileSystemEntries(Root, searchPattern: "*", searchOption: SearchOption.AllDirectories).OrderByDescending(path => path.Length))
        {
            bool directory = Directory.Exists(entry);
            File.SetAttributes(entry, fileAttributes: directory ? FileAttributes.Directory : FileAttributes.Normal);
            if (directory)
            {
                Directory.Delete(entry);
            }
            else
            {
                File.Delete(entry);
            }
        }

        Directory.Delete(Root);
    }
}

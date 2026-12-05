using System.Runtime.CompilerServices;

namespace Aow.Rtl.Tests;

/// <summary>
/// Issue 417: the address stand-in depends on the order of the first reads on the thread alone. A
/// restarted sequence gives the same addresses, identity hashes in between move nothing, and every
/// thread keeps a sequence of its own.
/// </summary>
public sealed class ObjectAddressTests
{
    private static int[] Draw(int count)
    {
        int[] addresses = new int[count];
        for (int i = 0; i < count; i++)
        {
            addresses[i] = ObjectAddress.Next();
        }

        return addresses;
    }

    private static int[] OnFreshThread(Func<int[]> work)
    {
        int[] result = [];
        Thread thread = new(() => result = work());
        thread.Start();
        thread.Join();
        return result;
    }

    [Fact]
    public void ARestartedSequenceGivesTheSameAddresses()
    {
        int[] first = OnFreshThread(() =>
        {
            ObjectAddress.Restart();
            return Draw(64);
        });
        int[] again = OnFreshThread(() =>
        {
            _ = Draw(10);
            ObjectAddress.Restart();
            return Draw(64);
        });

        Assert.Equal(first, again);
        Assert.All(first, address => Assert.True(address >= 0));
        Assert.Equal(first.Length, first.Distinct().Count());
    }

    [Fact]
    public void IdentityHashesMoveNoAddress()
    {
        int[] quiet = OnFreshThread(() =>
        {
            ObjectAddress.Restart();
            return Draw(64);
        });
        int[] noisy = OnFreshThread(() =>
        {
            ObjectAddress.Restart();
            for (int i = 0; i < 1_000; i++)
            {
                _ = RuntimeHelpers.GetHashCode(new object());
            }

            int[] head = Draw(32);
            for (int i = 0; i < 1_000; i++)
            {
                _ = new object().GetHashCode();
            }

            return [.. head, .. Draw(32)];
        });

        Assert.Equal(quiet, noisy);
    }

    [Fact]
    public void AnotherThreadMovesNoAddressOfThisOne()
    {
        int[] alone = OnFreshThread(() =>
        {
            ObjectAddress.Restart();
            return Draw(16);
        });
        int[] beside = OnFreshThread(() =>
        {
            ObjectAddress.Restart();
            int[] head = Draw(8);
            _ = OnFreshThread(() => Draw(100));
            return [.. head, .. Draw(8)];
        });

        Assert.Equal(alone, beside);
    }

    [Fact]
    public void NullHasAddressZero() => Assert.Equal(0, ObjectAddress.Of(null));
}

using System.Runtime.CompilerServices;
using Aow.Game.UI.Controls;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 417: the wheel links left their weak table, and keep its lifetime and its one link per
/// component. A dialog whose bar links its list goes when nothing else holds it, although the
/// bar reaches the list through the dialog.
/// </summary>
public sealed class WheelLinkLifetimeTests
{
    [Fact]
    public void ADroppedDialogWithAWheelLinkIsCollected()
    {
        (WeakReference dialog, WeakReference list) = BuildLinkedDialog();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(list.IsAlive);
        Assert.False(dialog.IsAlive);
    }

    // The race of two first links is narrow, so the test runs it on many fresh components.
    [Fact]
    public void FirstLinksFromTwoThreadsLandInOneLink()
    {
        UIComponent dialog = new(null);
        VerticalScrollBar bar = new(dialog);
        Button back = new(dialog);
        for (int round = 0; round < 500; round++)
        {
            UIComponent list = new(dialog);
            using Barrier barrier = new(2);
            Thread barWriter = new(() =>
            {
                barrier.SignalAndWait();
                list.WheelScrollBar = bar;
            });
            Thread backWriter = new(() =>
            {
                barrier.SignalAndWait();
                list.PageBack = back;
            });
            barWriter.Start();
            backWriter.Start();
            barWriter.Join();
            backWriter.Join();

            Assert.Same(bar, list.WheelScrollBar);
            Assert.Same(back, list.PageBack);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Dialog, WeakReference List) BuildLinkedDialog()
    {
        UIComponent dialog = new(null);
        UIComponent list = new(dialog);
        VerticalScrollBar bar = new(dialog);
        list.WheelScrollBar = bar;
        Assert.Same(bar, list.WheelScrollBar);
        return (new WeakReference(dialog), new WeakReference(list));
    }
}

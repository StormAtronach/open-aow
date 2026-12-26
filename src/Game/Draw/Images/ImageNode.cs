// Translated from ImageLib.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.DelphiMemory;

namespace Aow.Game.Draw.Images;

public sealed class ImageNode : LibraryImage, ILibraryImageClass
{
    static int ILibraryImageClass.ClassId => Engine.Nodes.OwningNode.ClassId;
    static string ILibraryImageClass.Name => "";

    static LibraryImage ILibraryImageClass.CreateInstance(CustomImageLibrary? owner) => new ImageNode(owner);

    // ReallocArray gives null for a capacity of 0, and a node without images reads none.
    [AllowNull]
    internal LibraryImage[] Images { get; private set; }
    internal int Capacity { get; private set; }

    // ImageLib.pas:1313
    internal void SetCapacity(int newCapacity)
    {
        if (newCapacity != Capacity)
        {
            Images = ReallocArray(Images, count: newCapacity);
            Capacity = newCapacity;
        }
    }

    // ImageLib.pas:1322
    internal void SetCount(int newCount)
    {
        if (newCount > Capacity)
        {
            SetCapacity(newCount);
        }

        if (newCount > Count)
        {
            ClearElements(Images, index: Count, count: newCount - Count);
        }

        Count = newCount;
    }

    // ImageLib.pas:1286
    public ImageNode(CustomImageLibrary? owner) : base(owner) => FileName = "(multi images)";

    // ImageLib.pas:1292
    public override void Dispose()
    {
        Clear();
        base.Dispose();
    }

    // ImageLib.pas:1308
    public override string Info() => "Image Node";

    // ImageLib.pas:1330
    public LibraryImage GetImage(int index) => Images[index];

    // ImageLib.pas:1335
    public LibraryImage? GetSafeImage(int index) => index >= 0 && index < Count ? Images[index] : null;

    // ImageLib.pas:1343
    public void UpdateDimensions()
    {
        SetWidthWithoutOverrides(0);
        SetHeightWithoutOverrides(0);
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            LibraryImage child = ImageDraw.RequiredChild(Images[i], index: i);
            if (child.Width > Width)
            {
                SetWidthWithoutOverrides(child.Width);
            }

            if (child.Height > Height)
            {
                SetHeightWithoutOverrides(child.Height);
            }
        }
    }

    // ImageLib.pas:1356
    public int Add(LibraryImage image)
    {
        SetCount(Count + 1);
        Images[Count - 1] = image;
        if (image.Width > Width)
        {
            SetWidthWithoutOverrides(image.Width);
        }

        if (image.Height > Height)
        {
            SetHeightWithoutOverrides(image.Height);
        }

        return Count;
    }

    // ImageLib.pas:1365
    public void Insert(int index, LibraryImage image)
    {
        if (Capacity == Count)
        {
            SetCapacity(Capacity + 1);
        }

        if (index < Count)
        {
            MoveElements(Images, sourceIndex: index, destination: Images, destinationIndex: index + 1, count: Count - index);
        }

        Images[index] = image;
        if (image.Width > Width)
        {
            SetWidthWithoutOverrides(image.Width);
        }

        if (image.Height > Height)
        {
            SetHeightWithoutOverrides(image.Height);
        }

        Count += 1;
    }

    // ImageLib.pas:1376
    public void Remove(LibraryImage image)
    {
        int index = Count;
        while (index >= 0 && image != Images[index])
        {
            index -= 1;
        }

        if (index >= 0)
        {
            Count -= 1;
            if (index < Count)
            {
                MoveElements(Images, sourceIndex: index + 1, destination: Images, destinationIndex: index, count: Count - index);
            }

            UpdateDimensions();
        }
    }

    // ImageLib.pas:1391
    public int IndexOf(LibraryImage image)
    {
        int result = Count - 1;
        while (result >= 0 && image != Images[result])
        {
            result -= 1;
        }

        return result;
    }

    // ImageLib.pas:1397
    public void Delete(int index)
    {
        if (index >= 0 && index < Count)
        {
            Count -= 1;
            if (index < Count)
            {
                MoveElements(Images, sourceIndex: index + 1, destination: Images, destinationIndex: index, count: Count - index);
            }

            UpdateDimensions();
        }
    }

    // ImageLib.pas:1408
    public override void SaveToStream(Stream stream, Stream dataStream)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            WriteImageToStream(Images[i], stream, dataStream);
        }

        WriteImageToStream(null, stream);
    }

    // ImageLib.pas:1416
    public override void SaveToStream(Stream stream)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            WriteImageToStream(Images[i], stream);
        }

        WriteImageToStream(null, stream);
    }

    // ImageLib.pas:1424
    public override void LoadFromStream(Stream stream)
    {
        Clear();
        LibraryImage? image = ImageStreams.ReadImageFromStream(stream, Owner);
        while (image is not null)
        {
            _ = Add(image);
            image = ImageStreams.ReadImageFromStream(stream, Owner);
        }
    }

    // ImageLib.pas:1437
    public override void LoadFromStream(Stream stream, Stream dataStream)
    {
        LibraryImage? image = ImageStreams.ReadImageFromStream(stream, dataStream, Owner);
        while (image is not null)
        {
            _ = Add(image);
            image = ImageStreams.ReadImageFromStream(stream, dataStream, Owner);
        }
    }

    // ImageLib.pas:1449
    public override void Clear()
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            Images[i].Dispose();
        }

        Count = 0;
        SetCapacity(0);
    }

    // ImageLib.pas:1458
    public override void SetReloadingEnabled(bool isEnabled)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            Images[i].SetReloadingEnabled(false);
        }
    }

    // ImageLib.pas:1465
    public override void SetOwner(CustomImageLibrary? owner)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            Images[i].SetOwner(owner);
        }

        SetOwnerWithoutReloadCheck(owner);
    }

    // ImageLib.pas:1473
    public override GraphicsResult RemapToPixelFormat(PixelFormat pixelFormatId)
    {
        GraphicsResult result = GraphicsResult.Ok;
        int index = Count;
        while (index != 0 && result == GraphicsResult.Ok)
        {
            index -= 1;
            result = Images[index].RemapToPixelFormat(pixelFormatId);
        }

        return result;
    }

    // ImageLib.pas:1486
    public override void Show(int x, int y, in LockedSurface lockedSurface)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            ImageDraw.RequiredChild(Images[i], index: i).Show(x, y, lockedSurface);
        }
    }

    // ImageLib.pas:1493
    public override void ShowOpaque(int x, int y, in LockedSurface lockedSurface)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            ImageDraw.RequiredChild(Images[i], index: i).ShowOpaque(x, y, lockedSurface);
        }
    }

    // ImageLib.pas:1500
    public override void ShowTransparent(int x, int y, in LockedSurface lockedSurface)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            ImageDraw.RequiredChild(Images[i], index: i).ShowTransparent(x, y, lockedSurface);
        }
    }

    // ImageLib.pas:1507
    public override void ShowBlended(int x, int y, in LockedSurface lockedSurface, BlendTable table)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            ImageDraw.RequiredChild(Images[i], index: i).ShowBlended(x, y, lockedSurface, table);
        }
    }

    // ImageLib.pas:1514
    public override void ShowDeviceContext(Rect? sourceRectangle, Rect? destinationRectangle, int deviceContext, Color backgroundColor)
        /* TODO: Implement Windows.WindowFromDC in the platform or editor service. */
        => throw new NotImplementedException();

    // ImageLib.pas:1550
    public override void Show(int x, int y, in LockedSurface lockedSurface, in ShowInfo showInfo)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            ImageDraw.RequiredChild(Images[i], index: i).Show(x, y, lockedSurface, showInfo);
        }
    }

    // ImageLib.pas:1557
    public override bool SupportShowMode(ShowMode showMode, PixelFormat pixelFormatId)
    {
        int index = Count;
        bool result = true;
        while (result && index != 0)
        {
            index -= 1;
            result = Images[index].SupportShowMode(showMode, pixelFormatId);
        }

        return result;
    }

    // ImageLib.pas:1570
    public override void SetLoadMode(LoadMode loadMode)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            Images[i].SetLoadMode(loadMode);
        }

        SetLoadModeWithoutOverrides(loadMode);
    }

    // ImageLib.pas:1578
    public override void ReleaseDiscardableImageData()
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            Images[i].ReleaseDiscardableImageData();
        }

        DataLoaded = false;
    }

    // ImageLib.pas:1586
    public override void LoadDiscardableImageData()
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            Images[i].LoadDiscardableImageData();
        }

        DataLoaded = true;
    }

    internal override void ReadDiscardableFrom(Stream stream)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            Images[i].ReadDiscardableFrom(stream);
        }

        DataLoaded = true;
    }

    public int Count { get; internal set; }

    public LibraryImage this[int index] => GetImage(index);

}

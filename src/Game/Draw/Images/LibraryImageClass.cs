using System.Globalization;
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.Draw.Images;

public sealed class LibraryImageClass
{
    private static readonly Catalog<TypeKey, LibraryImageClass> s_catalog = new("library image class");
    private readonly Func<CustomImageLibrary?, LibraryImage> _create;

    private LibraryImageClass(Type type, int classId, byte classVersion, string name, Func<CustomImageLibrary?, LibraryImage> create)
    {
        Type = type;
        ClassId = classId;
        ClassVersion = classVersion;
        Name = name;
        _create = create;
    }

    public Type Type { get; }
    public string StorageKey => NameTable.Stored(Type);
    public int ClassId { get; }
    public byte ClassVersion { get; }
    public string Name { get; } = "";

    public LibraryImage CreateInstance(CustomImageLibrary? owner) => _create(owner);

    public static LibraryImageClass Register<T>() where T : LibraryImage, ILibraryImageClass
        => s_catalog.Add(typeof(T), new LibraryImageClass(typeof(T), T.ClassId, T.ClassVersion, T.Name, create: T.CreateInstance));

    public static LibraryImageClass Of<T>() where T : LibraryImage, ILibraryImageClass => s_catalog[typeof(T)];
    public static LibraryImageClass Of(Type type) => s_catalog[type];

    public static IReadOnlyList<LibraryImageClass> All => s_catalog.All;

    public GraphicsResult GrabImages(in LockedSurface lockedSurface, GrabInfo grabInfo, CustomImageLibrary imageLibrary, Action<object?, int, string>? onProgress)
    {
        void Progress(int percent, string message) => onProgress?.Invoke(null, percent, message);

        Progress(10, message: "Analyzing Image..");
        LibraryImageClass? imageClass = LibraryCatalog.FindLibraryImageClass(ClassId);
        RectangleList? rectangles;
        if (grabInfo.FindRectangles)
        {
            rectangles = GetSurfaceRectangles(lockedSurface, grabInfo.TransparentColor, onProgress: null);
        }
        else
        {
            rectangles = [];
            _ = rectangles.Add(new Rectangle(0, 0, lockedSurface.Width, lockedSurface.Height));
        }

        GraphicsResult result;
        if (rectangles is not null && imageClass is not null)
        {
            for (int rectangleIndex = 0, last = rectangles.Count - 1; rectangleIndex <= last; rectangleIndex++)
            {
                if (rectangles.Count > 1)
                {
                    Progress(DelphiRounding.Round((double)(rectangleIndex * 90) / (rectangles.Count - 1)) + 10, message: $"Grabbing Image {(rectangleIndex + 1).ToString(CultureInfo.InvariantCulture)}");
                }
                else
                {
                    Progress(100, message: "Grabbing Image");
                }

                LibraryImage image = imageClass.CreateInstance(null);
                grabInfo.FileIndex = rectangleIndex;
                // The list of the found rectangles has no empty slot.
                Rectangle rectangle = rectangles.Rectangles[rectangleIndex]!;
                if (image.GrabImage(lockedSurface, rectangle: rectangle.Bounds, grabInfo))
                {
                    imageLibrary.Add(image);
                }
                else
                {
                    image.Dispose();
                }
            }

            result = GraphicsResult.Ok;
        }
        else
        {
            result = GraphicsResult.Error;
        }
        return result;
    }

    internal static RectangleList? GetSurfaceRectangles(LockedSurface lockedSurface, int transparentColor, Action<object?, int, int>? onProgress)
    {
        RectangleList rectangleList = [];
        int row = 0;
        for (int lastRow = lockedSurface.Height - 1; row <= lastRow; row++)
        {
            int y = row.TruncateToUInt16();
            int column = 0;
            for (int lastColumn = lockedSurface.Width - 1; column <= lastColumn; column++)
            {
                int x = column.TruncateToUInt16();
                if (GetPixel(x, y) == transparentColor)
                {
                    Rectangle? rectangle = FindRectangle(x, y);
                    if (rectangle is not null)
                    {
                        _ = rectangleList.Add(rectangle);
                    }
                }
            }
            if (onProgress is not null && (y % 20 == 0 || y == lockedSurface.Height - 1))
            {
                onProgress(null, DelphiRounding.Round(y * 100 / (double)(lockedSurface.Height - 1)), 0);
            }
        }
        if (rectangleList.Count == 0)
        {
            rectangleList.Dispose();
            return null;
        }
        return rectangleList;
        Rectangle? FindRectangle(int x, int y)
        {
            int width = 1;
            for (; GetPixel(x + width, y) == transparentColor && GetPixel(x + width, y + 1) != transparentColor && x + width < lockedSurface.Width - 1; width++)
            {
            }
            if (GetPixel(x + width, y) == transparentColor && GetPixel(x + width, y + 1) == transparentColor && x + width < lockedSurface.Width - 1 && width > 1)
            {
                int height = 1;
                for (; GetPixel(x, y + height) == transparentColor && GetPixel(x + width, y + height) == transparentColor && GetPixel(x + 1, y + height) != transparentColor && GetPixel(x + width - 1, y + height) != transparentColor && y + height < lockedSurface.Height; height++)
                {
                }
                if (GetPixel(x, y + height) == transparentColor && GetPixel(x + 1, y + height) == transparentColor && GetPixel(x + width, y + height) == transparentColor && GetPixel(x + width - 1, y + height) == transparentColor && y + height < lockedSurface.Height && height > 1)
                {
                    bool isClosed = true;
                    int offset = 1;
                    while (isClosed && offset != width)
                    {
                        isClosed = GetPixel(x + offset, y + height) == transparentColor;
                        offset++;
                    }
                    if (isClosed)
                    {
                        return new Rectangle(x + 1, y + 1, x + width, y + height);
                    }
                }
            }
            return null;
        }
        int GetPixel(int x, int y)
        {
            SurfaceView view;
            switch (lockedSurface.BitCount)
            {
                case 8:
                    view = lockedSurface.View();
                    return view.Byte(x + (lockedSurface.Pitch * y));
                case 16:
                    view = lockedSurface.View();
                    return view.UInt16(x + x + (lockedSurface.Pitch * y));
                case 24:
                    {
                        if (x + 1 < lockedSurface.Width)
                        {
                            view = lockedSurface.View();
                            return (int)(view.Dword(x + x + x + (lockedSurface.Pitch * y)) & 0xFF_FF_FF);
                        }
                        int offset = x + x + x + (lockedSurface.Pitch * y);
                        view = lockedSurface.View();
                        ushort lowWord = view.UInt16(offset);
                        view = lockedSurface.View();
                        return lowWord + (view.Byte(offset + 2) << 16);
                    }
                case 32:
                    view = lockedSurface.View();
                    return (int)view.Dword((x << 2) + (lockedSurface.Pitch * y));
                default:
                    throw new NotSupportedException("PixelFormat is not supported");
            }
        }
    }
}

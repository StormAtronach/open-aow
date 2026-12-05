#nullable disable warnings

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

    public GraphicsResult GrabImages(in LockedSurface lockedSurface, GrabInfo grabInfo, CustomImageLibrary imageLibrary, Action<object, int, string>? onProgress)
    {
        void Progress(int percent, string message) => onProgress?.Invoke(null, percent, message);

        Progress(10, message: "Analyzing Image..");
        LibraryImageClass? imageClass = LibraryCatalog.FindLibraryImageClass(ClassId);
        RectangleList? rects;
        if (grabInfo.FindRectangles)
        {
            rects = GetSurfaceRectangles(lockedSurface, grabInfo.TransparentColor, onProgress: null);
        }
        else
        {
            rects = [];
            _ = rects.Add(new Rectangle(0, 0, lockedSurface.Width, lockedSurface.Height));
        }

        GraphicsResult result;
        if (rects is not null && imageClass is not null)
        {
            for (int i = 0, last = rects.Count - 1; i <= last; i++)
            {
                if (rects.Count > 1)
                {
                    Progress(DelphiRounding.Round((double)(i * 90) / (rects.Count - 1)) + 10, message: $"Grabbing Image {(i + 1).ToString(CultureInfo.InvariantCulture)}");
                }
                else
                {
                    Progress(100, message: "Grabbing Image");
                }

                LibraryImage image = imageClass.CreateInstance(null);
                grabInfo.FileIndex = i;
                Rectangle? rectangle = rects.Rectangles[i];
                if (image.GrabImage(lockedSurface, R: rectangle.Bounds, grabInfo))
                {
                    imageLibrary.Add(image);
                }
                else
                {
                    image?.Dispose();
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
        int i = 0;
        for (int number = lockedSurface.Height - 1; i <= number; i++)
        {
            int number2 = i.TruncateToUInt16();
            int j = 0;
            for (int number3 = lockedSurface.Width - 1; j <= number3; j++)
            {
                int x = j.TruncateToUInt16();
                if (GetPixel(x, number2) == transparentColor)
                {
                    Rectangle? rectangle = FindRectangle(x, number2);
                    if (rectangle is not null)
                    {
                        _ = rectangleList.Add(rectangle);
                    }
                }
            }
            if (onProgress is not null && (number2 % 20 == 0 || number2 == lockedSurface.Height - 1))
            {
                onProgress(null, DelphiRounding.Round(number2 * 100 / (double)(lockedSurface.Height - 1)), 0);
            }
        }
        if (rectangleList.Count == 0)
        {
            rectangleList?.Dispose();
            return null;
        }
        return rectangleList;
        Rectangle? FindRectangle(int X, int Y)
        {
            int k = 1;
            for (; GetPixel(X + k, Y) == transparentColor && GetPixel(X + k, Y + 1) != transparentColor && X + k < lockedSurface.Width - 1; k++)
            {
            }
            if (GetPixel(X + k, Y) == transparentColor && GetPixel(X + k, Y + 1) == transparentColor && X + k < lockedSurface.Width - 1 && k > 1)
            {
                int l = 1;
                for (; GetPixel(X, Y + l) == transparentColor && GetPixel(X + k, Y + l) == transparentColor && GetPixel(X + 1, Y + l) != transparentColor && GetPixel(X + k - 1, Y + l) != transparentColor && Y + l < lockedSurface.Height; l++)
                {
                }
                if (GetPixel(X, Y + l) == transparentColor && GetPixel(X + 1, Y + l) == transparentColor && GetPixel(X + k, Y + l) == transparentColor && GetPixel(X + k - 1, Y + l) == transparentColor && Y + l < lockedSurface.Height && l > 1)
                {
                    bool flag = true;
                    int number4 = 1;
                    while (flag && number4 != k)
                    {
                        flag = GetPixel(X + number4, Y + l) == transparentColor;
                        number4++;
                    }
                    if (flag)
                    {
                        return new Rectangle(X + 1, Y + 1, X + k, Y + l);
                    }
                }
            }
            return null;
        }
        int GetPixel(int X, int Y)
        {
            SurfaceView value;
            switch (lockedSurface.BitCount)
            {
                case 8:
                    value = lockedSurface.View();
                    return value.Byte(X + (lockedSurface.Pitch * Y));
                case 16:
                    value = lockedSurface.View();
                    return value.UInt16(X + X + (lockedSurface.Pitch * Y));
                case 24:
                    {
                        if (X + 1 < lockedSurface.Width)
                        {
                            value = lockedSurface.View();
                            return (int)(value.Dword(X + X + X + (lockedSurface.Pitch * Y)) & 0xFF_FF_FF);
                        }
                        int number4 = X + X + X + (lockedSurface.Pitch * Y);
                        value = lockedSurface.View();
                        ushort number5 = value.UInt16(number4);
                        value = lockedSurface.View();
                        return number5 + (value.Byte(number4 + 2) << 16);
                    }
                case 32:
                    value = lockedSurface.View();
                    return (int)value.Dword((X << 2) + (lockedSurface.Pitch * Y));
                default:
                    throw new NotSupportedException("PixelFormat is not supported");
            }
        }
    }
}

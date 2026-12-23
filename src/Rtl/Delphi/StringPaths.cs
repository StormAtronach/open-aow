using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.RtlHost;

namespace Aow.Rtl;

public static class DelphiPaths
{
    private static int Delimiter(string name, bool includesDot = false)
    {
        for (int position = name.Length; position > 0; position--)
        {
            if (name[position - 1] is '\\' or ':' || (includesDot && name[position - 1] == '.'))
            {
                return position;
            }
        }

        return 0;
    }

    public static string Combine(string? directory, string? name)
    {
        directory = RequireString(directory);
        name = RequireString(name);
        return directory.Length == 0 || directory[^1] == '\\' ? directory + name : $"{directory}\\{name}";
    }

    public static string ExtractFileName(string? name)
    {
        name = RequireString(name);
        return name[Delimiter(name)..];
    }

    public static string ExtractFileDrive(string? name)
    {
        name = RequireString(name);
        if (name.Length >= 2 && name[1] == ':')
        {
            return name[..2];
        }

        if (name.Length < 2 || name[0] != '\\' || name[1] != '\\')
        {
            return "";
        }

        int position = 3, separators = 0;
        while (position < name.Length && separators < 2)
        {
            if (name[position - 1] == '\\')
            {
                separators++;
            }

            if (separators < 2)
            {
                position++;
            }
        }
        if (position <= name.Length && name[position - 1] == '\\')
        {
            position--;
        }

        return Copy(name, index: 1, count: position);
    }

    public static string ExtractFilePath(string? name)
    {
        name = RequireString(name);
        return name[..Delimiter(name)];
    }

    public static string ExtractFileDir(string? name)
    {
        name = RequireString(name);
        int delimiter = Delimiter(name);
        if (delimiter > 1 && name[delimiter - 1] == '\\' && name[delimiter - 2] is not ('\\' or ':'))
        {
            delimiter--;
        }

        return name[..delimiter];
    }

    public static string ExtractFileExt(string? name)
    {
        name = RequireString(name);
        int delimiter = Delimiter(name, includesDot: true);
        return delimiter > 0 && name[delimiter - 1] == '.' ? name[(delimiter - 1)..] : "";
    }

    public static string ChangeFileExt(string? name, string? extension)
    {
        name = RequireString(name);
        int delimiter = Delimiter(name, includesDot: true);
        return (delimiter > 0 && name[delimiter - 1] == '.' ? name[..(delimiter - 1)] : name) + RequireString(extension);
    }

    public static string ExpandFileName(string? name)
    {
        name = RequireString(name);
        return name.Length == 0 ? "" : Files.ExpandPath(name);
    }
}

using System.Text.Json;
using Aow.Formats;
using Aow.Platform;
using Aow.Rtl;
using Aow.Rtl.Host;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aow.Headless;

internal sealed class HeadlessHost : IRtlHost, IDialogService, IClock, IShellService
{
    private readonly string _dialogFile;

    public HeadlessHost(string root, string output, string? settings, string movementSpeed = "normal", string? input = null, ILoggerFactory? loggerFactory = null)
    {
        LoggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        GameRoot = Path.GetFullPath(root);
        FilesForRun = new RunFiles(GameRoot, runDirectory: output, inputFile: input);
        _dialogFile = Path.Combine(output, "dialogs.jsonl");
        File.WriteAllText(_dialogFile, contents: "");
        File.WriteAllText(Path.Combine(output, "urls.jsonl"), contents: "");
        if (settings is not null)
        {
            foreach (JsonProperty property in JsonDocument.Parse(File.ReadAllText(settings)).RootElement.EnumerateObject())
            {
                Settings.Write(property.Name.StartsWith('\\') ? property.Name : $"\\Software\\Triumph Studios\\Age of Wonders\\{property.Name.Replace('/', '\\')}", ReadSetting(property.Name, property.Value));
            }
        }

        byte speed = movementSpeed switch
        {
            "normal" => 0,
            "fast" => 1,
            "turbo" => 2,
            _ => throw new ArgumentException("movement speed must be normal, fast or turbo")
        };
        Settings.Write(@"\Software\Triumph Studios\Age of Wonders\General\Movement Speed", new byte[] { speed });
    }

    private static object ReadSetting(string key, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            string kind = value.GetProperty("kind").GetString() ?? "";
            JsonElement data = value.GetProperty("value");
            return kind == "rectangle" && data.ValueKind == JsonValueKind.Array
                ? string.Join(",", values: data.EnumerateArray().Select(element => element.GetInt32()))
                : kind == "bytes" && data.ValueKind == JsonValueKind.String
                ? Convert.FromBase64String(data.GetString()!) : ReadSetting(key, data);
        }
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetInt32(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => value.EnumerateArray().Select(element => element.GetByte()).ToArray(),
            JsonValueKind.String => JsonSettingsStore.ReadText(key, value.GetString() ?? ""),
            JsonValueKind.Undefined or JsonValueKind.Object or JsonValueKind.Null or _ => throw new InvalidDataException("unsupported setting value")
        };
    }

    public RunFiles FilesForRun { get; }
    public IFileSystem Files => FilesForRun;
    public IDialogService Dialogs => this;
    public IShellService Shell => this;
    public IClipboardService Clipboard { get; } = new MemoryClipboard();
    public IClock Clock => this;
    public ISettingsStore Settings { get; } = new MemorySettingsStore();
    public ILoggerFactory LoggerFactory { get; }
    public string GameRoot { get; }
    public string ExecutableName => Files.ExpandPath(Path.Combine(GameRoot, "AoW.exe"));
    public DateTime Now => new(2000, 1, 1, 0, 0, 0, kind: DateTimeKind.Utc);
    public uint TickCount => 0;
    public double ElapsedMilliseconds => 0;

    public void WaitMilliseconds(int milliseconds) => ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);

    public int DialogCount { get; private set; }

    // A headless run records the address and opens nothing.
    public void OpenUrl(string url)
    {
        File.AppendAllText(Path.Combine(Path.GetDirectoryName(_dialogFile)!, "urls.jsonl"), contents: $"{JsonSerializer.Serialize(new { url })}\n");
        HostLog.Information(RtlHost.LoggerFor("OpenAoW.Headless.Host"), text: $"open url: {url}");
    }

    public int Show(DialogRequest request)
    {
        DialogCount++;
        File.AppendAllText(_dialogFile, contents: $"{JsonSerializer.Serialize(new { index = DialogCount, request.Text, request.Caption, request.Flags, result = request.DefaultResult })}\n");
        HostLog.Information(RtlHost.LoggerFor("OpenAoW.Headless.Host"), text: $"dialog {DialogCount}: {request.Text} -> {request.DefaultResult}");
        return request.DefaultResult;
    }
}

internal sealed class RunFiles(string gameRoot, string runDirectory, string? inputFile = null) : IFileSystem
{
    private readonly IFileSystem _files = new LayeredFileSystem(gameRoot, userDirectory: runDirectory);
    private readonly string? _input = inputFile is null ? null : CanonicalInput(inputFile);

    // The input file is canonicalized once, where it enters. A later query in
    // another spelling of that path is the same file. A query whose lexical
    // form already matches does not walk the path again. The final link is not
    // followed, so a different final name is a different file and is not walked.
    private static string CanonicalInput(string inputFile)
    {
        string full = Path.GetFullPath(inputFile);
        try
        {
            return PhysicalFileSystem.Canonical(full, followFinalLink: false);
        }
        catch (Exception error) when (PhysicalFileSystem.IsCanonicalFailure(error))
        {
            return full;
        }
    }

    private bool IsInput(string path)
    {
        if (_input is null)
        {
            return false;
        }

        try
        {
            if (!Path.IsPathFullyQualified(path))
            {
                return false;
            }

            string full = Path.GetFullPath(path);
            return SameCanonicalInput(full, _input)
                || (SameFinalName(full, _input)
                    && SameCanonicalInput(PhysicalFileSystem.Canonical(full, followFinalLink: false), _input));
        }
        catch (Exception error) when (PhysicalFileSystem.IsCanonicalFailure(error))
        {
            return false;
        }
    }

    internal static bool SameCanonicalInput(string left, string right)
        => string.Equals(left, right, comparisonType: StringComparison.Ordinal);

    private static bool SameFinalName(string left, string right)
        => string.Equals(
            PhysicalFileSystem.FormC(Path.GetFileName(left)),
            PhysicalFileSystem.FormC(Path.GetFileName(right)),
            comparisonType: StringComparison.OrdinalIgnoreCase);

    public string? AutoSaveTarget { get; set; }
    public string CurrentDirectory => _files.CurrentDirectory;
    public string VirtualDrive => _files.VirtualDrive;

    public string ExtractRelativePath(string baseFile, string destination) => _files.ExtractRelativePath(baseFile, destination);
    public bool SetCurrentDirectory(string path) => _files.SetCurrentDirectory(path);
    public string ExpandPath(string path) => _files.ExpandPath(path);

    // A world map writes autosave.oasg and a campaign writes autosave.oacg. Both, and the original
    // extensions, belong to the day file of the run (own-formats.md 4.2).
    internal static bool IsAutosaveFile(string fileName)
    {
        string name = DelphiPaths.ExtractFileName(fileName).ToString();
        DocumentKind[] kinds = [DocumentKind.Save, DocumentKind.CampaignSave];
        foreach (DocumentKind kind in kinds)
        {
            string[] extensions = [kind.OwnExtension, kind.OriginalExtension];
            foreach (string extension in extensions)
            {
                string autosave = $"autosave{extension}";
                if (name.Equals(autosave, comparisonType: StringComparison.OrdinalIgnoreCase)
                    || name.Equals(Game.Saves.FileBoundary.TemporaryFor(autosave), comparisonType: StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The autosave and its replacement temporary go to the day file of the run.
    private string Target(string path)
    {
        if (AutoSaveTarget is null || !IsAutosaveFile(path))
        {
            return path;
        }

        string name = DelphiPaths.ExtractFileName(path).ToString();
        return name.EndsWith(value: Game.Saves.FileBoundary.TemporarySuffix, comparisonType: StringComparison.OrdinalIgnoreCase)
            ? Game.Saves.FileBoundary.TemporaryFor(AutoSaveTarget)
            : AutoSaveTarget;
    }

    public Stream Open(string path, FileOpenMode mode)
    {
        bool writing = mode == FileOpenMode.Create || ((int)mode & 3) != 0;
        // The command-line save is an explicit read-only input outside the virtual drive.
        return !writing && IsInput(path)
            ? File.Open(_input!, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.Read)
            : _files.Open(writing ? Target(path) : path, mode);
    }

    public bool ReplaceFile(string source, string target) => _files.ReplaceFile(Target(source), target: Target(target));
    public bool IsExternalPath(string path) => IsInput(path);
    public string Layer(string path) => IsInput(path) ? "input" : _files.Layer(Target(path));

    public string? UserDirectory => _files.UserDirectory;

    public string HostPath(string path) => IsInput(path) ? _input! : _files.HostPath(Target(path));
    public string? UserFolder(string path) => _files.UserFolder(path);
    public bool FileExists(string path) => IsInput(path) ? File.Exists(_input) : _files.FileExists(Target(path));
    public bool DirectoryExists(string path) => _files.DirectoryExists(path);
    public bool DeleteFile(string path) => _files.DeleteFile(Target(path));
    public bool RenameFile(string source, string target) => _files.RenameFile(source, target);
    public bool CreateDirectory(string path) => _files.CreateDirectory(path);
    public bool RemoveDirectory(string path) => _files.RemoveDirectory(path);
    public int GetAttributes(string path) => _files.GetAttributes(path);
    public int SetAttributes(string path, int attributes) => _files.SetAttributes(path, attributes);
    public DateTime? LastWriteTime(string path) => _files.LastWriteTime(path);
    public IEnumerable<RtlFileEntry> Enumerate(string directory) => _files.Enumerate(directory);
}

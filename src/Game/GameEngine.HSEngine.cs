// Translated from HSEngine.pas.
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Aow.Engine;

using Aow.Engine.Nodes;
using Aow.Engine.Storage;
using Aow.Formats;
using Aow.Formats.Tree;

using Aow.Game.Draw;
using Aow.Game.Saves;

using Aow.Game.World.Map;

using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiTextCompare;
using static Aow.Rtl.RtlHost;

namespace Aow.Game;

// _status, _hexSpriteSet, _hexSpriteMap, _hexSpriteSetSearchPath, _hssFileName, HexSpriteMapLoaded, HexSpriteMapClosing,
// FOnHSSLoaded, FOnHSSClose. The engine of the hex map: it owns the set (.hss: a 52-byte
// header, the stored set and a CRC32) and the map (.hsm: a 16-byte header and the stored map,
// compressed). the event lists are told when a map or a set is loaded or closed
public partial class GameEngine : OwningNode
{
    private GameMap? _hexSpriteMap;

    internal event EventHandler<GameMapEventArgs>? HexSpriteMapLoaded;

    internal event EventHandler<GameMapEventArgs>? HexSpriteMapClosing;

    internal event EventHandler? HexSpriteSetLoaded;

    internal event EventHandler? HexSpriteSetClosing;

    private readonly Queue<string> _deferredUserMessages = [];
    private int _userMessageHoldCount;

    public void DeferUserMessage(string message)
    {
        if (_userMessageHoldCount == 0)
        {
            LegacyApplication.ShowMessage(message);
        }
        else
        {
            _deferredUserMessages.Enqueue(message);
        }
    }

    public void HoldUserMessages() => _userMessageHoldCount++;

    public void ReleaseUserMessages() => _userMessageHoldCount--;

    public IEnumerable<string> TakeDeferredUserMessages()
    {
        while (_deferredUserMessages.Count != 0)
        {
            yield return _deferredUserMessages.Dequeue();
        }
    }

    // HSEngine.pas:5210
    // The preflight of the file boundary finishes before the current map is closed. A refused
    // file leaves the current game and the file as they were (own-formats.md 2.7 and 4.1). The
    // read is the player's read. InstallReadMap closes the installed map and raises the loaded
    // event. A player-facing load passes a list for the objects the load goes on without
    // (issue 384). A caller that passes no list still records the first dropped object. The
    // preview uses that same policy, so a file the load accepts is not refused by the preview.
    public virtual void LoadHsm(string fileName, bool edit, ProgressEvent? progress, GameProfile profile, ICollection<DroppedObject>? dropped = null)
    {
        GameMap? map = ReadGameBeside(fileName, progress: progress, profile: profile, dropped: dropped, edit: edit);
        if (map is null)
        {
            return;
        }

        InstallReadMap(map);
    }

    // Every load of a map file or of a stored map ends here. A map without a closed edge still plays, and the log says so, because a path
    // search beside that edge fails (deviations.md section 148).
    private void RaiseMapLoaded(GameMap map)
    {
        MapValidationReport report = new(new DelphiStringList());
        if (map.MapContainer is { } container)
        {
            for (int i = 0; i < container.LevelCount; i++)
            {
                _ = container.GetMapLevel(i).ValidateMapBeforeChildren(report);
            }
        }

        if (report.HasFailed)
        {
            HostLog.Warning(Logger, text: $"{map.FileName}: {report.Messages.Text}");
        }

        HexSpriteMapLoaded?.Invoke(this, e: new GameMapEventArgs(map));
    }

    // A tree load that returns nothing still leaves a located failure for the dialog
    // (own-formats.md 2.8).
    private void NoteTreeFailure(string fileName, GameProfile profile, string operation, Exception error)
        => FileBoundary.RecordLoadFailure(fileName, profile: profile, operation: operation, error: error);

    // A failed load disposes the partial map after the load error is recorded. A throw from that
    // disposal is a second failure. It is logged here and does not replace the load record. The
    // loading flag is cleared either way. When the partial map is the installed map, the slot is
    // cleared too.
    private void DiscardFailedMap(GameMap? map, bool installed)
    {
        try
        {
            map?.Dispose();
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(Logger, error: error);
        }
        finally
        {
            if (installed)
            {
                SetHexSpriteMap(null);
            }

            Status &= ~HexSpriteEngineStatuses.LoadingHsm;
        }
    }

    // Releases the installed map. Every step runs, and the first exception reaches the caller.
    // The slot is cleared when it still holds this map. A later load finds an empty slot and does
    // not dispose this map again.
    private void DisposeInstalledMap()
    {
        GameMap? map = _hexSpriteMap;
        if (map is null)
        {
            return;
        }

        TeardownSequence teardown = new();
        teardown.Step("dispose map", step: map.Dispose);
        teardown.Step("clear hex slot", step: () =>
        {
            if (_hexSpriteMap == map)
            {
                SetHexSpriteMap(null);
            }
        });
        teardown.Finish();
    }

    // The caller's list owns the player text. A null list is this load's own, and its first entry
    // becomes the located failure while the partial object still returns.
    private static void RecordOwnedDrop(string fileName, GameProfile profile, string operation, List<DroppedObject>? owned)
    {
        if (owned is { Count: > 0 })
        {
            FileBoundary.RecordDropped(fileName, profile: profile, operation: operation, dropped: owned[0]);
        }
    }

    // TAoWHSMap.ReadWrite assigns OnStreamError as the stream's error handler when the map loads
    // for editing. The tree load takes it as the load's handler (persistence-tree.md 7). Another
    // load has none, so a failed nested object is dropped and the load goes on.
    private static LoadErrorHandler? EditorErrorHandler(GameMap map)
    {
        return map is not StrategicMap strategicMap || !strategicMap.Status.Contains(HexSpriteMapStatuses.Editting)
            ? null
            : ((string message, out bool continueLoad) =>
        {
            bool handled = true;
            strategicMap.OnStreamError(message: message, handled: ref handled);
            continueLoad = handled;
        });
    }

    // HSEngine.pas:5137
    // The preview records dropped objects with the same policy as the load. A caller that passes
    // a list owns the player text. A caller that passes none still gets the first drop as the
    // located failure, and the partial map still returns.
    public virtual GameMap? CreatePreviewHsm(string fileName, GameProfile profile, ICollection<DroppedObject>? dropped = null)
        => PresentationSeedGuard.ProtectPreview(this, preview: () => CreatePreviewHsmCore(fileName, profile: profile, dropped: dropped, heldBytes: null));

    // The bytes are already in hand. The preview does not open the file.
    internal GameMap? CreatePreviewHsm(byte[] bytes, string fileName, GameProfile profile)
        => PresentationSeedGuard.ProtectPreview(this, preview: () => CreatePreviewHsmCore(fileName, profile: profile, dropped: null, heldBytes: bytes));

    internal T? CreatePreviewHsm<T>(byte[] bytes, string fileName, GameProfile profile) where T : GameMap
        => (T?)CreatePreviewHsm(bytes, fileName: fileName, profile: profile);

    private GameMap? CreatePreviewHsmCore(string fileName, GameProfile profile, ICollection<DroppedObject>? dropped, byte[]? heldBytes)
    {
        GameMap? result = null;
        Exception? surfaced = null;
        // A refused name is opened as typed, so the preview records the same failure as a refused open.
        string fullName;
        try
        {
            fullName = ExpandFileName(fileName);
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
        {
            fullName = fileName;
        }

        List<DroppedObject>? owned = null;
        ICollection<DroppedObject> drops = dropped ?? (owned = []);
        GameFileTree? tree = heldBytes is null
            ? FileBoundary.Open(fullName, profile: profile, operation: "preview")
            : FileBoundary.Open(heldBytes, fileName: fullName, profile: profile, operation: "preview");
        if (tree == null)
        {
            return null;
        }

        try
        {
            result = CreateEngineObject<GameMap>(tree.ClassId, owner: this);
            result.FileName = ExpandFileName(fileName);
            Status |= HexSpriteEngineStatuses.LoadingHsm;
            try
            {
                ReadTree(tree, objectValue: result, progress: null, preview: true, dropped: drops);
                FailPreviewRead?.Invoke(result);
                RecordOwnedDrop(fullName, profile, operation: "preview", owned: owned);
            }
            catch (Exception error)
            {
                NoteTreeFailure(fullName, profile: profile, operation: "preview", error: error);
                DiscardFailedMap(result, installed: false);
                if (heldBytes is not null)
                {
                    surfaced = error;
                }

                result = null;
            }
            finally
            {
                Status &= ~HexSpriteEngineStatuses.LoadingHsm;
            }
        }
        catch (Exception error)
        {
            NoteTreeFailure(fullName, profile: profile, operation: "preview", error: error);
            HostLog.FallbackAtCallSite(Logger, error: error);
            if (heldBytes is not null)
            {
                surfaced = error;
            }
        }

        if (surfaced is not null)
        {
            ExceptionDispatchInfo.Capture(surfaced).Throw();
        }

        return result;
    }

    // The file stores the previewed map. A file that stores another map class throws, the same way
    // the call site did.
    public T? CreatePreviewHsm<T>(string fileName, GameProfile profile, ICollection<DroppedObject>? dropped = null) where T : GameMap
        => (T?)CreatePreviewHsm(fileName, profile: profile, dropped: dropped);

    // HSEngine.pas:5291
    // The tree of the map goes to the file boundary, which writes the document, so a failed
    // conversion or write keeps the old file (own-formats.md 4.2). The header's class is the
    // stored class of the map.
    public virtual void SaveHsm(string fileName, ProgressEvent? progress, GameProfile profile)
    {
        if (_hexSpriteMap is not null)
        {
            bool modified = _hexSpriteMap.Status.Contains(HexSpriteMapStatuses.Modified);
            Status |= HexSpriteEngineStatuses.SavingHsm;
            try
            {
                FileBoundary.Save(fileName, profile: profile, root: _hexSpriteMap, progress: progress);
            }
            catch
            {
                _hexSpriteMap.RestoreModified(modified);
                throw;
            }
            finally
            {
                Status &= ~HexSpriteEngineStatuses.SavingHsm;
            }
        }
    }

    // HSEngine.pas:5093
    public virtual void CloseHss()
    {
        EventHandler? handlers = HexSpriteSetClosing;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(HexSpriteSetClosing));
        handlers?.Invoke(this, e: EventArgs.Empty);
        GamePack.Clear();
        HssFileName = "noname.hss";
    }

    // HSEngine.pas:4967
    public DelphiStringList GetHexSpriteSetFiles(string mask)
    {
        DelphiStringList files;
        void Search(string directory)
        {
            foreach (RtlFileEntry entry in Files.FindEntries(directory + mask, attributes: 0b0011_1111 & ~0b0001_0000))
            {
                HssHeader header = default;
                // An own scenario set lists the 52-byte header of its validated image, or the header
                // taken from the document when that image cannot carry the set (own-formats.md 4.1).
                FileLogRecord? previousFailure = FileBoundary.LastFailure;
                byte[] head = FileBoundary.ListingHeader(directory + entry.Name, profile: GameProfile.ScenarioSet, count: 52);
                if (head.Length != 52 && FileBoundary.LastFailure is { } failure && !ReferenceEquals(previousFailure, failure))
                {
                    DeferUserMessage($"The scenario set {entry.Name} was not loaded: {failure.Report.Error?.Message}");
                }

                if (head.Length == 52)
                {
                    header = MemoryMarshal.Read<HssHeader>(head);
                }

                if (header.Id == "HSS\0")
                {
                    _ = files.Add($"{header.Name}|{directory}{entry.Name}");
                }
            }

            DelphiStringList directories = [];
            foreach (RtlFileEntry entry in Files.FindEntries($"{directory}*.*", attributes: 16))
            {
                if ((entry.Attribute & 0b0001_0000) != 0 && entry.Name != "." && entry.Name != "..")
                {
                    _ = directories.Add($"{directory}{entry.Name}\\");
                }
            }

            for (int i = 0, last = directories.Count - 1; i <= last; i++)
            {
                Search(directories[i]);
            }
        }

        files = [];
        Search(StartupDirectory);
        return files;
    }

    // HSEngine.pas:5024
    // The preflight raises before the current set is cleared (own-formats.md 2.7). It checked the
    // header and the CRC of an original, so the set loads through the tree of the validated
    // document.
    public void LoadHss(string fileName, bool edit, ProgressEvent? progress, GameProfile profile)
    {
        GameFileTree tree = FileBoundary.OpenOrRaise(ExpandFileName(fileName), profile: profile);
        GamePack.Clear();
        // The name is read through the Delphi path routines, so it keeps the Delphi form
        // on every platform, as the startup directory does.
        HssFileName = ExpandFileName(fileName).Replace('/', '\\');
        Status |= HexSpriteEngineStatuses.LoadingHss;
        try
        {
            List<DroppedObject> owned = [];
            try
            {
                ReadTree(tree, objectValue: GamePack, progress: progress, dropped: owned);
            }
            catch (ConversionException error)
            {
                HssFileName = "noname.hss";
                throw FileBoundary.TreeFailure(ExpandFileName(fileName), profile, error);
            }
            RecordOwnedDrop(ExpandFileName(fileName), profile, operation: "open", owned: owned);
            ActivateEngineObject(GamePack);
            IEngineAttachment.WalkRegisterWithControls(GamePack);
            IEngineAttachment.WalkRegisterWithControls(ControlNode);
            EventHandler? handlers = HexSpriteSetLoaded;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(HexSpriteSetLoaded));
            handlers?.Invoke(this, e: EventArgs.Empty);
        }
        finally
        {
            Status &= ~HexSpriteEngineStatuses.LoadingHss;
        }
    }

    // HSEngine.pas:5060
    // The header names the set as the original header does, a short string of at most 40
    // characters. The file boundary writes the header and the tree of the set.
    public void SaveHss(string fileName, ProgressEvent? progress, GameProfile profile)
    {
        HssHeader header = default;
        if (GamePackOrNull is not null)
        {
            header.Name = GamePack.Name;
            string previousName = HssFileName;
            // The set refers to its files by the name of its own file, so the write needs the new
            // name. A save that fails puts the old one back. The name is read through the Delphi
            // path routines, so it keeps the Delphi form on every platform, as the startup
            // directory does.
            HssFileName = ExpandFileName(fileName).Replace('/', '\\');
            Status |= HexSpriteEngineStatuses.SavingHss;
            try
            {
                FileBoundary.Save(HssFileName, profile: profile, root: GamePack, progress: progress, headerName: header.Name);
            }
            catch
            {
                HssFileName = previousName;
                throw;
            }
            finally
            {
                Status &= ~HexSpriteEngineStatuses.SavingHss;
            }
        }
    }

    // HSEngine.pas:5171
    public GameMap? LoadHsmMap(string fileName, bool edit, ProgressEvent? progress, GameProfile profile, ICollection<DroppedObject>? dropped = null)
    {
        GameMap? result = null;
        string fullName = ExpandFileName(fileName);
        List<DroppedObject>? owned = null;
        ICollection<DroppedObject> drops = dropped ?? (owned = []);
        GameFileTree? tree = FileBoundary.Open(fullName, profile: profile);
        if (tree == null)
        {
            return null;
        }

        try
        {
            result = CreateEngineObject<GameMap>(tree.ClassId, owner: null);
            result.FileName = fullName;
            Status |= HexSpriteEngineStatuses.LoadingHsm;
            if (edit)
            {
                result.Status |= HexSpriteMapStatuses.Editting;
            }

            try
            {
                result.SetProgressHandler(progress);
                ReadTree(tree, objectValue: result, progress: progress, onError: EditorErrorHandler(result), dropped: drops);
                FailMapActivation?.Invoke(result);
                ActivateEngineObject(result);
                result.SetProgressHandler(null);
                RaiseMapLoaded(result);
                RecordOwnedDrop(fullName, profile, operation: "open", owned: owned);
            }
            catch (Exception error)
            {
                NoteTreeFailure(fullName, profile: profile, operation: "open", error: error);
                DiscardFailedMap(result, installed: false);
                result = null;
            }
            finally
            {
                Status &= ~HexSpriteEngineStatuses.LoadingHsm;
            }
        }
        catch (Exception error)
        {
            NoteTreeFailure(fullName, profile: profile, operation: "open", error: error);
            HostLog.FallbackAtCallSite(Logger, error: error);
        }

        return result;
    }

    // The file stores the map. A file that stores another map class throws, the same way the call site did.
    public T? LoadHsmMap<T>(string fileName, bool edit, ProgressEvent? progress, GameProfile profile, ICollection<DroppedObject>? dropped = null)
        where T : GameMap
        => (T?)LoadHsmMap(fileName, edit: edit, progress: progress, profile: profile, dropped: dropped);

    // Reads and activates a map beside the installed one. A failure disposes only the new map
    // and leaves the installed map in place. The loaded event waits for InstallReadMap.
    public virtual GameMap? ReadGameBeside(string fileName, ProgressEvent? progress, GameProfile profile, ICollection<DroppedObject>? dropped = null, bool edit = false)
    {
        GameMap? result = null;
        string fullName;
        try
        {
            fullName = ExpandFileName(fileName);
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
        {
            fullName = fileName;
        }

        List<DroppedObject>? owned = null;
        ICollection<DroppedObject> drops = dropped ?? (owned = []);
        GameFileTree? tree = FileBoundary.Open(fullName, profile: profile);
        if (tree == null)
        {
            return null;
        }

        GameMap? previousMap = _hexSpriteMap;
        bool swapped = false;
        try
        {
            result = CreateEngineObject<GameMap>(tree.ClassId, owner: this);
            result.FileName = fullName;
            Status |= HexSpriteEngineStatuses.LoadingHsm;
            if (edit)
            {
                result.Status |= HexSpriteMapStatuses.Editting;
            }
            // Sign text and activation run while the map being read is the current map.
            // The installed map is put back before this returns.
            SetHexSpriteMap(result);
            swapped = true;
            try
            {
                result.SetProgressHandler(progress);
                ReadTree(tree, objectValue: result, progress: progress, onError: EditorErrorHandler(result), dropped: drops);
                FailMapActivation?.Invoke(result);
                ActivateEngineObject(result);
                result.SetProgressHandler(null);
                RecordOwnedDrop(fullName, profile, operation: "open", owned: owned);
            }
            catch (Exception error)
            {
                NoteTreeFailure(fullName, profile: profile, operation: "open", error: error);
                result?.SetProgressHandler(null);
                DiscardFailedMap(result, installed: false);
                result = null;
                RestoreInstalledMap(previousMap);
                swapped = false;
            }
            finally
            {
                Status &= ~HexSpriteEngineStatuses.LoadingHsm;
                if (result is not null)
                {
                    result.SetProgressHandler(null);
                    RestoreInstalledMap(previousMap);
                    swapped = false;
                }
            }
        }
        catch (Exception error)
        {
            NoteTreeFailure(fullName, profile: profile, operation: "open", error: error);
            if (swapped)
            {
                RestoreInstalledMap(previousMap);
            }

            DiscardFailedMap(result, installed: false);
            result = null;
            HostLog.FallbackAtCallSite(Logger, error: error);
        }

        return result;
    }

    // HSEngine.pas:5251
    // The stream holds an original map file (a map a network host sent) or the map's own document.
    // An image inflates and the original backend reads its root. A document is read through the
    // document backend, which keeps port-only state. A network map is an image.
    // A player-facing load passes a list for the objects the load goes on without (issue 384).
    // The read finishes beside the installed map. A failure leaves that map in place.
    public bool LoadHsmFromStream(Stream stream, bool edit, ProgressEvent? progress, ICollection<DroppedObject>? dropped = null)
    {
        List<DroppedObject>? owned = null;
        ICollection<DroppedObject> drops = dropped ?? (owned = []);
        string streamFile = Campaign != null && Campaign.FileName != null && Campaign.FileName.Length > 0 ? Campaign.FileName : "campaign-map";
        GameMap? map = ReadDetachedMap(stream, dropped: drops, fileName: streamFile, progress: progress, edit: edit);
        if (map is null)
        {
            return false;
        }

        InstallReadMap(map);
        RecordOwnedDrop(streamFile, profile: GameProfile.WorldMap, operation: "open", owned: owned);
        return true;
    }

    // Reads a campaign map into a new object. For that read the new object is the current map,
    // so sign text-seen bits load, and activation runs there too. The installed map is current
    // again when this returns. A failure disposes only the new object and returns null. A
    // dropped child stays on the caller's list and the partial map returns.
    public GameMap? ReadDetachedMap(NestedDocumentNode? document, ICollection<DroppedObject> dropped, string fileName, ProgressEvent? progress = null, bool edit = false)
        => ReadDetachedMap(open: () => OpenNestedMap(document), dropped: dropped, fileName: fileName, progress: progress, edit: edit);

    // The same read of a map that a stream holds.
    public GameMap? ReadDetachedMap(Stream stream, ICollection<DroppedObject> dropped, string fileName, ProgressEvent? progress = null, bool edit = false)
        => ReadDetachedMap(open: () => OpenStreamMap(stream), dropped: dropped, fileName: fileName, progress: progress, edit: edit);

    private static GameFileTree OpenNestedMap(NestedDocumentNode? document)
        => document is null
            ? throw new ConversionException(new FormatDiagnostic(Codes.MissingMember, Message: "The campaign holds no map."))
            : GameBoundary.ReadNested(document);

    private static GameFileTree OpenStreamMap(Stream stream)
    {
        using CompressStream compressed = new();
        stream.Position = 0;
        compressed.LoadFromStream(stream, byteLimit: FormatLimits.Default.DecompressedBytes);
        byte[] payload = compressed.ToArray();
        return IsOwnMapDocument(payload)
            ? ReadOwnMap(payload)
            : GameBoundary.ReadImageTree(payload, use: GameProfile.WorldMap);
    }

    private GameMap? ReadDetachedMap(Func<GameFileTree> open, ICollection<DroppedObject> dropped, string fileName, ProgressEvent? progress, bool edit)
    {
        GameMap? result = null;
        GameMap? previousMap = _hexSpriteMap;
        bool swapped = false;
        try
        {
            GameFileTree tree = open();
            result = CreateEngineObject<GameMap>(tree.ClassId, owner: this);
            Status |= HexSpriteEngineStatuses.LoadingHsm;
            if (edit)
            {
                result.Status |= HexSpriteMapStatuses.Editting;
            }

            // Sign text-seen bits load only while the map being read is the current map.
            // Activation runs in that same window. The installed map is put back before
            // this returns, and it is disposed only when the caller installs a map this
            // read returned.
            SetHexSpriteMap(result);
            swapped = true;
            try
            {
                result.SetProgressHandler(progress);
                ReadTree(tree, objectValue: result, progress: progress, onError: EditorErrorHandler(result), dropped: dropped);
                FailMapActivation?.Invoke(result);
                ActivateEngineObject(result);
            }
            catch (Exception error)
            {
                NoteTreeFailure(fileName, profile: GameProfile.WorldMap, operation: "open", error: error);
                result.SetProgressHandler(null);
                DiscardFailedMap(result, installed: false);
                result = null;
                RestoreInstalledMap(previousMap);
                swapped = false;
            }
            finally
            {
                result?.SetProgressHandler(null);
                Status &= ~HexSpriteEngineStatuses.LoadingHsm;
                if (result is not null)
                {
                    RestoreInstalledMap(previousMap);
                    swapped = false;
                }
            }
        }
        catch (Exception error)
        {
            NoteTreeFailure(fileName, profile: GameProfile.WorldMap, operation: "open", error: error);
            if (swapped)
            {
                RestoreInstalledMap(previousMap);
            }

            DiscardFailedMap(result, installed: false);
            result = null;
        }

        return result;
    }

    // A test points this at a throw so a map read fails after the new map is current and
    // before activation returns. Production leaves it null.
    internal Action<GameMap>? FailMapActivation { get; set; }

    // A test throws after a preview has collected drops, so the refusal stays the failure
    // record. Production leaves it null.
    internal Action<GameMap>? FailPreviewRead { get; set; }

    // Puts the map that was installed before a detached read back in place. The new map is not
    // disposed here. A non-strategic parked map clears the strategic copy. The failure log stays,
    // because this is not a game start or a game load.
    private void RestoreInstalledMap(GameMap? previousMap) => SetHexSpriteMap(previousMap);

    // A game start or a game load clears the per-game failure log. The next failure of a site
    // logs at error again. A detached read does not call this.
    internal void NoteInstalledGame()
    {
        HostLog.ResetCaughtFailureSites();
        DrawFault.ResetForGame();
    }

    // Installs a map that was read and activated beside the current one. CloseHsm raises the
    // closing event and disposes the installed map first, so a caller cannot install over a
    // live game and forget that close. Activation already ran, so a throw there never reaches
    // this method.
    public void InstallReadMap(GameMap map)
    {
        try
        {
            CloseHsm(null);
        }
        catch (Exception)
        {
            // CloseHsm threw before the new map was installed. Drop the new map. A dispose throw
            // has already cleared the hex slot. The new map can still be the combat map, and a
            // throw from the closing event leaves the old map in the hex slot.
            DiscardFailedMap(map, installed: false);
            throw;
        }

        SetHexSpriteMap(map);
        NoteInstalledGame();
        try
        {
            RaiseMapLoaded(map);
        }
        catch (Exception error) when (error is not (OutOfMemoryException or AccessViolationException))
        {
            // The map is already installed. The record names the file and the subscriber error.
            // The frame goes on with that map.
            string recordedFileName = map.FileName is { Length: > 0 } recordedName ? recordedName : "map";
            FileBoundary.RecordLoadFailure(recordedFileName, profile: GameProfile.WorldMap, operation: "open", error: error);
        }
    }

    // HSEngine.pas:5316
    // The original compresses the image of the map into the stream of the campaign. The port keeps
    // the tree of the map, and the campaign file nests it.
    private NestedDocumentNode? WriteNestedMap(ProgressEvent? progress)
    {
        if (_hexSpriteMap is null)
        {
            return null;
        }

        Status |= HexSpriteEngineStatuses.SavingHsm;
        try
        {
            ObjectNode tree = TreeWriter.Write(_hexSpriteMap, factory: new EnginePersistableFactory(this, progress: progress));
            return GameBoundary.NestMap(tree, className: NameTable.Stored(_hexSpriteMap.GetType()));
        }
        finally
        {
            Status &= ~HexSpriteEngineStatuses.SavingHsm;
        }
    }

    // An own document is not an HSM image. CompressStream leaves those bytes unchanged.
    private static bool IsOwnMapDocument(byte[] payload)
        => GameFiles.IsGzip(payload) || GameFiles.IsJsonCandidate(payload);

    private static GameFileTree ReadOwnMap(byte[] payload)
    {
        GameFileResult prepared = GameBoundary.PrepareLoad(payload, fileName: null, use: GameProfile.WorldMap, validators: FormatMapping.Validators);
        return !prepared.Succeeded
            ? throw new ConversionException(prepared.Report.Error ?? new FormatDiagnostic(Codes.Format, Message: "The campaign map document was refused."))
            : GameBoundary.ReadTree(prepared, use: GameProfile.WorldMap);
    }

    // HSEngine.pas:5341
    // Every caller derives the name (RELEASE.HSS, the set a map names), so the own sibling opens
    // first (own-formats.md 2.9).
    public void InitializeHexSpriteSet(string fileName, ProgressEvent? progress)
    {
        fileName = FileBoundary.ReadName(fileName);
        // The stored name went through ExpandFileName in LoadHss and SaveHss, in the
        // Delphi form. The candidate takes the same form before the compare. A raw
        // candidate names the set through the startup directory of the host root,
        // and a file system whose expanded form differs from that root (the layered
        // file system names its virtual drive) then misses the compare and loads
        // the set again in the middle of a map load.
        string candidate = ExpandFileName(fileName).Replace('/', '\\');
        if (GamePackOrNull is null || CompareText(candidate, HssFileName) != 0)
        {
            LoadHss(fileName, edit: false, progress, profile: GameProfile.ScenarioSet);
        }
    }

    // HSEngine.pas:5354
    public GameMap NewHsm(int classId)
    {
        DisposeInstalledMap();
        SetHexSpriteMap(CreateEngineObject<GameMap>(classId, owner: this));
        // The new map is installed above.
        _hexSpriteMap!.Status |= HexSpriteMapStatuses.Editting;
        ActivateEngineObject(_hexSpriteMap);
        NoteInstalledGame();
        HexSpriteMapLoaded?.Invoke(this, e: new GameMapEventArgs(_hexSpriteMap));
        return _hexSpriteMap;
    }

    public HexSpriteEngineStatuses Status { get; private set; }
    public GameMap? HexSpriteMap { get => _hexSpriteMap; internal set => SetHexSpriteMap(value); }

    internal void SetHexSpriteMapWithoutCurrentMap(GameMap? value) => _hexSpriteMap = value;

    public string HexSpriteSetSearchPath { get; } = "";
    public string HssFileName { get; private set; } = "";
}

using System.Reflection;
using System.Runtime.InteropServices;
using Aow.Rtl;

namespace Aow.Platform;

public sealed unsafe class TrackerSong : IDisposable
{
    private const string Library = "aow-openmpt";
    private nint _module;
    private static readonly LogCallback s_log = (_, _) => { };
    private static readonly ErrorCallback s_errorHandler = (_, _) => 2;

    public static string? LastError { get; private set; }

    private static string? s_reported;

    static TrackerSong() => NativeLibrary.SetDllImportResolver(typeof(TrackerSong).Assembly, resolver: Resolve);

    // A distribution's runtime package installs only the versioned name, the development package adds the plain one.
    internal static string[] LibraryFileNames()
        => OperatingSystem.IsWindows()
            ? ["openmpt.dll"]
            : OperatingSystem.IsLinux()
                ? ["libopenmpt.so.0", "libopenmpt.so"]
                : OperatingSystem.IsAndroid()
                    ? ["libopenmpt.so"]
                    : OperatingSystem.IsIOS()
                        ? [Path.Combine("Frameworks", "openmpt.framework", "openmpt")]
                        : ["libopenmpt.0.dylib", "libopenmpt.dylib"];

    // The resolver keeps the handle. A probe passes release and drops it. One load serves both.
    internal static bool TryLoad(Assembly assembly, DllImportSearchPath? path, bool release, out nint handle)
    {
        foreach (string file in LibraryFileNames())
        {
            if (NativeLibrary.TryLoad(Path.Combine(AppContext.BaseDirectory, file), handle: out handle)
                || NativeLibrary.TryLoad(file, assembly: assembly, searchPath: path, handle: out handle))
            {
                if (release)
                {
                    NativeLibrary.Free(handle);
                    handle = 0;
                }

                return true;
            }
        }

        handle = 0;
        return false;
    }

    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? path)
        => name != Library
            ? 0
            : TryLoad(assembly, path: path, release: false, handle: out nint handle)
                ? handle
                : throw new DllNotFoundException($"Music is silent: {LibraryFileNames()[0]} is missing. Install the native libopenmpt libraries next to the game or system-wide.");

    private TrackerSong(nint module) => _module = module;

    public static TrackerSong? Load(ReadOnlySpan<byte> bytes, bool loop = false)
    {
        try
        {
            int code = 0;
            nint message = 0;
            nint result;
            fixed (byte* data = bytes)
            {
                result = Create(data, size: (nuint)bytes.Length, s_log, logUser: 0, error: s_errorHandler, errorUser: 0, code: &code, message: &message, controls: 0);
            }

            string? detail = message == 0 ? null : Marshal.PtrToStringUTF8(message);
            if (message != 0)
            {
                FreeString(message);
            }

            if (result == 0)
            {
                throw new InvalidDataException($"libopenmpt failed to load the song ({code}): {detail}");
            }

            TrackerSong song = new(result);
            song.SetLoop(loop);
            LastError = null;
            return song;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or InvalidDataException)
        {
            LastError = error.Message;
            if (LastError != s_reported)
            {
                HostLog.Warning(RtlHost.Logger, text: s_reported = LastError);
            }

            return null;
        }
    }

    public int Order
    {
        get
        {
            Check();
            return GetOrder(_module);
        }
        set
        {
            Check();
            _ = SetOrder(_module, order: value, row: 0);
        }
    }

    public int Speed
    {
        get
        {
            Check();
            return GetSpeed(_module);
        }
    }

    public void SetLoop(bool loop)
    {
        Check();
        _ = SetRepeat(_module, count: loop ? -1 : 0);
    }

    public int Render(int rate, Span<float> stereo)
    {
        Check();
        if (rate <= 0 || stereo.Length % 2 != 0)
        {
            throw new ArgumentException("Expected stereo frames at a positive rate.");
        }

        int count;
        fixed (float* data = stereo)
        {
            count = checked((int)Read(_module, rate, count: (nuint)(stereo.Length / 2), buffer: data));
        }

        return GetError(_module) != 0 ? throw new InvalidDataException("libopenmpt failed while rendering the song.") : count;
    }

    private void Check() => ObjectDisposedException.ThrowIf(_module == 0, instance: this);

    public void Dispose()
    {
        if (_module != 0)
        {
            Destroy(_module);
            _module = 0;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void LogCallback(nint message, nint user);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ErrorCallback(int error, nint user);

    [DllImport(Library, EntryPoint = "openmpt_module_create_from_memory2", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint Create(byte* data, nuint size, LogCallback log, nint logUser, ErrorCallback error, nint errorUser, int* code, nint* message, nint controls);
    [DllImport(Library, EntryPoint = "openmpt_free_string", CallingConvention = CallingConvention.Cdecl)] private static extern void FreeString(nint value);
    [DllImport(Library, EntryPoint = "openmpt_module_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void Destroy(nint module);
    [DllImport(Library, EntryPoint = "openmpt_module_error_get_last", CallingConvention = CallingConvention.Cdecl)] private static extern int GetError(nint module);
    [DllImport(Library, EntryPoint = "openmpt_module_set_repeat_count", CallingConvention = CallingConvention.Cdecl)] private static extern int SetRepeat(nint module, int count);
    [DllImport(Library, EntryPoint = "openmpt_module_read_interleaved_float_stereo", CallingConvention = CallingConvention.Cdecl)] private static extern nuint Read(nint module, int rate, nuint count, float* buffer);
    [DllImport(Library, EntryPoint = "openmpt_module_get_current_order", CallingConvention = CallingConvention.Cdecl)] private static extern int GetOrder(nint module);
    [DllImport(Library, EntryPoint = "openmpt_module_set_position_order_row", CallingConvention = CallingConvention.Cdecl)] private static extern double SetOrder(nint module, int order, int row);
    [DllImport(Library, EntryPoint = "openmpt_module_get_current_speed", CallingConvention = CallingConvention.Cdecl)] private static extern int GetSpeed(nint module);
}

using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using HexaGen.Runtime;

namespace NvVkCommon.Overlay;

/// <summary>
/// Dear ImGui's library (<c>cimgui.so</c>, from the Hexa.NET.ImGui package), loaded once for the process, by the full
/// name of its file and with its own definitions before the process's.
/// <para>
/// The library exports every function of Dear ImGui and calls its own through the PLT. In a process that already
/// exports those names (a game built with its own Dear ImGui, another overlay that does not hide its copy) the
/// dynamic linker would bind this library's calls to the other copy, which is another version with other structures.
/// <c>RTLD_DEEPBIND</c> makes the library look in itself first.
/// </para>
/// </summary>
public static unsafe partial class ImGuiLibrary
{
    /// <summary>
    /// The Dear ImGui the binding was generated from. The binding reads and writes the toolkit's structures by their
    /// layout in this version, so a library of any other is refused.
    /// </summary>
    public const string Version = "1.92.2b";

    /// <summary>The library's file, as the package names it.</summary>
    public const string FileName = "cimgui.so";

    private const int Now = 0x2;
    private const int DeepBind = 0x8;

    private static readonly Lock Gate = new();
    private static nint _handle;
    private static string? _problem;

    /// <summary>The library is loaded and Dear ImGui can be called.</summary>
    public static bool IsLoaded => Volatile.Read(ref _handle) != 0;

    /// <summary>
    /// Loads the library from <paramref name="path"/>, which must be the full name of the file: nothing is searched
    /// for. Once loaded it stays, and later calls return true whatever they name. A failure is remembered too: the
    /// file is tried once in the life of the process.
    /// </summary>
    /// <param name="path">The full name of <c>cimgui.so</c>.</param>
    /// <param name="problem">Why it could not be loaded, in a sentence for the log.</param>
    public static bool TryLoad(string path, out string? problem)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        lock (Gate)
        {
            if (_handle != 0 || _problem is not null)
            {
                problem = _problem;
                return _handle != 0;
            }

            if (!OperatingSystem.IsLinux())
            {
                problem = _problem = "Dear ImGui's library is loaded on Linux only";
                return false;
            }

            if (!Path.IsPathFullyQualified(path))
            {
                problem = _problem = $"{path} is not the full name of a file";
                return false;
            }

            var handle = Open(path, Now | DeepBind);
            if (handle == 0)
            {
                var error = Error();
                problem = _problem = error == 0 ? $"{path} could not be loaded" : Marshal.PtrToStringUTF8(error);
                return false;
            }

#pragma warning disable CA1031 // Whatever the binding throws while it looks up its functions: the menu is not to be had, and the game goes on.
            try
            {
                LibraryLoader.InterceptLibraryLoad += Intercept;
                _handle = handle;
                // The binding looks up every function when it is first touched: here, not in the middle of a frame.
                var version = ImGui.GetVersionS();
                if (version != Version)
                {
                    // Left loaded and never called again: closing it would run destructors for nothing.
                    _handle = 0;
                    problem = _problem = $"{path} is Dear ImGui {version}, and this was built for {Version}";
                    return false;
                }
            }
            catch (Exception e)
            {
                _handle = 0;
                problem = _problem = $"{path} is not the Dear ImGui this was built for: {e.GetType().Name}";
                return false;
            }
#pragma warning restore CA1031

            problem = null;
            return true;
        }
    }

    /// <summary>
    /// Where the library is for a layer: where the environment variable <paramref name="variable"/> says, or beside the
    /// file this code was loaded from, or in <paramref name="directory"/>. It is then loaded by its whole path, never by a
    /// name the game's own libraries could answer to.
    /// </summary>
    /// <param name="variable">The environment variable that names it, for a layer that is run from where it was built.</param>
    /// <param name="directory">Where the layer is installed to; null when there is no such place.</param>
    /// <param name="problem">What is wrong with what the variable says. Null when it says nothing.</param>
    /// <returns>Null when it is in none of them.</returns>
    public static string? Find(string variable, string? directory, out string? problem)
    {
        problem = null;
        if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } named)
        {
            if (Path.IsPathFullyQualified(named) && File.Exists(named))
            {
                return named;
            }

            problem = $"{variable} names {named}, which is not there{(Path.IsPathFullyQualified(named) ? string.Empty : " (it must be a whole path)")}";
            return null;
        }

        if (OwnDirectory() is { } beside && Path.Combine(beside, FileName) is var first && File.Exists(first))
        {
            return first;
        }

        return directory is not null && Path.Combine(directory, FileName) is var installed && File.Exists(installed) ? installed : null;
    }

    private static bool Intercept(string libraryName, out nint pointer)
    {
        pointer = _handle;
        return pointer != 0 && libraryName.Contains("cimgui", StringComparison.Ordinal);
    }

    [LibraryImport("libc", EntryPoint = "dlopen", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "dlerror")]
    private static partial nint Error();

    /// <summary>The directory of the file this code was loaded from, when the dynamic linker knows it.</summary>
    private static string? OwnDirectory()
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        try
        {
            delegate* unmanaged<void> here = &Anchor;
            if (dladdr((nint)here, out var found) == 0 || found.FileName == 0 || Marshal.PtrToStringUTF8(found.FileName) is not { Length: > 0 } file)
            {
                return null;
            }

            return Path.GetDirectoryName(Path.GetFullPath(file));
        }
#pragma warning disable CA1031 // Not knowing is an answer.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    [UnmanagedCallersOnly]
    private static void Anchor()
    {
    }

    [LibraryImport("libc", EntryPoint = "dladdr")]
    private static partial int dladdr(nint address, out LinkerInfo info);

    /// <summary>The C library's <c>Dl_info</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct LinkerInfo
    {
        public nint FileName;
        public nint FileBase;
        public nint SymbolName;
        public nint SymbolAddress;
    }
}

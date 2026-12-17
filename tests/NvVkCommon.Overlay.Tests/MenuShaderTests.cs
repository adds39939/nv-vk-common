using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NvVkCommon.Overlay.Tests;

/// <summary>
/// The menu's SPIR-V as this library embeds it: the checked-in files, SPIR-V 1.0, with the push constants where the
/// struct that fills them has them. None of this needs a GPU.
/// </summary>
public class MenuShaderTests
{
    private static readonly string[] Shaders = ["menu.vert.spv", "menu.frag.spv"];

    /// <summary><c>native/shaders</c> of the checkout these tests were built from, or null when they run from somewhere else.</summary>
    private static string? ShaderDirectory()
    {
        for (var directory = AppContext.BaseDirectory; !string.IsNullOrEmpty(directory); directory = Path.GetDirectoryName(directory))
        {
            if (File.Exists(Path.Combine(directory, "NvVkCommon.slnx")))
            {
                var shaders = Path.Combine(directory, "native", "shaders");
                return Directory.Exists(shaders) ? shaders : null;
            }
        }

        return null;
    }

    [Fact]
    public void Embedded_spirv_is_the_checked_in_spirv()
    {
        var directory = ShaderDirectory();
        if (directory is null)
        {
            Assert.Skip("the source tree is not where these tests were built");
        }

        foreach (var name in Shaders)
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(directory, "spirv", name)), MenuResources.Shader(name));
        }
    }

    /// <summary>
    /// Compiles the sources again and compares bytes, but only with the compiler that made the checked-in files: another
    /// version may well emit different, equally good SPIR-V, and that is not staleness.
    /// </summary>
    [Fact]
    public void Checked_in_spirv_is_up_to_date_with_the_sources()
    {
        var directory = ShaderDirectory();
        if (directory is null || OperatingSystem.IsWindows())
        {
            Assert.Skip("needs the source tree and bash");
        }

        var version = Run("glslangValidator", "--version");
        if (version is null)
        {
            Assert.Skip("glslangValidator is not installed");
        }

        var recorded = File.ReadAllText(Path.Combine(directory, "spirv", "COMPILER")).Trim();
        var installed = version.Split('\n')[0].Trim();
        if (recorded != installed)
        {
            Assert.Skip($"installed compiler '{installed}' differs from the one that generated the SPIR-V ('{recorded}')");
        }

        var output = Directory.CreateTempSubdirectory("nv-vk-common-spirv-").FullName;
        try
        {
            Assert.NotNull(Run("bash", Path.Combine(directory, "build.sh"), output));
            var checkedIn = Directory.GetFiles(Path.Combine(directory, "spirv"), "*.spv").Select(Path.GetFileName).Order().ToArray();
            Assert.Equal(checkedIn, Directory.GetFiles(output, "*.spv").Select(Path.GetFileName).Order());
            foreach (var name in checkedIn)
            {
                Assert.True(
                    File.ReadAllBytes(Path.Combine(directory, "spirv", name!)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(output, name!))),
                    $"native/shaders/spirv/{name} is stale: run native/shaders/build.sh");
            }
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    [Fact]
    public void The_shaders_are_SPIRV_1_0()
    {
        foreach (var name in Shaders)
        {
            var words = MemoryMarshal.Cast<byte, uint>(MenuResources.Shader(name));
            Assert.Equal(0x07230203u, words[0]);
            Assert.Equal(0x00010000u, words[1]);
        }
    }

    /// <summary>Both stages declare the same block, and its members are where <see cref="MenuConstants"/> has them.</summary>
    [Fact]
    public unsafe void The_push_constants_are_laid_out_as_the_struct_that_fills_them()
    {
        const uint OpMemberDecorate = 72;
        const uint DecorationOffset = 35;
        foreach (var name in Shaders)
        {
            var words = MemoryMarshal.Cast<byte, uint>(MenuResources.Shader(name));
            var offsets = new SortedDictionary<uint, uint>();
            for (var i = 5; i < words.Length;)
            {
                var count = (int)(words[i] >> 16);
                Assert.True(count > 0);
                if ((words[i] & 0xFFFF) == OpMemberDecorate && words[i + 3] == DecorationOffset)
                {
                    // The vertex shader has a second block, gl_PerVertex, whose members have no offsets.
                    offsets[words[i + 2]] = words[i + 4];
                }

                i += count;
            }

            static uint At(string field) => (uint)Marshal.OffsetOf<MenuConstants>(field);
            Assert.Equal([At(nameof(MenuConstants.Scale)), At(nameof(MenuConstants.Translate)), At(nameof(MenuConstants.White)), At(nameof(MenuConstants.Encoding))], offsets.Values);
            Assert.Equal([0u, 8u, 16u, 20u], offsets.Values);
        }

        Assert.Equal(24, sizeof(MenuConstants));
    }

    [Fact]
    public void The_font_is_a_truetype_file_that_is_small()
    {
        var font = MenuResources.Font();
        Assert.Equal([0x00, 0x01, 0x00, 0x00], font[..4]);
        Assert.InRange(font.Length, 10_000, 40_000);
    }

    private static string? Run(string file, params string[] arguments)
    {
        try
        {
            var info = new ProcessStartInfo(file) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info)!;
            process.StandardInput.Close(); // the tools read no input; never hand them the test host's
            var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            var stdout = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, $"{file} failed: {stdout}{stderr.Result}");
            return stdout;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}

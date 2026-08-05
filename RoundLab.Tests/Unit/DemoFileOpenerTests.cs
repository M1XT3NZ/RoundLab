using System.Text;
using ICSharpCode.SharpZipLib.BZip2;
using Microsoft.Extensions.Logging.Abstractions;
using RoundLab.Application.Import;

namespace RoundLab.Tests.Unit;

public class DemoFileOpenerTests
{
    [Fact]
    public async Task Opens_uncompressed_pbdems2_as_is()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rl-dem-{Guid.NewGuid():N}.dem");
        var bytes = Encoding.ASCII.GetBytes("PBDEMS2\0")
            .Concat(new byte[64])
            .ToArray();
        await File.WriteAllBytesAsync(path, bytes);

        try
        {
            var opener = new DemoFileOpener(NullLogger<DemoFileOpener>.Instance);
            await using var opened = await opener.OpenAsync(path);
            Assert.False(opened.WasDecompressed);
            Assert.Equal(path, opened.ParsePath);
            Assert.Equal("none", opened.Compression);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Decompresses_bzip2_wrapped_demo()
    {
        var compressedPath = Path.Combine(Path.GetTempPath(), $"rl-dem-{Guid.NewGuid():N}.dem.bz2");
        var workDir = Path.Combine(Path.GetTempPath(), $"rl-work-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);

        var raw = Encoding.ASCII.GetBytes("PBDEMS2\0")
            .Concat(Enumerable.Repeat((byte)0xAB, 256))
            .ToArray();

        await using (var output = File.Create(compressedPath))
        await using (var bz = new BZip2OutputStream(output))
        {
            await bz.WriteAsync(raw);
        }

        // Confirm magic is BZh
        var header = new byte[3];
        await using (var fs = File.OpenRead(compressedPath))
            Assert.Equal(3, await fs.ReadAsync(header));
        Assert.Equal((byte)'B', header[0]);
        Assert.Equal((byte)'Z', header[1]);
        Assert.Equal((byte)'h', header[2]);

        try
        {
            var opener = new DemoFileOpener(NullLogger<DemoFileOpener>.Instance);
            await using var opened = await opener.OpenAsync(compressedPath, workDir);
            Assert.True(opened.WasDecompressed);
            Assert.Equal("bzip2", opened.Compression);
            Assert.True(File.Exists(opened.ParsePath));

            var magic = new byte[7];
            await using (var fs = File.OpenRead(opened.ParsePath))
                Assert.Equal(7, await fs.ReadAsync(magic));
            Assert.Equal("PBDEMS2", Encoding.ASCII.GetString(magic));
        }
        finally
        {
            File.Delete(compressedPath);
            if (Directory.Exists(workDir))
                Directory.Delete(workDir, true);
        }
    }

    [Fact]
    public void Recognizes_supported_extensions()
    {
        Assert.True(DemoFileOpener.IsSupportedDemoPath("a.dem"));
        Assert.True(DemoFileOpener.IsSupportedDemoPath("a.dem.bz2"));
        Assert.True(DemoFileOpener.IsSupportedDemoPath("a.bz2"));
        Assert.False(DemoFileOpener.IsSupportedDemoPath("a.txt"));
    }
}

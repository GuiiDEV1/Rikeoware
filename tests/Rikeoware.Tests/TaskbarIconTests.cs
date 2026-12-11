using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class TaskbarIconTests
{
    [Fact]
    public void SaveImageAsIcoCreatesValidMultiResolutionIco()
    {
        AppPaths.EnsureCreated();
        var tempPng = Path.Combine(Path.GetTempPath(), $"test_icon_{Guid.NewGuid():N}.png");
        var tempIco = Path.Combine(Path.GetTempPath(), $"test_icon_{Guid.NewGuid():N}.ico");

        try
        {
            var width = 64;
            var height = 64;
            var stride = width * 4;
            var pixels = new byte[stride * height];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = 255;     // B
                pixels[i + 1] = 100; // G
                pixels[i + 2] = 50;  // R
                pixels[i + 3] = 255; // A
            }

            var bitmap = BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, stride);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(tempPng))
            {
                encoder.Save(stream);
            }

            var pngBytes = File.ReadAllBytes(tempPng);
            TaskbarIconService.SaveImageAsIco(pngBytes, tempIco);

            Assert.True(File.Exists(tempIco));
            var icoBytes = File.ReadAllBytes(tempIco);
            Assert.True(icoBytes.Length > 22);

            Assert.Equal(0, BitConverter.ToUInt16(icoBytes, 0));
            Assert.Equal(1, BitConverter.ToUInt16(icoBytes, 2));
            var imageCount = BitConverter.ToUInt16(icoBytes, 4);
            Assert.True(imageCount >= 1, "Should contain at least 1 image frame");

            for (int i = 0; i < imageCount; i++)
            {
                var entryOffset = 6 + (i * 16);
                var bytesInRes = BitConverter.ToUInt32(icoBytes, entryOffset + 8);
                var imageOffset = BitConverter.ToUInt32(icoBytes, entryOffset + 12);

                Assert.True(bytesInRes > 0);
                Assert.True(imageOffset >= (uint)(6 + imageCount * 16));
                Assert.True(imageOffset + bytesInRes <= (uint)icoBytes.Length);
            }
        }
        finally
        {
            if (File.Exists(tempPng)) File.Delete(tempPng);
            if (File.Exists(tempIco)) File.Delete(tempIco);
        }
    }

    [Fact]
    public void LoadCustomIconReturnsNullForNonExistentOrEmptyPath()
    {
        var service = new TaskbarIconService();
        var (image1, ico1) = service.LoadCustomIcon(null);
        Assert.Null(image1);
        Assert.Null(ico1);

        var (image2, ico2) = service.LoadCustomIcon("   ");
        Assert.Null(image2);
        Assert.Null(ico2);

        var (image3, ico3) = service.LoadCustomIcon(Path.Combine(Path.GetTempPath(), "definitely_not_existing_icon_123.png"));
        Assert.Null(image3);
        Assert.Null(ico3);
    }

    [Fact]
    public void LoadCustomIconConvertsPngToIcoSuccessfully()
    {
        var tempPng = Path.Combine(Path.GetTempPath(), $"custom_icon_{Guid.NewGuid():N}.png");
        try
        {
            var width = 32;
            var height = 32;
            var stride = width * 4;
            var pixels = new byte[stride * height];
            var bitmap = BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, stride);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(tempPng))
            {
                encoder.Save(stream);
            }

            var service = new TaskbarIconService();
            var (image, icoPath) = service.LoadCustomIcon(tempPng);

            Assert.NotNull(image);
            Assert.NotNull(icoPath);
            Assert.True(File.Exists(icoPath));
            Assert.EndsWith(".ico", icoPath, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (File.Exists(tempPng)) File.Delete(tempPng);
        }
    }

    [Fact]
    public async Task ResolveIconAsyncHandlesRobloxModeGracefully()
    {
        var service = new TaskbarIconService();
        var (image, icoPath) = await service.ResolveIconAsync("Roblox", "12345", "67890", null);
        Assert.Null(image);
        Assert.Null(icoPath);
    }

    [Fact]
    public async Task ResolveUniverseFromPlaceHandlesInvalidIdsWithoutThrowing()
    {
        var service = new TaskbarIconService();
        var nullResult = await service.ResolveUniverseFromPlaceAsync(null);
        Assert.Null(nullResult);

        var emptyResult = await service.ResolveUniverseFromPlaceAsync("");
        Assert.Null(emptyResult);

        var invalidResult = await service.ResolveUniverseFromPlaceAsync("not_a_number");
        Assert.Null(invalidResult);

        var negativeResult = await service.ResolveUniverseFromPlaceAsync("-100");
        Assert.Null(negativeResult);
    }
}

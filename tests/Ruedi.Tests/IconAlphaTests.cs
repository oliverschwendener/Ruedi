using Ruedi.Core.Imaging;

namespace Ruedi.Tests;

public class IconAlphaTests
{
    [Fact]
    public void StraightAlpha_IsPremultiplied()
    {
        // Opaque white pixel + half-transparent white edge pixel (straight alpha).
        byte[] pixels = [255, 255, 255, 255, 255, 255, 255, 128];
        IconAlpha.NormalizeToPremultiplied(pixels);
        Assert.Equal(new byte[] { 255, 255, 255, 255, 128, 128, 128, 128 }, pixels);
    }

    [Fact]
    public void PremultipliedAlpha_IsLeftUntouched()
    {
        byte[] pixels = [255, 255, 255, 255, 64, 32, 100, 128];
        var expected = pixels.ToArray();
        IconAlpha.NormalizeToPremultiplied(pixels);
        Assert.Equal(expected, pixels);
    }

    [Fact]
    public void MissingAlpha_BecomesOpaque()
    {
        byte[] pixels = [10, 20, 30, 0, 40, 50, 60, 0];
        IconAlpha.NormalizeToPremultiplied(pixels);
        Assert.Equal(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, pixels);
    }

    [Fact]
    public void FullyTransparentStraightPixels_BecomeTransparentBlack()
    {
        byte[] pixels = [255, 255, 255, 255, 200, 100, 50, 0];
        IconAlpha.NormalizeToPremultiplied(pixels);
        Assert.Equal(new byte[] { 255, 255, 255, 255, 0, 0, 0, 0 }, pixels);
    }
}

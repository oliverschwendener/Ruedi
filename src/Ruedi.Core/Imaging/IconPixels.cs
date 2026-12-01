namespace Ruedi.Core.Imaging;

/// <summary>An icon as top-down, premultiplied BGRA8 pixels.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1819", Justification = "Pixel data goes to WinRT buffers as is; copying per access would cost more than it protects.")]
public sealed record IconPixels(int Width, int Height, byte[] Bgra);

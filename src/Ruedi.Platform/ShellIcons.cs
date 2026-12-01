using System.Runtime.InteropServices;
using Ruedi.Core.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;

namespace Ruedi.Platform;

/// <summary>
/// Icons as the shell shows them (Start, File Explorer), for anything with a shell parsing name: a file path,
/// "shell:AppsFolder\&lt;id&gt;", … Call on an STA thread (see <see cref="StaWorker"/>).
/// </summary>
public static unsafe class ShellIcons
{
    /// <summary>The icon of <paramref name="parsingName"/> at <paramref name="size"/> physical pixels, or null.</summary>
    public static IconPixels? Get(string parsingName, int size)
    {
        var item = CreateItem(parsingName);
        if (item is null)
        {
            return null;
        }

        try
        {
            var factory = (IShellItemImageFactory)item;
            HBITMAP hbitmap;
            factory.GetImage(new SIZE { cx = size, cy = size }, SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, &hbitmap);
            try
            {
                return ReadPixels(hbitmap);
            }
            finally
            {
                PInvoke.DeleteObject((HGDIOBJ)hbitmap.Value);
            }
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            Marshal.ReleaseComObject(item);
        }
    }

    private static IShellItem? CreateItem(string parsingName)
    {
        var iid = typeof(IShellItem).GUID;
        fixed (char* name = parsingName)
        {
            var hr = PInvoke.SHCreateItemFromParsingName(name, null, &iid, out var obj);
            return hr.Succeeded ? (IShellItem)obj : null;
        }
    }

    private static IconPixels? ReadPixels(HBITMAP hbitmap)
    {
        BITMAP bm;
        if (PInvoke.GetObject((HGDIOBJ)hbitmap.Value, sizeof(BITMAP), &bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight <= 0)
        {
            return null;
        }

        int width = bm.bmWidth, height = bm.bmHeight;
        var info = new BITMAPINFO();
        info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = width;
        info.bmiHeader.biHeight = -height; // top-down
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        info.bmiHeader.biCompression = 0; // BI_RGB

        var pixels = new byte[width * height * 4];
        var hdc = PInvoke.GetDC(HWND.Null);
        try
        {
            fixed (byte* p = pixels)
            {
                if (PInvoke.GetDIBits(hdc, hbitmap, 0, (uint)height, p, &info, DIB_USAGE.DIB_RGB_COLORS) == 0)
                {
                    return null;
                }
            }
        }
        finally
        {
            _ = PInvoke.ReleaseDC(HWND.Null, hdc);
        }

        // Most shell icons use straight alpha; XAML renders BGRA8 as premultiplied. Without this,
        // anti-aliased edges render too bright and opaque (hard, jagged outlines).
        IconAlpha.NormalizeToPremultiplied(pixels);

        return new IconPixels(width, height, pixels);
    }
}

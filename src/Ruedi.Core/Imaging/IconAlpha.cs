namespace Ruedi.Core.Imaging;

/// <summary>Normalizes 32-bit BGRA icon pixels from the shell to premultiplied alpha, as XAML expects.</summary>
public static class IconAlpha
{
    /// <summary>
    /// The shell hands out icons in three flavours: straight alpha (most classic and many packaged apps),
    /// premultiplied alpha, or no alpha at all (legacy icons, every alpha byte 0). This converts all of them
    /// in place to premultiplied BGRA. Straight alpha is detected by any color channel exceeding its alpha,
    /// which is impossible in premultiplied data.
    /// </summary>
    public static void NormalizeToPremultiplied(Span<byte> bgra)
    {
        var hasAlpha = false;
        var isStraight = false;
        for (var i = 0; i < bgra.Length; i += 4)
        {
            var a = bgra[i + 3];
            if (a != 0)
            {
                hasAlpha = true;
            }

            if (bgra[i] > a || bgra[i + 1] > a || bgra[i + 2] > a)
            {
                isStraight = true;
            }
        }

        if (!hasAlpha)
        {
            for (var i = 3; i < bgra.Length; i += 4)
            {
                bgra[i] = 0xFF;
            }

            return;
        }

        if (!isStraight)
        {
            return;
        }

        for (var i = 0; i < bgra.Length; i += 4)
        {
            var a = bgra[i + 3];
            if (a == 0xFF)
            {
                continue;
            }

            bgra[i] = Premultiply(bgra[i], a);
            bgra[i + 1] = Premultiply(bgra[i + 1], a);
            bgra[i + 2] = Premultiply(bgra[i + 2], a);
        }
    }

    private static byte Premultiply(byte color, byte alpha) => (byte)(((color * alpha) + 127) / 255);
}

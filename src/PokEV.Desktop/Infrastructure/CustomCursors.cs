using System.IO;
using System.Windows.Input;

namespace PokEV.Desktop.Infrastructure;

/// <summary>
/// Generates a sharp North-West diagonal arrow cursor (↖) for Ctrl-hover range selection.
/// </summary>
public static class CustomCursors
{
    public static Cursor NorthWestArrow { get; } = CreateNorthWestArrowCursor();

    private static Cursor CreateNorthWestArrowCursor()
    {
        const int size = 32;
        const int hotX = 2;
        const int hotY = 2;

        // Build a 32x32 32-bpp BGRA Windows .CUR in memory
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // ICONDIR (6 bytes)
        bw.Write((ushort)0); // reserved
        bw.Write((ushort)2); // type = 2 (CUR)
        bw.Write((ushort)1); // image count

        // ICONDIRENTRY (16 bytes)
        int andMaskStride = size / 8; // 4 bytes per row
        int xorSize = size * size * 4;
        int andSize = size * andMaskStride;
        int dibSize = 40 + xorSize + andSize;

        bw.Write((byte)size);
        bw.Write((byte)size);
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write((ushort)hotX);
        bw.Write((ushort)hotY);
        bw.Write((uint)dibSize);
        bw.Write((uint)22); // offset

        // BITMAPINFOHEADER (40 bytes)
        bw.Write((uint)40);
        bw.Write((int)size);
        bw.Write((int)(size * 2)); // XOR + AND height
        bw.Write((ushort)1);
        bw.Write((ushort)32);
        bw.Write((uint)0); // BI_RGB
        bw.Write((uint)(xorSize + andSize));
        bw.Write(0);
        bw.Write(0);
        bw.Write((uint)0);
        bw.Write((uint)0);

        // Pixel buffer (top-down in our logic, written bottom-up for DIB)
        var pixels = new uint[size * size];

        void SetPx(int x, int y, uint argb)
        {
            if ((uint)x < size && (uint)y < size)
            {
                pixels[y * size + x] = argb;
            }
        }

        const uint border = 0xFF0F172A; // Dark slate outline
        const uint fill = 0xFF2563EB;   // Vibrant blue fill

        // Draw crisp diagonal shaft pointing up-left from (21,21) to (3,3)
        for (int t = 3; t <= 21; t++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) <= 2)
                    {
                        uint col = (Math.Abs(dx) + Math.Abs(dy) == 2) ? border : fill;
                        SetPx(t + dx, t + dy, col);
                    }
                }
            }
        }

        // Draw arrowhead pointing up-left at (2,2)
        for (int y = 2; y <= 14; y++)
        {
            for (int x = 2; x <= 14; x++)
            {
                if (x + y <= 16 && (x <= 5 || y <= 5 || x + y <= 13))
                {
                    bool isEdge = x == 2 || y == 2 || (x + y >= 15);
                    SetPx(x, y, isEdge ? border : fill);
                }
            }
        }

        // Re-stroke tip cleanly
        SetPx(2, 2, border);
        SetPx(3, 3, fill);
        SetPx(4, 4, fill);

        // Write XOR pixels bottom-up
        for (int y = size - 1; y >= 0; y--)
        {
            for (int x = 0; x < size; x++)
            {
                bw.Write(pixels[y * size + x]);
            }
        }

        // Write 1-bit AND mask (0 where alpha > 0, 1 where transparent)
        for (int y = size - 1; y >= 0; y--)
        {
            uint rowBits = 0;
            for (int x = 0; x < size; x++)
            {
                if ((pixels[y * size + x] >> 24) == 0)
                {
                    rowBits |= 1u << (31 - x);
                }
            }

            bw.Write((byte)(rowBits >> 24));
            bw.Write((byte)(rowBits >> 16));
            bw.Write((byte)(rowBits >> 8));
            bw.Write((byte)rowBits);
        }

        bw.Flush();
        ms.Position = 0;
        return new Cursor(ms);
    }
}

using System.Runtime.InteropServices;

namespace CovertChess;

/// <summary>Antialiased Windows text uploaded once to an OpenGL alpha texture.</summary>
sealed class OverlayText : IDisposable
{
    uint texture;
    public int Width { get; }
    public int Height { get; }

    public OverlayText(string text, int width, int fontSize, bool bold)
    {
        Width = Math.Max(1, width);
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero), font = IntPtr.Zero, bitmap = IntPtr.Zero;
        IntPtr oldFont = IntPtr.Zero, oldBitmap = IntPtr.Zero;
        try
        {
            if (dc == IntPtr.Zero) throw new InvalidOperationException("Cannot create text drawing context.");
            font = CreateFontW(-fontSize, 0, 0, 0, bold ? 600 : 400, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
            if (font == IntPtr.Zero) throw new InvalidOperationException("Cannot create overlay font.");
            oldFont = SelectObject(dc, font);
            const uint format = 0x10 | 0x800; // DT_WORDBREAK | DT_NOPREFIX
            var rect = new Rect { Right = Width };
            DrawTextW(dc, text, text.Length, ref rect, format | 0x400); // DT_CALCRECT
            Height = Math.Max(1, rect.Bottom + 3);
            var info = new BitmapInfo
            {
                Size = 40, Width = Width, Height = -Height, Planes = 1, BitCount = 32,
                SizeImage = checked((uint)(Width * Height * 4))
            };
            bitmap = CreateDIBSection(dc, ref info, 0, out IntPtr pixels, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) throw new InvalidOperationException("Cannot allocate overlay text bitmap.");
            oldBitmap = SelectObject(dc, bitmap);
            byte[] rgba = new byte[checked(Width * Height * 4)];
            Marshal.Copy(rgba, 0, pixels, rgba.Length);
            SetBkMode(dc, 1); // Transparent text over zeroed black pixels.
            SetTextColor(dc, 0x00ffffff);
            rect = new Rect { Right = Width, Bottom = Height };
            DrawTextW(dc, text, text.Length, ref rect, format);
            GdiFlush();
            Marshal.Copy(pixels, rgba, 0, rgba.Length);
            for (int i = 0; i < rgba.Length; i += 4)
            {
                byte coverage = rgba[i + 2];
                rgba[i] = rgba[i + 1] = rgba[i + 2] = 255;
                rgba[i + 3] = coverage;
            }
            Gl.glGenTextures(1, ref texture);
            Gl.glBindTexture(Gl.GL_TEXTURE_2D, texture);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_LINEAR);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_LINEAR);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_S, Gl.GL_CLAMP_TO_EDGE);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_T, Gl.GL_CLAMP_TO_EDGE);
            var pin = GCHandle.Alloc(rgba, GCHandleType.Pinned);
            try { Gl.glTexImage2D(Gl.GL_TEXTURE_2D, 0, (int)Gl.GL_RGBA, Width, Height, 0, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, pin.AddrOfPinnedObject()); }
            finally { pin.Free(); }
        }
        catch { Dispose(); throw; }
        finally
        {
            if (oldBitmap != IntPtr.Zero) SelectObject(dc, oldBitmap);
            if (oldFont != IntPtr.Zero) SelectObject(dc, oldFont);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (font != IntPtr.Zero) DeleteObject(font);
            if (dc != IntPtr.Zero) DeleteDC(dc);
        }
    }

    public void Draw(float x, float y, float scale, int viewportWidth, int viewportHeight, float red, float green, float blue)
    {
        float left = 2 * x / viewportWidth - 1, right = 2 * (x + Width / scale) / viewportWidth - 1;
        float top = 1 - 2 * y / viewportHeight, bottom = 1 - 2 * (y + Height / scale) / viewportHeight;
        Gl.glEnable(Gl.GL_TEXTURE_2D);
        Gl.glBindTexture(Gl.GL_TEXTURE_2D, texture);
        Gl.glColor4f(red, green, blue, 1);
        Gl.glBegin(Gl.GL_QUADS);
        Gl.glTexCoord2f(0, 0); Gl.glVertex3f(left, top, 0);
        Gl.glTexCoord2f(1, 0); Gl.glVertex3f(right, top, 0);
        Gl.glTexCoord2f(1, 1); Gl.glVertex3f(right, bottom, 0);
        Gl.glTexCoord2f(0, 1); Gl.glVertex3f(left, bottom, 0);
        Gl.glEnd();
        Gl.glDisable(Gl.GL_TEXTURE_2D);
    }

    public void Dispose()
    {
        if (texture != 0) { Gl.glDeleteTextures(1, ref texture); texture = 0; }
    }

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int DrawTextW(IntPtr dc, string text, int count, ref Rect rect, uint format);
}

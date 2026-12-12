using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace CovertChess
{
    /// <summary>Minimal self-contained PNG writer (8-bit RGB) using the BCL ZLibStream.
    /// No external packages required.</summary>
    public static class PngWriter
    {
        static readonly uint[] CrcTable = BuildCrcTable();

        static uint[] BuildCrcTable()
        {
            var t = new uint[256];
            for (int i = 0; i < 256; i++)
            {
                uint c = (uint)i;
                for (int k = 0; k < 8; k++)
                    c = ((c & 1) == 1) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                t[i] = c;
            }
            return t;
        }

        static uint Crc(byte[] data, int offset, int length)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = offset; i < offset + length; i++)
                crc = CrcTable[(byte)(crc ^ data[i])] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        static void WriteChunk(Stream s, string typeName, byte[] data)
        {
            byte[] name = Encoding.ASCII.GetBytes(typeName);
            var len = new byte[4];
            len[0] = (byte)(data.Length >> 24);
            len[1] = (byte)(data.Length >> 16);
            len[2] = (byte)(data.Length >> 8);
            len[3] = (byte)data.Length;
            s.Write(len, 0, 4);
            s.Write(name, 0, name.Length);
            s.Write(data, 0, data.Length);

            var combined = new byte[name.Length + data.Length];
            Buffer.BlockCopy(name, 0, combined, 0, name.Length);
            Buffer.BlockCopy(data, 0, combined, name.Length, data.Length);
            uint crc = Crc(combined, 0, combined.Length);
            var crcBytes = new byte[4];
            crcBytes[0] = (byte)(crc >> 24);
            crcBytes[1] = (byte)(crc >> 16);
            crcBytes[2] = (byte)(crc >> 8);
            crcBytes[3] = (byte)crc;
            s.Write(crcBytes, 0, 4);
        }

        /// <summary>Write an RGB image (row-major, 3 bytes/pixel) to a PNG file.</summary>
        public static void WriteRgb(string path, int width, int height, byte[] rgb)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
            ArgumentNullException.ThrowIfNull(rgb);
            if (rgb.Length != checked(width * height * 3))
                throw new ArgumentException("RGB buffer must contain exactly width * height * 3 bytes.", nameof(rgb));
            // Build filtered scanlines: each row prefixed with filter byte 0 (None).
            int rowBytes = width * 3;
            var raw = new byte[(rowBytes + 1) * height];
            for (int y = 0; y < height; y++)
            {
                int rowStart = y * (rowBytes + 1);
                raw[rowStart] = 0; // filter: None
                Buffer.BlockCopy(rgb, y * rowBytes, raw, rowStart + 1, rowBytes);
            }

            using var ms = new MemoryStream();
            byte[] sig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            ms.Write(sig, 0, sig.Length);

            // IHDR
            var ihdr = new byte[13];
            ihdr[0] = (byte)(width >> 24);
            ihdr[1] = (byte)(width >> 16);
            ihdr[2] = (byte)(width >> 8);
            ihdr[3] = (byte)width;
            ihdr[4] = (byte)(height >> 24);
            ihdr[5] = (byte)(height >> 16);
            ihdr[6] = (byte)(height >> 8);
            ihdr[7] = (byte)height;
            ihdr[8] = 8;   // bit depth
            ihdr[9] = 2;   // color type: RGB
            ihdr[10] = 0;  // compression
            ihdr[11] = 0;  // filter
            ihdr[12] = 0;  // interlace
            WriteChunk(ms, "IHDR", ihdr);

            // PNG requires a zlib wrapper around the compressed scanlines.
            using var idatData = new MemoryStream();
            using (var deflate = new ZLibStream(idatData, CompressionLevel.Optimal, leaveOpen: true))
                deflate.Write(raw, 0, raw.Length);

            WriteChunk(ms, "IDAT", idatData.ToArray());

            // IEND
            WriteChunk(ms, "IEND", Array.Empty<byte>());

            ms.Flush();
            File.WriteAllBytes(path, ms.ToArray());
        }
    }
}

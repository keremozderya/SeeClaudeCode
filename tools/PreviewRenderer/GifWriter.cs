using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PreviewRenderer;

/// <summary>
/// Writes a looping animated GIF. WPF's GifBitmapEncoder writes frames but no delays or loop count,
/// so each frame is encoded on its own (with its own 256-colour palette) and the pieces are stitched
/// together with a Graphic Control Extension per frame and a NETSCAPE2.0 loop block.
/// </summary>
public static class GifWriter
{
    /// <param name="frames">Each frame with how long it stays on screen, in centiseconds.</param>
    public static void Write(string path, IReadOnlyList<(BitmapSource Image, int Delay)> frames)
    {
        using var output = File.Create(path);
        var first = true;
        foreach (var (frame, delayCentiseconds) in frames)
        {
            var gif = EncodeSingle(frame);
            var packed = gif[10];
            var gctSize = (packed & 0x80) != 0 ? 3 * (1 << ((packed & 0x07) + 1)) : 0;
            var gct = gif.AsSpan(13, gctSize).ToArray();
            var pos = 13 + gctSize;

            if (first)
            {
                output.Write("GIF89a"u8);
                output.Write(gif, 6, 4);                                 // width, height
                output.WriteByte((byte)(packed & 0x70));                 // no global table; keep colour resolution
                output.Write([0, 0]);                                    // background, aspect
                output.Write([0x21, 0xFF, 0x0B]);
                output.Write("NETSCAPE2.0"u8);
                output.Write([0x03, 0x01, 0x00, 0x00, 0x00]);            // loop forever
                first = false;
            }

            while (pos < gif.Length)
            {
                switch (gif[pos])
                {
                    case 0x21: // extension written by the encoder: skip, ours replaces it
                        pos += 2;
                        while (gif[pos] != 0) pos += gif[pos] + 1;
                        pos++;
                        break;
                    case 0x2C: // image descriptor
                        output.Write([0x21, 0xF9, 0x04, 0x04, (byte)delayCentiseconds, (byte)(delayCentiseconds >> 8), 0x00, 0x00]);
                        var descriptor = gif.AsSpan(pos, 10).ToArray();
                        var dp = descriptor[9];
                        pos += 10;
                        if ((dp & 0x80) == 0 && gctSize > 0)
                        {
                            // Move the global table into a local one for this frame.
                            descriptor[9] = (byte)((dp & 0x40) | 0x80 | (packed & 0x07));
                            output.Write(descriptor);
                            output.Write(gct);
                        }
                        else
                        {
                            output.Write(descriptor);
                            if ((dp & 0x80) != 0)
                            {
                                var lctSize = 3 * (1 << ((dp & 0x07) + 1));
                                output.Write(gif, pos, lctSize);
                                pos += lctSize;
                            }
                        }
                        var start = pos++;                                // LZW minimum code size
                        while (gif[pos] != 0) pos += gif[pos] + 1;       // data sub-blocks
                        pos++;
                        output.Write(gif, start, pos - start);
                        break;
                    case 0x3B: // trailer
                        pos = gif.Length;
                        break;
                    default:
                        throw new InvalidDataException($"Unexpected GIF block 0x{gif[pos]:X2} at {pos}.");
                }
            }
        }
        output.WriteByte(0x3B);
    }

    private static byte[] EncodeSingle(BitmapSource frame)
    {
        var indexed = new FormatConvertedBitmap(frame, PixelFormats.Indexed8, new BitmapPalette(frame, 256), 0);
        var encoder = new GifBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(indexed));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }
}

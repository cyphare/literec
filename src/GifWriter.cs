using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LiteRec
{
    public sealed class AnimatedGifWriter : IDisposable
    {
        private static readonly byte[] NetscapeLoopBlock = new byte[]
        {
            0x21, 0xFF, 0x0B,
            0x4E, 0x45, 0x54, 0x53, 0x43, 0x41, 0x50, 0x45, 0x32, 0x2E, 0x30, // NETSCAPE2.0
            0x03, 0x01, 0x00, 0x00, 0x00
        };

        private FileStream _fs;
        private readonly ushort _delayCentiseconds;
        private bool _headerWritten;
        private bool _finished;
        private int _frameCount;

        public int FrameCount { get { return _frameCount; } }

        public AnimatedGifWriter(string outputPath, int fps)
        {
            int safeFps = Math.Max(2, Math.Min(30, fps));
            int cs = (int)Math.Round(100.0 / (double)safeFps);
            if (cs < 3) cs = 3;
            _delayCentiseconds = (ushort)cs;
            _fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
            _headerWritten = false;
            _finished = false;
            _frameCount = 0;
        }

        public void WriteFrame(BitmapSource sourceFrame)
        {
            if (_fs == null || _finished || sourceFrame == null) return;

            FormatConvertedBitmap indexed = new FormatConvertedBitmap();
            indexed.BeginInit();
            indexed.Source = sourceFrame;
            indexed.DestinationFormat = PixelFormats.Indexed8;
            indexed.DestinationPalette = BitmapPalettes.Halftone256;
            indexed.EndInit();

            byte[] frameBytes;
            using (MemoryStream ms = new MemoryStream())
            {
                GifBitmapEncoder enc = new GifBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(indexed));
                enc.Save(ms);
                frameBytes = ms.ToArray();
            }

            if (frameBytes.Length < 14) return;

            // Parse GIF header (6) + Logical Screen Descriptor (7)
            byte lsdPacked = frameBytes[10];
            bool hasGct = (lsdPacked & 0x80) != 0;
            int gctBytes = hasGct ? (3 * (1 << ((lsdPacked & 0x07) + 1))) : 0;
            int headerEnd = 13 + gctBytes;
            if (headerEnd >= frameBytes.Length) return;

            if (!_headerWritten)
            {
                // Write GIF89a header + Logical Screen Descriptor + Global Color Table
                frameBytes[0] = (byte)'G';
                frameBytes[1] = (byte)'I';
                frameBytes[2] = (byte)'F';
                frameBytes[3] = (byte)'8';
                frameBytes[4] = (byte)'9';
                frameBytes[5] = (byte)'a';
                _fs.Write(frameBytes, 0, headerEnd);
                // Inject NETSCAPE2.0 infinite loop Application Extension
                _fs.Write(NetscapeLoopBlock, 0, NetscapeLoopBlock.Length);
                _headerWritten = true;
            }

            // Locate Image Descriptor (0x2C) skipping any WIC extensions before it
            int imgPos = FindImageDescriptor(frameBytes, headerEnd);
            if (imgPos < 0) return;

            // Write 8-byte Graphic Control Extension with accurate centisecond delay
            byte[] gce = new byte[8];
            gce[0] = 0x21; // Extension introducer
            gce[1] = 0xF9; // Graphic Control Label
            gce[2] = 0x04; // Block size
            gce[3] = 0x04; // Disposal: do not dispose, no transparency
            gce[4] = (byte)(_delayCentiseconds & 0xFF);
            gce[5] = (byte)((_delayCentiseconds >> 8) & 0xFF);
            gce[6] = 0x00;
            gce[7] = 0x00;
            _fs.Write(gce, 0, gce.Length);

            // Copy from 0x2C up to (excluding) the trailing 0x3B byte
            int endPos = frameBytes.Length;
            if (endPos > imgPos && frameBytes[endPos - 1] == 0x3B)
            {
                endPos--;
            }
            if (endPos > imgPos)
            {
                _fs.Write(frameBytes, imgPos, endPos - imgPos);
                _frameCount++;
            }
        }

        private static int FindImageDescriptor(byte[] data, int start)
        {
            int pos = start;
            int len = data.Length;
            while (pos < len)
            {
                byte b = data[pos];
                if (b == 0x2C) return pos;
                if (b == 0x3B) return -1;
                if (b == 0x21)
                {
                    if (pos + 2 >= len) return -1;
                    pos += 2; // introducer + label
                    while (pos < len)
                    {
                        int subLen = data[pos++];
                        if (subLen == 0) break;
                        pos += subLen;
                    }
                }
                else
                {
                    pos++;
                }
            }
            return -1;
        }

        public void Finish()
        {
            if (_fs == null || _finished) return;
            _finished = true;
            if (_headerWritten)
            {
                _fs.WriteByte(0x3B); // GIF Trailer
                _fs.Flush();
            }
            _fs.Dispose();
            _fs = null;
        }

        public void Dispose()
        {
            Finish();
        }
    }
}

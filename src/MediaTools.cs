using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LiteRec
{
    public sealed class MediaInfo
    {
        public string FilePath;
        public string Extension;
        public long FileSizeBytes;
        public DateTime ModifiedTime;
        public double DurationSeconds;
        public int Width;
        public int Height;
        public bool HasVideo;
        public bool HasAudio;
        public BitmapSource Thumbnail;
    }

    public static class MediaTools
    {
        public static MediaInfo ProbeMedia(string path, bool loadThumbnail)
        {
            MediaInfo info = new MediaInfo();
            info.FilePath = path;
            info.Extension = (Path.GetExtension(path) ?? "").ToUpperInvariant().TrimStart('.');
            FileInfo fi = new FileInfo(path);
            info.FileSizeBytes = fi.Exists ? fi.Length : 0;
            info.ModifiedTime = fi.Exists ? fi.LastWriteTime : DateTime.Now;

            if (!fi.Exists || fi.Length == 0) return info;

            if (info.Extension == "PNG" || info.Extension == "JPG" || info.Extension == "GIF")
            {
                try
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.UriSource = new Uri(path, UriKind.Absolute);
                    if (loadThumbnail) bi.DecodePixelWidth = 200;
                    bi.EndInit();
                    bi.Freeze();
                    info.HasVideo = true;
                    info.Thumbnail = bi;

                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                        if (dec.Frames.Count > 0)
                        {
                            info.Width = dec.Frames[0].PixelWidth;
                            info.Height = dec.Frames[0].PixelHeight;
                        }
                    }
                }
                catch
                {
                }
                return info;
            }

            // MP4 via Media Foundation IMFSourceReader
            NativeMethods.IMFAttributes attrs = null;
            NativeMethods.IMFSourceReader reader = null;
            try
            {
                NativeMethods.MFCreateAttributes(out attrs, 1);
                Guid gVp = NativeMethods.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
                attrs.SetUINT32(ref gVp, 1);

                if (NativeMethods.MFCreateSourceReaderFromURL(path, attrs, out reader) != 0 || reader == null)
                {
                    return info;
                }

                // Duration
                Guid gDur = NativeMethods.MF_PD_DURATION;
                NativeMethods.PROPVARIANT pv;
                if (reader.GetPresentationAttribute(NativeMethods.MF_SOURCE_READER_MEDIASOURCE, ref gDur, out pv) == 0)
                {
                    if (pv.vt == 21) // VT_UI8
                    {
                        info.DurationSeconds = pv.uhVal / 10000000.0;
                    }
                    else if (pv.vt == 20) // VT_I8
                    {
                        info.DurationSeconds = pv.hVal / 10000000.0;
                    }
                    NativeMethods.PropVariantClear(ref pv);
                }

                // Check Audio presence
                NativeMethods.IMFMediaType aType;
                if (reader.GetNativeMediaType(NativeMethods.MF_SOURCE_READER_FIRST_AUDIO_STREAM, 0, out aType) == 0 && aType != null)
                {
                    info.HasAudio = true;
                    Marshal.ReleaseComObject(aType);
                }

                // Video dimensions & optional thumbnail
                NativeMethods.IMFMediaType vType;
                if (reader.GetNativeMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out vType) == 0 && vType != null)
                {
                    info.HasVideo = true;
                    Guid gFs = NativeMethods.MF_MT_FRAME_SIZE;
                    ulong packed;
                    if (vType.GetUINT64(ref gFs, out packed) == 0)
                    {
                        uint w, h;
                        NativeMethods.Unpack2UInt32(packed, out w, out h);
                        info.Width = (int)w;
                        info.Height = (int)h;
                    }
                    Marshal.ReleaseComObject(vType);

                    if (loadThumbnail && info.Width > 0 && info.Height > 0)
                    {
                        double thumbTime = info.DurationSeconds > 0.4 ? 0.2 : 0.0;
                        BitmapSource raw = ReadFrameInternal(reader, info.Width, info.Height, thumbTime);
                        if (raw != null)
                        {
                            double scale = Math.Min(1.0, 200.0 / (double)info.Width);
                            if (scale < 0.99)
                            {
                                TransformedBitmap tb = new TransformedBitmap(raw, new ScaleTransform(scale, scale));
                                tb.Freeze();
                                info.Thumbnail = tb;
                            }
                            else
                            {
                                info.Thumbnail = raw;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (reader != null) Marshal.ReleaseComObject(reader);
                if (attrs != null) Marshal.ReleaseComObject(attrs);
            }
            return info;
        }

        public static BitmapSource ReadFrameAt(string mp4Path, double timeSeconds)
        {
            NativeMethods.IMFAttributes attrs = null;
            NativeMethods.IMFSourceReader reader = null;
            try
            {
                NativeMethods.MFCreateAttributes(out attrs, 1);
                Guid gVp = NativeMethods.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
                attrs.SetUINT32(ref gVp, 1);
                if (NativeMethods.MFCreateSourceReaderFromURL(mp4Path, attrs, out reader) != 0 || reader == null)
                {
                    return null;
                }

                NativeMethods.IMFMediaType vType;
                if (reader.GetNativeMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out vType) != 0 || vType == null)
                {
                    return null;
                }
                Guid gFs = NativeMethods.MF_MT_FRAME_SIZE;
                ulong packed;
                vType.GetUINT64(ref gFs, out packed);
                Marshal.ReleaseComObject(vType);
                uint w, h;
                NativeMethods.Unpack2UInt32(packed, out w, out h);
                return ReadFrameInternal(reader, (int)w, (int)h, timeSeconds);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (reader != null) Marshal.ReleaseComObject(reader);
                if (attrs != null) Marshal.ReleaseComObject(attrs);
            }
        }

        private static BitmapSource ReadFrameInternal(NativeMethods.IMFSourceReader reader, int width, int height, double timeSeconds)
        {
            NativeMethods.IMFMediaType rgbType = null;
            try
            {
                NativeMethods.MFCreateMediaType(out rgbType);
                Guid gMaj = NativeMethods.MF_MT_MAJOR_TYPE;
                Guid gSub = NativeMethods.MF_MT_SUBTYPE;
                Guid mtV = NativeMethods.MFMediaType_Video;
                Guid subRgb = NativeMethods.MFVideoFormat_RGB32;
                rgbType.SetGUID(ref gMaj, ref mtV);
                rgbType.SetGUID(ref gSub, ref subRgb);
                if (reader.SetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, rgbType) != 0)
                {
                    return null;
                }

                if (timeSeconds > 0.0)
                {
                    Guid gEmpty = Guid.Empty;
                    NativeMethods.PROPVARIANT pos = new NativeMethods.PROPVARIANT();
                    pos.vt = 20; // VT_I8
                    pos.hVal = (long)(timeSeconds * 10000000.0);
                    reader.SetCurrentPosition(ref gEmpty, ref pos);
                }

                NativeMethods.IMFMediaType curType;
                int stride = width * 4;
                if (reader.GetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out curType) == 0 && curType != null)
                {
                    Guid gStr = NativeMethods.MF_MT_DEFAULT_STRIDE;
                    uint uStr;
                    if (curType.GetUINT32(ref gStr, out uStr) == 0)
                    {
                        stride = (int)uStr;
                    }
                    Marshal.ReleaseComObject(curType);
                }

                for (int tries = 0; tries < 8; tries++)
                {
                    uint actIdx, flags;
                    long ts;
                    NativeMethods.IMFSample sample;
                    int hr = reader.ReadSample(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out actIdx, out flags, out ts, out sample);
                    if (hr != 0) break;
                    if ((flags & NativeMethods.MF_SOURCE_READERF_ENDOFSTREAM) != 0) break;
                    if (sample == null) continue;

                    try
                    {
                        return SampleToBitmapSource(sample, width, height, stride);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(sample);
                    }
                }
                return null;
            }
            finally
            {
                if (rgbType != null) Marshal.ReleaseComObject(rgbType);
            }
        }

        private static BitmapSource SampleToBitmapSource(NativeMethods.IMFSample sample, int width, int height, int stride)
        {
            NativeMethods.IMFMediaBuffer buf;
            if (sample.ConvertToContiguousBuffer(out buf) != 0 || buf == null) return null;
            try
            {
                IntPtr ptr;
                uint maxL, curL;
                if (buf.Lock(out ptr, out maxL, out curL) != 0) return null;
                try
                {
                    int absStride = Math.Abs(stride);
                    int outStride = width * 4;
                    byte[] pixels = new byte[outStride * height];
                    if (stride > 0 && absStride == outStride && curL >= (uint)pixels.Length)
                    {
                        Marshal.Copy(ptr, pixels, 0, pixels.Length);
                    }
                    else
                    {
                        for (int y = 0; y < height; y++)
                        {
                            int srcRow = (stride < 0) ? (height - 1 - y) : y;
                            IntPtr rowPtr = IntPtr.Add(ptr, srcRow * absStride);
                            Marshal.Copy(rowPtr, pixels, y * outStride, outStride);
                        }
                    }
                    BitmapSource bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, outStride);
                    bmp.Freeze();
                    return bmp;
                }
                finally
                {
                    buf.Unlock();
                }
            }
            finally
            {
                Marshal.ReleaseComObject(buf);
            }
        }

        public static void InspectDecodedFrames(string mp4Path, out int frameCount, out int width, out int height, out double pixelStdDev, out double durationSeconds)
        {
            frameCount = 0;
            width = 0;
            height = 0;
            pixelStdDev = 0.0;
            durationSeconds = 0.0;

            NativeMethods.IMFAttributes attrs = null;
            NativeMethods.IMFSourceReader reader = null;
            NativeMethods.IMFMediaType rgbType = null;
            try
            {
                NativeMethods.MFCreateAttributes(out attrs, 1);
                Guid gVp = NativeMethods.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
                attrs.SetUINT32(ref gVp, 1);
                if (NativeMethods.MFCreateSourceReaderFromURL(mp4Path, attrs, out reader) != 0 || reader == null) return;

                Guid gDur = NativeMethods.MF_PD_DURATION;
                NativeMethods.PROPVARIANT pv;
                if (reader.GetPresentationAttribute(NativeMethods.MF_SOURCE_READER_MEDIASOURCE, ref gDur, out pv) == 0)
                {
                    if (pv.vt == 21) durationSeconds = pv.uhVal / 10000000.0;
                    else if (pv.vt == 20) durationSeconds = pv.hVal / 10000000.0;
                    NativeMethods.PropVariantClear(ref pv);
                }

                NativeMethods.IMFMediaType natType;
                if (reader.GetNativeMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out natType) == 0 && natType != null)
                {
                    Guid gFs = NativeMethods.MF_MT_FRAME_SIZE;
                    ulong packed;
                    if (natType.GetUINT64(ref gFs, out packed) == 0)
                    {
                        uint w, h;
                        NativeMethods.Unpack2UInt32(packed, out w, out h);
                        width = (int)w;
                        height = (int)h;
                    }
                    Marshal.ReleaseComObject(natType);
                }

                NativeMethods.MFCreateMediaType(out rgbType);
                Guid gMaj = NativeMethods.MF_MT_MAJOR_TYPE;
                Guid gSub = NativeMethods.MF_MT_SUBTYPE;
                Guid mtV = NativeMethods.MFMediaType_Video;
                Guid subRgb = NativeMethods.MFVideoFormat_RGB32;
                rgbType.SetGUID(ref gMaj, ref mtV);
                rgbType.SetGUID(ref gSub, ref subRgb);
                reader.SetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, rgbType);

                bool sampledPixels = false;
                while (true)
                {
                    uint actIdx, flags;
                    long ts;
                    NativeMethods.IMFSample sample;
                    if (reader.ReadSample(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out actIdx, out flags, out ts, out sample) != 0) break;
                    if ((flags & NativeMethods.MF_SOURCE_READERF_ENDOFSTREAM) != 0) break;
                    if (sample == null) continue;

                    frameCount++;
                    if (!sampledPixels && frameCount >= 2 && width > 0 && height > 0)
                    {
                        NativeMethods.IMFMediaBuffer buf;
                        if (sample.ConvertToContiguousBuffer(out buf) == 0 && buf != null)
                        {
                            IntPtr ptr;
                            uint mx, cr;
                            if (buf.Lock(out ptr, out mx, out cr) == 0)
                            {
                                int checkLen = (int)Math.Min(cr, (uint)(width * height * 4));
                                byte[] bytes = new byte[checkLen];
                                Marshal.Copy(ptr, bytes, 0, checkLen);
                                buf.Unlock();

                                double sum = 0.0;
                                double sumSq = 0.0;
                                int samples = 0;
                                for (int i = 0; i < checkLen - 3; i += 64)
                                {
                                    double luma = 0.114 * bytes[i] + 0.587 * bytes[i + 1] + 0.299 * bytes[i + 2];
                                    sum += luma;
                                    sumSq += luma * luma;
                                    samples++;
                                }
                                if (samples > 0)
                                {
                                    double mean = sum / samples;
                                    double var = Math.Max(0.0, (sumSq / samples) - (mean * mean));
                                    pixelStdDev = Math.Sqrt(var);
                                }
                                sampledPixels = true;
                            }
                            Marshal.ReleaseComObject(buf);
                        }
                    }
                    Marshal.ReleaseComObject(sample);
                }
            }
            finally
            {
                if (rgbType != null) Marshal.ReleaseComObject(rgbType);
                if (reader != null) Marshal.ReleaseComObject(reader);
                if (attrs != null) Marshal.ReleaseComObject(attrs);
            }
        }

        public static bool TrimMp4(string inputMp4, string outputMp4, double startSec, double endSec, Action<double> onProgress)
        {
            if (endSec <= startSec + 0.05) return false;

            NativeMethods.IMFAttributes attrs = null;
            NativeMethods.IMFSourceReader reader = null;
            NativeMethods.IMFSinkWriter writer = null;
            NativeMethods.IMFMediaType vInType = null;
            NativeMethods.IMFMediaType aInType = null;

            try
            {
                NativeMethods.MFCreateAttributes(out attrs, 1);
                Guid gVp = NativeMethods.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
                attrs.SetUINT32(ref gVp, 1);
                if (NativeMethods.MFCreateSourceReaderFromURL(inputMp4, attrs, out reader) != 0 || reader == null) return false;

                // Query video native properties
                NativeMethods.IMFMediaType natV;
                if (reader.GetNativeMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out natV) != 0 || natV == null) return false;
                Guid gFs = NativeMethods.MF_MT_FRAME_SIZE;
                Guid gFr = NativeMethods.MF_MT_FRAME_RATE;
                ulong packedSize, packedFr;
                natV.GetUINT64(ref gFs, out packedSize);
                uint fpsNum = 30, fpsDen = 1;
                if (natV.GetUINT64(ref gFr, out packedFr) == 0)
                {
                    NativeMethods.Unpack2UInt32(packedFr, out fpsNum, out fpsDen);
                }
                Marshal.ReleaseComObject(natV);

                uint uw, uh;
                NativeMethods.Unpack2UInt32(packedSize, out uw, out uh);
                int width = Math.Max(64, ((int)uw) & ~1);
                int height = Math.Max(64, ((int)uh) & ~1);
                int fps = (fpsDen > 0 && fpsNum > 0) ? Math.Max(10, Math.Min(60, (int)Math.Round((double)fpsNum / (double)fpsDen))) : 30;

                // Configure reader video -> RGB32
                NativeMethods.MFCreateMediaType(out vInType);
                Guid gMaj = NativeMethods.MF_MT_MAJOR_TYPE;
                Guid gSub = NativeMethods.MF_MT_SUBTYPE;
                Guid mtV = NativeMethods.MFMediaType_Video;
                Guid subRgb = NativeMethods.MFVideoFormat_RGB32;
                vInType.SetGUID(ref gMaj, ref mtV);
                vInType.SetGUID(ref gSub, ref subRgb);
                if (reader.SetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, vInType) != 0) return false;

                int srcStride = width * 4;
                NativeMethods.IMFMediaType curV;
                if (reader.GetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out curV) == 0 && curV != null)
                {
                    Guid gStr = NativeMethods.MF_MT_DEFAULT_STRIDE;
                    uint uStr;
                    if (curV.GetUINT32(ref gStr, out uStr) == 0) srcStride = (int)uStr;
                    Marshal.ReleaseComObject(curV);
                }

                // Check audio stream (request Major+Subtype PCM only, then confirm decoded format matches 48kHz 2ch 16-bit)
                bool hasAudio = false;
                NativeMethods.IMFMediaType natA;
                if (reader.GetNativeMediaType(NativeMethods.MF_SOURCE_READER_FIRST_AUDIO_STREAM, 0, out natA) == 0 && natA != null)
                {
                    Marshal.ReleaseComObject(natA);
                    NativeMethods.MFCreateMediaType(out aInType);
                    Guid mtA = NativeMethods.MFMediaType_Audio;
                    Guid subPcm = NativeMethods.MFAudioFormat_PCM;
                    aInType.SetGUID(ref gMaj, ref mtA);
                    aInType.SetGUID(ref gSub, ref subPcm);
                    if (reader.SetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_AUDIO_STREAM, IntPtr.Zero, aInType) == 0)
                    {
                        NativeMethods.IMFMediaType curA;
                        if (reader.GetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_AUDIO_STREAM, out curA) == 0 && curA != null)
                        {
                            Guid gCh = NativeMethods.MF_MT_AUDIO_NUM_CHANNELS;
                            Guid gSr = NativeMethods.MF_MT_AUDIO_SAMPLES_PER_SECOND;
                            Guid gBps = NativeMethods.MF_MT_AUDIO_BITS_PER_SAMPLE;
                            uint ch = 0, sr = 0, bps = 0;
                            curA.GetUINT32(ref gCh, out ch);
                            curA.GetUINT32(ref gSr, out sr);
                            curA.GetUINT32(ref gBps, out bps);
                            Marshal.ReleaseComObject(curA);
                            if (ch == 2 && sr == (uint)WasapiCaptureStream.TargetSampleRate && bps == 16)
                            {
                                hasAudio = true;
                            }
                        }
                    }
                }

                // Determine actual stream indices in reader
                reader.SetStreamSelection(NativeMethods.MF_SOURCE_READER_ALL_STREAMS, false);
                reader.SetStreamSelection(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, true);
                reader.SetStreamSelection(NativeMethods.MF_SOURCE_READER_FIRST_AUDIO_STREAM, hasAudio);

                // Seek with pre-roll margin so H.264 keyframe boundaries never jump past startSec
                long startHns = (long)(startSec * 10000000.0);
                long endHns = (long)(endSec * 10000000.0);
                long seekHns = (startSec > 2.5) ? (long)((startSec - 2.0) * 10000000.0) : 0L;
                if (seekHns > 0)
                {
                    Guid gEmpty = Guid.Empty;
                    NativeMethods.PROPVARIANT pos = new NativeMethods.PROPVARIANT();
                    pos.vt = 20;
                    pos.hVal = seekHns;
                    reader.SetCurrentPosition(ref gEmpty, ref pos);
                }

                uint outVIdx, outAIdx;
                writer = RecordingEngine.CreateConfiguredSinkWriter(outputMp4, width, height, fps, 8000000, hasAudio, true, out outVIdx, out outAIdx);
                if (writer == null)
                {
                    writer = RecordingEngine.CreateConfiguredSinkWriter(outputMp4, width, height, fps, 8000000, hasAudio, false, out outVIdx, out outAIdx);
                }
                if (writer == null) return false;

                bool vDone = false;
                bool aDone = !hasAudio;
                int vWritten = 0;
                long baseTsHns = -1;
                long lastVideoOutTs = -1;
                long lastAudioOutTs = -1;
                long totalSpanHns = Math.Max(1, endHns - startHns);

                // Discover stream IDs by inspecting reader streams
                uint readerVideoIdx = 0;
                uint readerAudioIdx = 1;
                for (uint s = 0; s < 4; s++)
                {
                    NativeMethods.IMFMediaType t;
                    if (reader.GetCurrentMediaType(s, out t) == 0 && t != null)
                    {
                        Guid maj;
                        if (t.GetMajorType(out maj) == 0)
                        {
                            if (maj == NativeMethods.MFMediaType_Video) readerVideoIdx = s;
                            else if (maj == NativeMethods.MFMediaType_Audio) readerAudioIdx = s;
                        }
                        Marshal.ReleaseComObject(t);
                    }
                }

                byte[] videoCopyBuf = new byte[width * height * 4];
                int dstStr = width * 4;

                while (!(vDone && aDone))
                {
                    uint actIdx, flags;
                    long ts;
                    NativeMethods.IMFSample sample;
                    int hr = reader.ReadSample(NativeMethods.MF_SOURCE_READER_ANY_STREAM, 0, out actIdx, out flags, out ts, out sample);
                    if (hr != 0) break;

                    if ((flags & NativeMethods.MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED) != 0 && actIdx == readerVideoIdx)
                    {
                        NativeMethods.IMFMediaType updV;
                        if (reader.GetCurrentMediaType(readerVideoIdx, out updV) == 0 && updV != null)
                        {
                            Guid gStr = NativeMethods.MF_MT_DEFAULT_STRIDE;
                            uint uStr;
                            if (updV.GetUINT32(ref gStr, out uStr) == 0) srcStride = (int)uStr;
                            Marshal.ReleaseComObject(updV);
                        }
                    }

                    if ((flags & NativeMethods.MF_SOURCE_READERF_ENDOFSTREAM) != 0)
                    {
                        if (actIdx == readerVideoIdx) vDone = true;
                        else if (actIdx == readerAudioIdx) aDone = true;
                        else { vDone = true; aDone = true; }
                        if (sample != null) Marshal.ReleaseComObject(sample);
                        continue;
                    }

                    if (sample == null) continue;

                    try
                    {
                        if (ts > endHns)
                        {
                            if (actIdx == readerVideoIdx) vDone = true;
                            else if (actIdx == readerAudioIdx) aDone = true;
                            if (vDone && ts > endHns + 2500000L) break;
                            continue;
                        }
                        if (ts < startHns) continue;

                        if (baseTsHns < 0) baseTsHns = ts;

                        if (actIdx == readerVideoIdx && !vDone)
                        {
                            long newTs = Math.Max(0, ts - baseTsHns);
                            if (newTs <= lastVideoOutTs) newTs = lastVideoOutTs + 10000L;
                            lastVideoOutTs = newTs;
                            long dur;
                            if (sample.GetSampleDuration(out dur) != 0 || dur <= 0) dur = 10000000L / fps;

                            NativeMethods.IMFMediaBuffer sBuf;
                            if (sample.ConvertToContiguousBuffer(out sBuf) == 0 && sBuf != null)
                            {
                                IntPtr sp;
                                uint sm, sc;
                                if (sBuf.Lock(out sp, out sm, out sc) == 0)
                                {
                                    int absStr = Math.Abs(srcStride);
                                    if (srcStride > 0 && absStr == dstStr && sc >= (uint)videoCopyBuf.Length)
                                    {
                                        Marshal.Copy(sp, videoCopyBuf, 0, videoCopyBuf.Length);
                                    }
                                    else
                                    {
                                        for (int y = 0; y < height; y++)
                                        {
                                            int sr = (srcStride < 0) ? (height - 1 - y) : y;
                                            if ((uint)((sr + 1) * absStr) <= sc)
                                            {
                                                Marshal.Copy(IntPtr.Add(sp, sr * absStr), videoCopyBuf, y * dstStr, dstStr);
                                            }
                                        }
                                    }
                                    sBuf.Unlock();

                                    NativeMethods.IMFMediaBuffer dBuf;
                                    if (NativeMethods.MFCreateMemoryBuffer((uint)videoCopyBuf.Length, out dBuf) == 0 && dBuf != null)
                                    {
                                        IntPtr dp;
                                        uint dm, dc;
                                        if (dBuf.Lock(out dp, out dm, out dc) == 0)
                                        {
                                            Marshal.Copy(videoCopyBuf, 0, dp, videoCopyBuf.Length);
                                            dBuf.Unlock();
                                            dBuf.SetCurrentLength((uint)videoCopyBuf.Length);

                                            NativeMethods.IMFSample dSamp;
                                            if (NativeMethods.MFCreateSample(out dSamp) == 0 && dSamp != null)
                                            {
                                                dSamp.AddBuffer(dBuf);
                                                dSamp.SetSampleTime(newTs);
                                                dSamp.SetSampleDuration(dur);
                                                if (writer.WriteSample(outVIdx, dSamp) == 0)
                                                {
                                                    vWritten++;
                                                }
                                                Marshal.ReleaseComObject(dSamp);
                                            }
                                        }
                                        Marshal.ReleaseComObject(dBuf);
                                    }
                                }
                                Marshal.ReleaseComObject(sBuf);
                            }

                            if (onProgress != null)
                            {
                                double prog = Math.Max(0.0, Math.Min(1.0, (double)(ts - startHns) / (double)totalSpanHns));
                                onProgress(prog);
                            }
                        }
                        else if (hasAudio && actIdx == readerAudioIdx && !aDone)
                        {
                            long newTs = Math.Max(0, ts - baseTsHns);
                            if (newTs <= lastAudioOutTs) newTs = lastAudioOutTs + 10000L;
                            lastAudioOutTs = newTs;
                            long aDur;
                            sample.GetSampleDuration(out aDur);

                            NativeMethods.IMFMediaBuffer sBuf;
                            if (sample.ConvertToContiguousBuffer(out sBuf) == 0 && sBuf != null)
                            {
                                IntPtr sp;
                                uint sm, sc;
                                if (sBuf.Lock(out sp, out sm, out sc) == 0)
                                {
                                    if (sc > 0)
                                    {
                                        byte[] aBytes = new byte[sc];
                                        Marshal.Copy(sp, aBytes, 0, (int)sc);
                                        sBuf.Unlock();

                                        NativeMethods.IMFMediaBuffer dBuf;
                                        if (NativeMethods.MFCreateMemoryBuffer(sc, out dBuf) == 0 && dBuf != null)
                                        {
                                            IntPtr dp;
                                            uint dm, dc;
                                            if (dBuf.Lock(out dp, out dm, out dc) == 0)
                                            {
                                                Marshal.Copy(aBytes, 0, dp, (int)sc);
                                                dBuf.Unlock();
                                                dBuf.SetCurrentLength(sc);

                                                NativeMethods.IMFSample dSamp;
                                                if (NativeMethods.MFCreateSample(out dSamp) == 0 && dSamp != null)
                                                {
                                                    dSamp.AddBuffer(dBuf);
                                                    dSamp.SetSampleTime(newTs);
                                                    if (aDur > 0) dSamp.SetSampleDuration(aDur);
                                                    writer.WriteSample(outAIdx, dSamp);
                                                    Marshal.ReleaseComObject(dSamp);
                                                }
                                            }
                                            Marshal.ReleaseComObject(dBuf);
                                        }
                                    }
                                    else
                                    {
                                        sBuf.Unlock();
                                    }
                                }
                                Marshal.ReleaseComObject(sBuf);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(sample);
                    }
                }

                bool success = false;
                if (vWritten > 0 && writer.Finalize_() == 0)
                {
                    success = true;
                    if (onProgress != null) onProgress(1.0);
                }
                if (!success)
                {
                    Marshal.ReleaseComObject(writer);
                    writer = null;
                    try { if (File.Exists(outputMp4)) File.Delete(outputMp4); } catch { }
                }
                return success;
            }
            catch
            {
                if (writer != null) { Marshal.ReleaseComObject(writer); writer = null; }
                try { if (File.Exists(outputMp4)) File.Delete(outputMp4); } catch { }
                return false;
            }
            finally
            {
                if (writer != null) Marshal.ReleaseComObject(writer);
                if (vInType != null) Marshal.ReleaseComObject(vInType);
                if (aInType != null) Marshal.ReleaseComObject(aInType);
                if (reader != null) Marshal.ReleaseComObject(reader);
                if (attrs != null) Marshal.ReleaseComObject(attrs);
            }
        }

        public static bool ConvertMp4ToGif(string inputMp4, string outputGif, double startSec, double endSec, int targetFps, int maxWidth, Action<double> onProgress)
        {
            if (endSec <= startSec + 0.05) return false;
            int safeFps = Math.Max(5, Math.Min(20, targetFps));
            long stepHns = 10000000L / safeFps;

            NativeMethods.IMFAttributes attrs = null;
            NativeMethods.IMFSourceReader reader = null;
            NativeMethods.IMFMediaType rgbType = null;
            AnimatedGifWriter gif = null;

            try
            {
                NativeMethods.MFCreateAttributes(out attrs, 1);
                Guid gVp = NativeMethods.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
                attrs.SetUINT32(ref gVp, 1);
                if (NativeMethods.MFCreateSourceReaderFromURL(inputMp4, attrs, out reader) != 0 || reader == null) return false;

                NativeMethods.IMFMediaType natV;
                if (reader.GetNativeMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out natV) != 0 || natV == null) return false;
                Guid gFs = NativeMethods.MF_MT_FRAME_SIZE;
                ulong packed;
                natV.GetUINT64(ref gFs, out packed);
                Marshal.ReleaseComObject(natV);
                uint uw, uh;
                NativeMethods.Unpack2UInt32(packed, out uw, out uh);
                int width = (int)uw;
                int height = (int)uh;

                NativeMethods.MFCreateMediaType(out rgbType);
                Guid gMaj = NativeMethods.MF_MT_MAJOR_TYPE;
                Guid gSub = NativeMethods.MF_MT_SUBTYPE;
                Guid mtV = NativeMethods.MFMediaType_Video;
                Guid subRgb = NativeMethods.MFVideoFormat_RGB32;
                rgbType.SetGUID(ref gMaj, ref mtV);
                rgbType.SetGUID(ref gSub, ref subRgb);
                if (reader.SetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, rgbType) != 0) return false;

                int stride = width * 4;
                NativeMethods.IMFMediaType curV;
                if (reader.GetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out curV) == 0 && curV != null)
                {
                    Guid gStr = NativeMethods.MF_MT_DEFAULT_STRIDE;
                    uint uStr;
                    if (curV.GetUINT32(ref gStr, out uStr) == 0) stride = (int)uStr;
                    Marshal.ReleaseComObject(curV);
                }

                long startHns = (long)(startSec * 10000000.0);
                long endHns = (long)(endSec * 10000000.0);
                long seekHns = (startSec > 2.5) ? (long)((startSec - 2.0) * 10000000.0) : 0L;
                if (seekHns > 0)
                {
                    Guid gEmpty = Guid.Empty;
                    NativeMethods.PROPVARIANT pos = new NativeMethods.PROPVARIANT();
                    pos.vt = 20;
                    pos.hVal = seekHns;
                    reader.SetCurrentPosition(ref gEmpty, ref pos);
                }

                double scale = (maxWidth > 0 && width > maxWidth) ? ((double)maxWidth / (double)width) : 1.0;
                gif = new AnimatedGifWriter(outputGif, safeFps);
                long nextKeepHns = startHns;
                long totalSpan = Math.Max(1, endHns - startHns);

                while (true)
                {
                    uint actIdx, flags;
                    long ts;
                    NativeMethods.IMFSample sample;
                    if (reader.ReadSample(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out actIdx, out flags, out ts, out sample) != 0) break;
                    if ((flags & NativeMethods.MF_SOURCE_READERF_ENDOFSTREAM) != 0) break;
                    if (sample == null) continue;

                    try
                    {
                        if (ts > endHns) break;
                        if (ts < nextKeepHns) continue;

                        BitmapSource frame = SampleToBitmapSource(sample, width, height, stride);
                        if (frame != null)
                        {
                            if (scale < 0.999)
                            {
                                TransformedBitmap tb = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
                                tb.Freeze();
                                frame = tb;
                            }
                            gif.WriteFrame(frame);
                        }
                        nextKeepHns = ts + stepHns;

                        if (onProgress != null)
                        {
                            double p = Math.Max(0.0, Math.Min(1.0, (double)(ts - startHns) / (double)totalSpan));
                            onProgress(p);
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(sample);
                    }
                }

                gif.Finish();
                if (onProgress != null) onProgress(1.0);
                return gif.FrameCount > 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (gif != null) gif.Dispose();
                if (rgbType != null) Marshal.ReleaseComObject(rgbType);
                if (reader != null) Marshal.ReleaseComObject(reader);
                if (attrs != null) Marshal.ReleaseComObject(attrs);
            }
        }
    }
}

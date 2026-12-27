using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LiteRec
{
    public enum CaptureTargetMode
    {
        FullScreen = 0,
        CustomRegion = 1,
        Window = 2
    }

    public sealed class RecordingConfig
    {
        public CaptureTargetMode TargetMode;
        public Rectangle CaptureBounds;
        public IntPtr TargetWindowHandle;
        public string OutputPath;
        public string OutputFormat; // "MP4" or "GIF"
        public int Fps;
        public uint VideoBitrate;
        public bool CaptureSystemAudio;
        public bool CaptureMicrophone;
        public float SystemAudioGain;
        public float MicrophoneGain;
        public bool ShowCursor;
        public bool ShowCursorHalo;
        public bool ShowClickRipples;
        public bool ShowKeystrokes;
        public int AutoStopSeconds;
        public int GifMaxWidth;

        public RecordingConfig()
        {
            TargetMode = CaptureTargetMode.FullScreen;
            OutputFormat = "MP4";
            Fps = 30;
            VideoBitrate = 6000000;
            SystemAudioGain = 1.0f;
            MicrophoneGain = 1.0f;
            ShowCursor = true;
            GifMaxWidth = 640;
        }
    }

    public sealed class RecordingEngine : IDisposable
    {
        private readonly AudioEngine _audioEngine;
        private readonly InputOverlayTracker _inputTracker;
        private readonly object _writerLock;

        private RecordingConfig _config;
        private Thread _workerThread;
        private volatile bool _isRecording;
        private volatile bool _isPaused;
        private volatile bool _stopRequested;
        private volatile int _framesWritten;
        private volatile float _currentFps;
        private long _startTicks;
        private long _pauseStartTicks;
        private long _pausedTotalTicks;
        private string _lastError;

        public bool IsRecording { get { return _isRecording; } }
        public bool IsPaused { get { return _isPaused; } }
        public int FramesWritten { get { return _framesWritten; } }
        public double CurrentFps { get { return _currentFps; } }
        public string LastError { get { return _lastError; } }
        public string CurrentOutputPath { get { return _config != null ? _config.OutputPath : ""; } }

        public event Action<string> RecordingStopped;
        public event Action AutoStopReached;

        public RecordingEngine(AudioEngine audioEngine, InputOverlayTracker inputTracker)
        {
            _audioEngine = audioEngine;
            _inputTracker = inputTracker;
            _writerLock = new object();
        }

        public TimeSpan GetElapsedActiveTime()
        {
            if (!_isRecording) return TimeSpan.Zero;
            long now = Stopwatch.GetTimestamp();
            long paused = _pausedTotalTicks;
            if (_isPaused)
            {
                paused += (now - _pauseStartTicks);
            }
            long activeTicks = now - _startTicks - paused;
            if (activeTicks < 0) activeTicks = 0;
            return TimeSpan.FromSeconds((double)activeTicks / (double)Stopwatch.Frequency);
        }

        public void Start(RecordingConfig config)
        {
            if (_isRecording) throw new InvalidOperationException("Already recording.");
            if (config == null) throw new ArgumentNullException("config");

            // Normalize even dimensions >= 64 for H.264 / GIF compatibility
            Rectangle b = config.CaptureBounds;
            int w = Math.Max(64, b.Width & ~1);
            int h = Math.Max(64, b.Height & ~1);
            config.CaptureBounds = new Rectangle(b.X, b.Y, w, h);

            string dir = Path.GetDirectoryName(config.OutputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            _config = config;
            _lastError = null;
            _framesWritten = 0;
            _currentFps = 0.0f;
            _isPaused = false;
            _stopRequested = false;
            _startTicks = Stopwatch.GetTimestamp();
            _pausedTotalTicks = 0;
            _pauseStartTicks = 0;
            _isRecording = true;

            if (_audioEngine != null)
            {
                _audioEngine.SetRecordingState(true, false);
            }

            _workerThread = new Thread(WorkerLoop);
            _workerThread.IsBackground = true;
            _workerThread.Priority = ThreadPriority.AboveNormal;
            _workerThread.Name = "LiteRec-CaptureWorker";
            _workerThread.Start();
        }

        public void Pause()
        {
            if (!_isRecording || _isPaused) return;
            _pauseStartTicks = Stopwatch.GetTimestamp();
            _isPaused = true;
            if (_audioEngine != null) _audioEngine.SetRecordingState(true, true);
        }

        public void Resume()
        {
            if (!_isRecording || !_isPaused) return;
            _pausedTotalTicks += (Stopwatch.GetTimestamp() - _pauseStartTicks);
            _isPaused = false;
            if (_audioEngine != null) _audioEngine.SetRecordingState(true, false);
        }

        public void Stop()
        {
            if (!_isRecording && _workerThread == null) return;
            _stopRequested = true;
            if (_workerThread != null && _workerThread.IsAlive)
            {
                _workerThread.Join(8000);
            }
            _workerThread = null;
            _isRecording = false;
            _isPaused = false;
            if (_audioEngine != null) _audioEngine.SetRecordingState(false, false);
        }

        private void WorkerLoop()
        {
            bool isGif = string.Equals(_config.OutputFormat, "GIF", StringComparison.OrdinalIgnoreCase);
            if (isGif)
            {
                RunGifLoop();
            }
            else
            {
                RunMp4Loop();
            }

            _isRecording = false;
            _isPaused = false;
            if (_audioEngine != null) _audioEngine.SetRecordingState(false, false);

            Action<string> cb = RecordingStopped;
            if (cb != null)
            {
                cb(_config.OutputPath);
            }
        }

        private void RunMp4Loop()
        {
            int width = _config.CaptureBounds.Width;
            int height = _config.CaptureBounds.Height;
            int fps = Math.Max(10, Math.Min(60, _config.Fps));
            bool hasAudio = (_audioEngine != null) && (_config.CaptureSystemAudio || _config.CaptureMicrophone);

            IntPtr screenDC = IntPtr.Zero;
            IntPtr memDC = IntPtr.Zero;
            IntPtr hDib = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            IntPtr pDibBits = IntPtr.Zero;
            Graphics dibGraphics = null;
            NativeMethods.IMFSinkWriter writer = null;

            uint videoStreamIndex = 0;
            uint audioStreamIndex = 0;

            try
            {
                screenDC = NativeMethods.GetDC(IntPtr.Zero);
                memDC = NativeMethods.CreateCompatibleDC(screenDC);
                NativeMethods.BITMAPINFO bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = width;
                bmi.bmiHeader.biHeight = -height; // Top-down DIB matches positive MF_MT_DEFAULT_STRIDE
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0; // BI_RGB

                hDib = NativeMethods.CreateDIBSection(memDC, ref bmi, 0, out pDibBits, IntPtr.Zero, 0);
                if (hDib == IntPtr.Zero || pDibBits == IntPtr.Zero)
                {
                    _lastError = "CreateDIBSection failed.";
                    return;
                }
                oldObj = NativeMethods.SelectObject(memDC, hDib);
                dibGraphics = Graphics.FromHdc(memDC);

                writer = CreateConfiguredSinkWriter(_config.OutputPath, width, height, fps, _config.VideoBitrate, hasAudio, true, out videoStreamIndex, out audioStreamIndex);
                if (writer == null)
                {
                    // Fallback to software MFT if hardware encoder rejects configuration
                    writer = CreateConfiguredSinkWriter(_config.OutputPath, width, height, fps, _config.VideoBitrate, hasAudio, false, out videoStreamIndex, out audioStreamIndex);
                }
                if (writer == null)
                {
                    _lastError = "Failed to initialize Media Foundation MP4 SinkWriter.";
                    return;
                }

                long frameDurHns = 10000000L / fps;
                double frameIntervalTicks = (double)Stopwatch.Frequency / (double)fps;
                uint frameByteCount = (uint)(width * height * 4);

                const int audioChunkFrames = 960; // 20 ms at 48 kHz
                const long audioChunkDurHns = 200000L; // 20 ms in 100-ns units
                short[] pcmChunk = new short[audioChunkFrames * 2];
                byte[] pcmBytes = new byte[audioChunkFrames * 4];
                long audioSamplesWritten = 0;

                long fpsWindowStart = Stopwatch.GetTimestamp();
                int fpsWindowFrames = 0;
                int nextFrameIdx = 0;
                long lastVideoTsHns = -1;

                while (!_stopRequested)
                {
                    if (_isPaused)
                    {
                        Thread.Sleep(15);
                        continue;
                    }

                    long now = Stopwatch.GetTimestamp();
                    long activeTicks = now - _startTicks - _pausedTotalTicks;
                    if (activeTicks < 0) activeTicks = 0;

                    if (_config.AutoStopSeconds > 0 && ((double)activeTicks / (double)Stopwatch.Frequency) >= _config.AutoStopSeconds)
                    {
                        Action autoCb = AutoStopReached;
                        if (autoCb != null) autoCb();
                        break;
                    }

                    long targetTicks = (long)(nextFrameIdx * frameIntervalTicks);
                    if (activeTicks < targetTicks)
                    {
                        double waitMs = ((targetTicks - activeTicks) * 1000.0) / (double)Stopwatch.Frequency;
                        if (waitMs > 2.0) Thread.Sleep((int)(waitMs - 1.0));
                        else Thread.SpinWait(200);
                        continue;
                    }

                    // Determine current capture origin (tracks moving window if TargetMode == Window)
                    Rectangle curBounds = GetCurrentCaptureBounds();

                    NativeMethods.BitBlt(memDC, 0, 0, width, height, screenDC, curBounds.X, curBounds.Y, NativeMethods.SRCCOPY);
                    if (_inputTracker != null)
                    {
                        _inputTracker.RenderOverlaysOntoFrame(
                            dibGraphics,
                            memDC,
                            curBounds,
                            _config.ShowCursor,
                            _config.ShowCursorHalo,
                            _config.ShowClickRipples,
                            _config.ShowKeystrokes);
                    }

                    long sampleTimeHns = (long)((activeTicks * 10000000.0) / (double)Stopwatch.Frequency);
                    if (sampleTimeHns <= lastVideoTsHns)
                    {
                        sampleTimeHns = lastVideoTsHns + 10000L;
                    }
                    lastVideoTsHns = sampleTimeHns;

                    // Write Video Sample
                    NativeMethods.IMFMediaBuffer vBuf;
                    if (NativeMethods.MFCreateMemoryBuffer(frameByteCount, out vBuf) == 0 && vBuf != null)
                    {
                        IntPtr dstPtr;
                        uint maxL, curL;
                        if (vBuf.Lock(out dstPtr, out maxL, out curL) == 0)
                        {
                            NativeMethods.CopyMemory(dstPtr, pDibBits, frameByteCount);
                            vBuf.Unlock();
                            vBuf.SetCurrentLength(frameByteCount);

                            NativeMethods.IMFSample vSample;
                            if (NativeMethods.MFCreateSample(out vSample) == 0 && vSample != null)
                            {
                                vSample.AddBuffer(vBuf);
                                vSample.SetSampleTime(sampleTimeHns);
                                vSample.SetSampleDuration(frameDurHns);
                                lock (_writerLock)
                                {
                                    writer.WriteSample(videoStreamIndex, vSample);
                                }
                                Marshal.ReleaseComObject(vSample);
                                _framesWritten++;
                            }
                        }
                        Marshal.ReleaseComObject(vBuf);
                    }

                    // Write all due 20ms Audio Samples synchronized to video clock
                    if (hasAudio)
                    {
                        while (true)
                        {
                            long nextAudioTsHns = (audioSamplesWritten * 10000000L) / WasapiCaptureStream.TargetSampleRate;
                            if (nextAudioTsHns > sampleTimeHns + audioChunkDurHns) break;

                            _audioEngine.PopMixedPcmChunk(audioChunkFrames, _config.SystemAudioGain, _config.MicrophoneGain, pcmChunk);
                            Buffer.BlockCopy(pcmChunk, 0, pcmBytes, 0, pcmBytes.Length);

                            NativeMethods.IMFMediaBuffer aBuf;
                            if (NativeMethods.MFCreateMemoryBuffer((uint)pcmBytes.Length, out aBuf) == 0 && aBuf != null)
                            {
                                IntPtr aPtr;
                                uint aMax, aCur;
                                if (aBuf.Lock(out aPtr, out aMax, out aCur) == 0)
                                {
                                    Marshal.Copy(pcmBytes, 0, aPtr, pcmBytes.Length);
                                    aBuf.Unlock();
                                    aBuf.SetCurrentLength((uint)pcmBytes.Length);

                                    NativeMethods.IMFSample aSample;
                                    if (NativeMethods.MFCreateSample(out aSample) == 0 && aSample != null)
                                    {
                                        aSample.AddBuffer(aBuf);
                                        aSample.SetSampleTime(nextAudioTsHns);
                                        aSample.SetSampleDuration(audioChunkDurHns);
                                        lock (_writerLock)
                                        {
                                            writer.WriteSample(audioStreamIndex, aSample);
                                        }
                                        Marshal.ReleaseComObject(aSample);
                                    }
                                }
                                Marshal.ReleaseComObject(aBuf);
                            }
                            audioSamplesWritten += audioChunkFrames;
                        }
                    }

                    nextFrameIdx++;
                    // If lagging behind by > 2 frames, advance frame schedule cleanly without burst-dropping timestamps
                    int expectedIdx = (int)(activeTicks / frameIntervalTicks);
                    if (expectedIdx > nextFrameIdx + 1)
                    {
                        nextFrameIdx = expectedIdx;
                    }

                    fpsWindowFrames++;
                    double elapsedWin = (now - fpsWindowStart) / (double)Stopwatch.Frequency;
                    if (elapsedWin >= 0.5)
                    {
                        _currentFps = (float)(fpsWindowFrames / elapsedWin);
                        fpsWindowFrames = 0;
                        fpsWindowStart = now;
                    }
                }

                if (writer != null && _framesWritten > 0)
                {
                    lock (_writerLock)
                    {
                        writer.Finalize_();
                    }
                }
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
            }
            finally
            {
                if (writer != null) Marshal.ReleaseComObject(writer);
                if (dibGraphics != null) dibGraphics.Dispose();
                if (oldObj != IntPtr.Zero && memDC != IntPtr.Zero) NativeMethods.SelectObject(memDC, oldObj);
                if (hDib != IntPtr.Zero) NativeMethods.DeleteObject(hDib);
                if (memDC != IntPtr.Zero) NativeMethods.DeleteDC(memDC);
                if (screenDC != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDC);
            }
        }

        private void RunGifLoop()
        {
            int width = _config.CaptureBounds.Width;
            int height = _config.CaptureBounds.Height;
            int gifFps = Math.Max(5, Math.Min(20, _config.Fps));
            double frameIntervalTicks = (double)Stopwatch.Frequency / (double)gifFps;

            int outW = width;
            int outH = height;
            int maxW = Math.Max(320, _config.GifMaxWidth);
            if (outW > maxW)
            {
                double scale = (double)maxW / (double)outW;
                outW = maxW;
                outH = Math.Max(64, (int)Math.Round(height * scale));
            }

            IntPtr screenDC = IntPtr.Zero;
            IntPtr memDC = IntPtr.Zero;
            IntPtr hDib = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            IntPtr pDibBits = IntPtr.Zero;
            Graphics dibGraphics = null;
            AnimatedGifWriter gifWriter = null;

            try
            {
                screenDC = NativeMethods.GetDC(IntPtr.Zero);
                memDC = NativeMethods.CreateCompatibleDC(screenDC);
                NativeMethods.BITMAPINFO bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = width;
                bmi.bmiHeader.biHeight = -height;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0;

                hDib = NativeMethods.CreateDIBSection(memDC, ref bmi, 0, out pDibBits, IntPtr.Zero, 0);
                if (hDib == IntPtr.Zero) return;
                oldObj = NativeMethods.SelectObject(memDC, hDib);
                dibGraphics = Graphics.FromHdc(memDC);

                gifWriter = new AnimatedGifWriter(_config.OutputPath, gifFps);
                byte[] pixelBytes = new byte[width * height * 4];
                int stride = width * 4;
                int nextFrameIdx = 0;
                long fpsWinStart = Stopwatch.GetTimestamp();
                int fpsWinFrames = 0;

                while (!_stopRequested)
                {
                    if (_isPaused)
                    {
                        Thread.Sleep(20);
                        continue;
                    }

                    long now = Stopwatch.GetTimestamp();
                    long activeTicks = now - _startTicks - _pausedTotalTicks;
                    if (activeTicks < 0) activeTicks = 0;

                    if (_config.AutoStopSeconds > 0 && ((double)activeTicks / (double)Stopwatch.Frequency) >= _config.AutoStopSeconds)
                    {
                        Action autoCb = AutoStopReached;
                        if (autoCb != null) autoCb();
                        break;
                    }

                    long targetTicks = (long)(nextFrameIdx * frameIntervalTicks);
                    if (activeTicks < targetTicks)
                    {
                        double waitMs = ((targetTicks - activeTicks) * 1000.0) / (double)Stopwatch.Frequency;
                        if (waitMs > 2.0) Thread.Sleep((int)(waitMs - 1.0));
                        else Thread.Sleep(1);
                        continue;
                    }

                    Rectangle curBounds = GetCurrentCaptureBounds();
                    NativeMethods.BitBlt(memDC, 0, 0, width, height, screenDC, curBounds.X, curBounds.Y, NativeMethods.SRCCOPY);
                    if (_inputTracker != null)
                    {
                        _inputTracker.RenderOverlaysOntoFrame(
                            dibGraphics,
                            memDC,
                            curBounds,
                            _config.ShowCursor,
                            _config.ShowCursorHalo,
                            _config.ShowClickRipples,
                            _config.ShowKeystrokes);
                    }

                    Marshal.Copy(pDibBits, pixelBytes, 0, pixelBytes.Length);
                    BitmapSource src = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixelBytes, stride);
                    if (outW != width)
                    {
                        double sx = (double)outW / (double)width;
                        double sy = (double)outH / (double)height;
                        src = new TransformedBitmap(src, new ScaleTransform(sx, sy));
                    }
                    src.Freeze();
                    gifWriter.WriteFrame(src);
                    _framesWritten++;
                    nextFrameIdx++;

                    int expectedIdx = (int)(activeTicks / frameIntervalTicks);
                    if (expectedIdx > nextFrameIdx + 1) nextFrameIdx = expectedIdx;

                    fpsWinFrames++;
                    double elapsedWin = (now - fpsWinStart) / (double)Stopwatch.Frequency;
                    if (elapsedWin >= 0.5)
                    {
                        _currentFps = (float)(fpsWinFrames / elapsedWin);
                        fpsWinFrames = 0;
                        fpsWinStart = now;
                    }
                }

                gifWriter.Finish();
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
            }
            finally
            {
                if (gifWriter != null) gifWriter.Dispose();
                if (dibGraphics != null) dibGraphics.Dispose();
                if (oldObj != IntPtr.Zero && memDC != IntPtr.Zero) NativeMethods.SelectObject(memDC, oldObj);
                if (hDib != IntPtr.Zero) NativeMethods.DeleteObject(hDib);
                if (memDC != IntPtr.Zero) NativeMethods.DeleteDC(memDC);
                if (screenDC != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDC);
            }
        }

        private Rectangle GetCurrentCaptureBounds()
        {
            if (_config.TargetMode == CaptureTargetMode.Window && _config.TargetWindowHandle != IntPtr.Zero && NativeMethods.IsWindow(_config.TargetWindowHandle))
            {
                NativeMethods.RECT r;
                if (NativeMethods.DwmGetWindowAttribute(_config.TargetWindowHandle, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(NativeMethods.RECT))) != 0)
                {
                    NativeMethods.GetWindowRect(_config.TargetWindowHandle, out r);
                }
                int vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
                int vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
                int vw = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
                int vh = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
                int x = Math.Max(vx, Math.Min(vx + vw - _config.CaptureBounds.Width, r.Left));
                int y = Math.Max(vy, Math.Min(vy + vh - _config.CaptureBounds.Height, r.Top));
                return new Rectangle(x, y, _config.CaptureBounds.Width, _config.CaptureBounds.Height);
            }
            return _config.CaptureBounds;
        }

        internal static NativeMethods.IMFSinkWriter CreateConfiguredSinkWriter(
            string outputPath,
            int width,
            int height,
            int fps,
            uint bitrate,
            bool enableAudio,
            bool useHardware,
            out uint videoStreamIndex,
            out uint audioStreamIndex)
        {
            videoStreamIndex = 0;
            audioStreamIndex = 0;

            NativeMethods.IMFAttributes attrs = null;
            NativeMethods.IMFSinkWriter writer = null;
            NativeMethods.IMFMediaType vOut = null;
            NativeMethods.IMFMediaType vIn = null;
            NativeMethods.IMFMediaType aOut = null;
            NativeMethods.IMFMediaType aIn = null;

            try
            {
                NativeMethods.MFCreateAttributes(out attrs, 2);
                Guid gHw = NativeMethods.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS;
                attrs.SetUINT32(ref gHw, useHardware ? 1u : 0u);

                if (NativeMethods.MFCreateSinkWriterFromURL(outputPath, IntPtr.Zero, attrs, out writer) != 0 || writer == null)
                {
                    return null;
                }

                Guid gMajor = NativeMethods.MF_MT_MAJOR_TYPE;
                Guid gSub = NativeMethods.MF_MT_SUBTYPE;
                Guid gBr = NativeMethods.MF_MT_AVG_BITRATE;
                Guid gIl = NativeMethods.MF_MT_INTERLACE_MODE;
                Guid gFs = NativeMethods.MF_MT_FRAME_SIZE;
                Guid gFr = NativeMethods.MF_MT_FRAME_RATE;
                Guid gPar = NativeMethods.MF_MT_PIXEL_ASPECT_RATIO;
                Guid gStride = NativeMethods.MF_MT_DEFAULT_STRIDE;

                Guid mtVideo = NativeMethods.MFMediaType_Video;
                Guid subH264 = NativeMethods.MFVideoFormat_H264;
                Guid subRgb32 = NativeMethods.MFVideoFormat_RGB32;

                NativeMethods.MFCreateMediaType(out vOut);
                vOut.SetGUID(ref gMajor, ref mtVideo);
                vOut.SetGUID(ref gSub, ref subH264);
                vOut.SetUINT32(ref gBr, bitrate);
                vOut.SetUINT32(ref gIl, 2); // Progressive
                vOut.SetUINT64(ref gFs, NativeMethods.Pack2UInt32((uint)width, (uint)height));
                vOut.SetUINT64(ref gFr, NativeMethods.Pack2UInt32((uint)fps, 1));
                vOut.SetUINT64(ref gPar, NativeMethods.Pack2UInt32(1, 1));
                if (writer.AddStream(vOut, out videoStreamIndex) != 0)
                {
                    Marshal.ReleaseComObject(writer);
                    return null;
                }

                NativeMethods.MFCreateMediaType(out vIn);
                vIn.SetGUID(ref gMajor, ref mtVideo);
                vIn.SetGUID(ref gSub, ref subRgb32);
                vIn.SetUINT32(ref gIl, 2);
                vIn.SetUINT64(ref gFs, NativeMethods.Pack2UInt32((uint)width, (uint)height));
                vIn.SetUINT64(ref gFr, NativeMethods.Pack2UInt32((uint)fps, 1));
                vIn.SetUINT64(ref gPar, NativeMethods.Pack2UInt32(1, 1));
                vIn.SetUINT32(ref gStride, (uint)(width * 4)); // Positive stride = top-down RGB32
                if (writer.SetInputMediaType(videoStreamIndex, vIn, null) != 0)
                {
                    Marshal.ReleaseComObject(writer);
                    return null;
                }

                if (enableAudio)
                {
                    Guid mtAudio = NativeMethods.MFMediaType_Audio;
                    Guid subAac = NativeMethods.MFAudioFormat_AAC;
                    Guid subPcm = NativeMethods.MFAudioFormat_PCM;
                    Guid gCh = NativeMethods.MF_MT_AUDIO_NUM_CHANNELS;
                    Guid gSr = NativeMethods.MF_MT_AUDIO_SAMPLES_PER_SECOND;
                    Guid gBps = NativeMethods.MF_MT_AUDIO_BITS_PER_SAMPLE;
                    Guid gAbps = NativeMethods.MF_MT_AUDIO_AVG_BYTES_PER_SECOND;
                    Guid gAlign = NativeMethods.MF_MT_AUDIO_BLOCK_ALIGNMENT;

                    NativeMethods.MFCreateMediaType(out aOut);
                    aOut.SetGUID(ref gMajor, ref mtAudio);
                    aOut.SetGUID(ref gSub, ref subAac);
                    aOut.SetUINT32(ref gBps, 16);
                    aOut.SetUINT32(ref gSr, (uint)WasapiCaptureStream.TargetSampleRate);
                    aOut.SetUINT32(ref gCh, 2);
                    aOut.SetUINT32(ref gAbps, 20000); // 160 kbps AAC
                    if (writer.AddStream(aOut, out audioStreamIndex) == 0)
                    {
                        NativeMethods.MFCreateMediaType(out aIn);
                        aIn.SetGUID(ref gMajor, ref mtAudio);
                        aIn.SetGUID(ref gSub, ref subPcm);
                        aIn.SetUINT32(ref gBps, 16);
                        aIn.SetUINT32(ref gSr, (uint)WasapiCaptureStream.TargetSampleRate);
                        aIn.SetUINT32(ref gCh, 2);
                        aIn.SetUINT32(ref gAlign, 4);
                        aIn.SetUINT32(ref gAbps, (uint)(WasapiCaptureStream.TargetSampleRate * 4));
                        if (writer.SetInputMediaType(audioStreamIndex, aIn, null) != 0)
                        {
                            Marshal.ReleaseComObject(writer);
                            return null;
                        }
                    }
                }

                if (writer.BeginWriting() != 0)
                {
                    Marshal.ReleaseComObject(writer);
                    return null;
                }

                return writer;
            }
            finally
            {
                if (attrs != null) Marshal.ReleaseComObject(attrs);
                if (vOut != null) Marshal.ReleaseComObject(vOut);
                if (vIn != null) Marshal.ReleaseComObject(vIn);
                if (aOut != null) Marshal.ReleaseComObject(aOut);
                if (aIn != null) Marshal.ReleaseComObject(aIn);
            }
        }

        public static bool CaptureScaledPixels(Rectangle bounds, int destW, int destH, byte[] destPixels)
        {
            int sw = Math.Max(1, bounds.Width);
            int sh = Math.Max(1, bounds.Height);
            int dw = Math.Max(1, destW);
            int dh = Math.Max(1, destH);
            int needed = dw * dh * 4;
            if (destPixels == null || destPixels.Length < needed) return false;

            IntPtr screenDC = IntPtr.Zero;
            IntPtr memDC = IntPtr.Zero;
            IntPtr hDib = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            IntPtr pBits = IntPtr.Zero;

            try
            {
                screenDC = NativeMethods.GetDC(IntPtr.Zero);
                memDC = NativeMethods.CreateCompatibleDC(screenDC);
                NativeMethods.BITMAPINFO bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = dw;
                bmi.bmiHeader.biHeight = -dh;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0;

                hDib = NativeMethods.CreateDIBSection(memDC, ref bmi, 0, out pBits, IntPtr.Zero, 0);
                if (hDib == IntPtr.Zero) return false;
                oldObj = NativeMethods.SelectObject(memDC, hDib);
                NativeMethods.SetStretchBltMode(memDC, 4); // HALFTONE
                NativeMethods.StretchBlt(memDC, 0, 0, dw, dh, screenDC, bounds.X, bounds.Y, sw, sh, NativeMethods.SRCCOPY);
                Marshal.Copy(pBits, destPixels, 0, needed);
                return true;
            }
            finally
            {
                if (oldObj != IntPtr.Zero && memDC != IntPtr.Zero) NativeMethods.SelectObject(memDC, oldObj);
                if (hDib != IntPtr.Zero) NativeMethods.DeleteObject(hDib);
                if (memDC != IntPtr.Zero) NativeMethods.DeleteDC(memDC);
                if (screenDC != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDC);
            }
        }

        public static BitmapSource CaptureScreenBitmap(Rectangle bounds)
        {
            int w = Math.Max(1, bounds.Width);
            int h = Math.Max(1, bounds.Height);
            IntPtr screenDC = IntPtr.Zero;
            IntPtr memDC = IntPtr.Zero;
            IntPtr hDib = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            IntPtr pBits = IntPtr.Zero;

            try
            {
                screenDC = NativeMethods.GetDC(IntPtr.Zero);
                memDC = NativeMethods.CreateCompatibleDC(screenDC);
                NativeMethods.BITMAPINFO bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = w;
                bmi.bmiHeader.biHeight = -h;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0;

                hDib = NativeMethods.CreateDIBSection(memDC, ref bmi, 0, out pBits, IntPtr.Zero, 0);
                if (hDib == IntPtr.Zero) return null;
                oldObj = NativeMethods.SelectObject(memDC, hDib);
                NativeMethods.BitBlt(memDC, 0, 0, w, h, screenDC, bounds.X, bounds.Y, NativeMethods.SRCCOPY);

                int stride = w * 4;
                byte[] pixels = new byte[stride * h];
                Marshal.Copy(pBits, pixels, 0, pixels.Length);
                BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
                bmp.Freeze();
                return bmp;
            }
            finally
            {
                if (oldObj != IntPtr.Zero && memDC != IntPtr.Zero) NativeMethods.SelectObject(memDC, oldObj);
                if (hDib != IntPtr.Zero) NativeMethods.DeleteObject(hDib);
                if (memDC != IntPtr.Zero) NativeMethods.DeleteDC(memDC);
                if (screenDC != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDC);
            }
        }

        public static BitmapSource CaptureScreenshot(Rectangle bounds, string outputPngPath, bool copyToClipboard)
        {
            BitmapSource bmp = CaptureScreenBitmap(bounds);
            if (bmp == null) return null;

            string dir = Path.GetDirectoryName(outputPngPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (FileStream fs = new FileStream(outputPngPath, FileMode.Create, FileAccess.Write))
            {
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                enc.Save(fs);
            }

            if (copyToClipboard)
            {
                try
                {
                    Clipboard.SetImage(bmp);
                }
                catch
                {
                }
            }
            return bmp;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace LiteRec
{
    public sealed class AudioDeviceInfo
    {
        public string Id;
        public string Name;
        public bool IsDefault;

        public override string ToString()
        {
            return IsDefault ? Name + " (Default)" : Name;
        }
    }

    internal sealed class FloatRingBuffer
    {
        private readonly float[] _buffer;
        private readonly object _lockObj;
        private int _readPos;
        private int _writePos;
        private int _count;

        public FloatRingBuffer(int capacityFloats)
        {
            _buffer = new float[capacityFloats];
            _lockObj = new object();
            _readPos = 0;
            _writePos = 0;
            _count = 0;
        }

        public void Clear()
        {
            lock (_lockObj)
            {
                _readPos = 0;
                _writePos = 0;
                _count = 0;
            }
        }

        public void WriteStereo(float left, float right)
        {
            lock (_lockObj)
            {
                if (_count + 2 > _buffer.Length)
                {
                    // Drop oldest stereo frame on overflow to keep low latency
                    _readPos = (_readPos + 2) % _buffer.Length;
                    _count -= 2;
                }
                _buffer[_writePos] = left;
                _writePos = (_writePos + 1) % _buffer.Length;
                _buffer[_writePos] = right;
                _writePos = (_writePos + 1) % _buffer.Length;
                _count += 2;
            }
        }

        public void WriteStereoBatch(float[] samples, int floatCount)
        {
            if (floatCount <= 0) return;
            lock (_lockObj)
            {
                int cap = _buffer.Length;
                if (floatCount >= cap)
                {
                    int start = floatCount - cap;
                    Array.Copy(samples, start, _buffer, 0, cap);
                    _readPos = 0;
                    _writePos = 0;
                    _count = cap;
                    return;
                }

                int overflow = (_count + floatCount) - cap;
                if (overflow > 0)
                {
                    // Keep stereo alignment
                    if ((overflow & 1) != 0) overflow++;
                    if (overflow > _count) overflow = _count;
                    _readPos = (_readPos + overflow) % cap;
                    _count -= overflow;
                }

                int firstPart = Math.Min(floatCount, cap - _writePos);
                Array.Copy(samples, 0, _buffer, _writePos, firstPart);
                int remaining = floatCount - firstPart;
                if (remaining > 0)
                {
                    Array.Copy(samples, firstPart, _buffer, 0, remaining);
                }
                _writePos = (_writePos + floatCount) % cap;
                _count += floatCount;
            }
        }

        public int Read(float[] dest, int floatCount)
        {
            lock (_lockObj)
            {
                int toRead = Math.Min(floatCount, _count);
                // Keep stereo pair alignment
                toRead = toRead & ~1;
                int cap = _buffer.Length;
                int firstPart = Math.Min(toRead, cap - _readPos);
                if (firstPart > 0)
                {
                    Array.Copy(_buffer, _readPos, dest, 0, firstPart);
                }
                int remaining = toRead - firstPart;
                if (remaining > 0)
                {
                    Array.Copy(_buffer, 0, dest, firstPart, remaining);
                }
                _readPos = (_readPos + toRead) % cap;
                _count -= toRead;

                for (int i = toRead; i < floatCount; i++)
                {
                    dest[i] = 0.0f;
                }
                return toRead;
            }
        }
    }

    internal sealed class WasapiCaptureStream : IDisposable
    {
        public const int TargetSampleRate = 48000;

        private readonly bool _isLoopback;
        private readonly string _deviceId;
        private readonly FloatRingBuffer _ring;
        private Thread _thread;
        private volatile bool _running;
        private volatile bool _enqueueSamples;
        private volatile bool _paused;
        private volatile float _currentPeak;
        private volatile string _lastError;

        public float CurrentPeak { get { return _currentPeak; } }
        public string LastError { get { return _lastError; } }
        public bool IsRunning { get { return _running; } }

        public WasapiCaptureStream(bool isLoopback, string deviceId)
        {
            _isLoopback = isLoopback;
            _deviceId = deviceId ?? "";
            // 2 seconds stereo float capacity at 48kHz
            _ring = new FloatRingBuffer(TargetSampleRate * 2 * 2);
        }

        public void SetRecordingState(bool active, bool paused)
        {
            if (active && !_enqueueSamples)
            {
                _ring.Clear();
            }
            if (paused && !_paused)
            {
                _ring.Clear();
            }
            _paused = paused;
            _enqueueSamples = active;
        }

        public void ClearBuffer()
        {
            _ring.Clear();
        }

        public void ReadStereoFloats(float[] dest, int stereoFrames)
        {
            _ring.Read(dest, stereoFrames * 2);
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _lastError = null;
            _thread = new Thread(CaptureLoop);
            _thread.IsBackground = true;
            _thread.Name = _isLoopback ? "LiteRec-WASAPI-Loopback" : "LiteRec-WASAPI-Mic";
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            _enqueueSamples = false;
            if (_thread != null && _thread.IsAlive)
            {
                _thread.Join(800);
            }
            _thread = null;
            _currentPeak = 0.0f;
        }

        private void CaptureLoop()
        {
            NativeMethods.IMMDeviceEnumerator enumerator = null;
            NativeMethods.IMMDevice device = null;
            NativeMethods.IAudioClient audioClient = null;
            NativeMethods.IAudioCaptureClient captureClient = null;
            IntPtr pMixFormat = IntPtr.Zero;

            try
            {
                enumerator = (NativeMethods.IMMDeviceEnumerator)(new NativeMethods.MMDeviceEnumeratorComObject());
                int hr;
                if (!string.IsNullOrEmpty(_deviceId))
                {
                    hr = enumerator.GetDevice(_deviceId, out device);
                    if (hr != 0 || device == null)
                    {
                        hr = enumerator.GetDefaultAudioEndpoint(_isLoopback ? 0 : 1, 0, out device);
                    }
                }
                else
                {
                    hr = enumerator.GetDefaultAudioEndpoint(_isLoopback ? 0 : 1, 0, out device);
                }

                if (hr != 0 || device == null)
                {
                    _lastError = string.Format("No audio endpoint found (0x{0:X8})", hr);
                    _running = false;
                    return;
                }

                Guid iidAudioClient = NativeMethods.IID_IAudioClient;
                object objAc;
                hr = device.Activate(ref iidAudioClient, 23, IntPtr.Zero, out objAc);
                if (hr != 0 || objAc == null)
                {
                    _lastError = string.Format("IAudioClient activate failed (0x{0:X8})", hr);
                    _running = false;
                    return;
                }
                audioClient = (NativeMethods.IAudioClient)objAc;

                hr = audioClient.GetMixFormat(out pMixFormat);
                if (hr != 0 || pMixFormat == IntPtr.Zero)
                {
                    _lastError = string.Format("GetMixFormat failed (0x{0:X8})", hr);
                    _running = false;
                    return;
                }

                ushort formatTag = (ushort)Marshal.ReadInt16(pMixFormat, 0);
                int channels = Marshal.ReadInt16(pMixFormat, 2);
                int sampleRate = Marshal.ReadInt32(pMixFormat, 4);
                int blockAlign = Marshal.ReadInt16(pMixFormat, 12);
                int bitsPerSample = Marshal.ReadInt16(pMixFormat, 14);
                bool isFloat = (formatTag == 3);
                if (formatTag == 0xFFFE)
                {
                    byte[] gBytes = new byte[16];
                    Marshal.Copy(IntPtr.Add(pMixFormat, 24), gBytes, 0, 16);
                    Guid subFmt = new Guid(gBytes);
                    isFloat = (subFmt == NativeMethods.KSDATAFORMAT_SUBTYPE_IEEE_FLOAT);
                }

                int streamFlags = _isLoopback ? NativeMethods.AUDCLNT_STREAMFLAGS_LOOPBACK : 0;
                // 200ms buffer
                hr = audioClient.Initialize(NativeMethods.AUDCLNT_SHAREMODE_SHARED, streamFlags, 2000000, 0, pMixFormat, IntPtr.Zero);
                if (hr != 0)
                {
                    _lastError = string.Format("IAudioClient.Initialize failed (0x{0:X8})", hr);
                    _running = false;
                    return;
                }

                Guid iidCapture = NativeMethods.IID_IAudioCaptureClient;
                object objCap;
                hr = audioClient.GetService(ref iidCapture, out objCap);
                if (hr != 0 || objCap == null)
                {
                    _lastError = string.Format("GetService IAudioCaptureClient failed (0x{0:X8})", hr);
                    _running = false;
                    return;
                }
                captureClient = (NativeMethods.IAudioCaptureClient)objCap;

                hr = audioClient.Start();
                if (hr != 0)
                {
                    _lastError = string.Format("IAudioClient.Start failed (0x{0:X8})", hr);
                    _running = false;
                    return;
                }

                byte[] rawBuf = new byte[65536];
                float[] stereoIn = new float[32768];
                float[] resampledOut = new float[65536];
                double resamplePos = 0.0;
                float lastL = 0.0f;
                float lastR = 0.0f;
                bool hasLast = false;

                while (_running)
                {
                    uint packetLen = 0;
                    hr = captureClient.GetNextPacketSize(out packetLen);
                    if (hr != 0)
                    {
                        break;
                    }

                    if (packetLen == 0)
                    {
                        _currentPeak *= 0.85f;
                        if (_currentPeak < 0.002f) _currentPeak = 0.0f;
                        Thread.Sleep(5);
                        continue;
                    }

                    float packetPeak = 0.0f;
                    while (packetLen > 0 && _running)
                    {
                        IntPtr pData;
                        uint framesAvailable;
                        uint flags;
                        ulong devPos;
                        ulong qpcPos;
                        hr = captureClient.GetBuffer(out pData, out framesAvailable, out flags, out devPos, out qpcPos);
                        if (hr != 0) break;

                        int frames = (int)framesAvailable;
                        int bytesNeeded = frames * blockAlign;
                        if (bytesNeeded > rawBuf.Length) rawBuf = new byte[bytesNeeded];
                        if (frames * 2 > stereoIn.Length) stereoIn = new float[frames * 2];

                        bool isSilent = ((flags & NativeMethods.AUDCLNT_BUFFERFLAGS_SILENT) != 0) || (pData == IntPtr.Zero);
                        if (isSilent)
                        {
                            Array.Clear(stereoIn, 0, frames * 2);
                        }
                        else
                        {
                            Marshal.Copy(pData, rawBuf, 0, bytesNeeded);
                            ConvertToStereoFloat(rawBuf, frames, channels, bitsPerSample, isFloat, stereoIn, ref packetPeak);
                        }

                        captureClient.ReleaseBuffer(framesAvailable);

                        if (_enqueueSamples && !_paused && frames > 0)
                        {
                            if (sampleRate == TargetSampleRate)
                            {
                                _ring.WriteStereoBatch(stereoIn, frames * 2);
                            }
                            else
                            {
                                double step = (double)sampleRate / (double)TargetSampleRate;
                                int maxOutFrames = (int)Math.Ceiling(frames / step) + 4;
                                if (maxOutFrames * 2 > resampledOut.Length)
                                {
                                    resampledOut = new float[maxOutFrames * 2];
                                }
                                int outIdx = 0;
                                while (resamplePos < frames)
                                {
                                    int idx0 = (int)Math.Floor(resamplePos);
                                    double frac = resamplePos - idx0;
                                    float l0, r0, l1, r1;
                                    if (idx0 < 0)
                                    {
                                        l0 = hasLast ? lastL : stereoIn[0];
                                        r0 = hasLast ? lastR : stereoIn[1];
                                        l1 = stereoIn[0];
                                        r1 = stereoIn[1];
                                    }
                                    else
                                    {
                                        l0 = stereoIn[idx0 * 2];
                                        r0 = stereoIn[idx0 * 2 + 1];
                                        int idx1 = (idx0 + 1 < frames) ? (idx0 + 1) : idx0;
                                        l1 = stereoIn[idx1 * 2];
                                        r1 = stereoIn[idx1 * 2 + 1];
                                    }
                                    resampledOut[outIdx++] = (float)(l0 + (l1 - l0) * frac);
                                    resampledOut[outIdx++] = (float)(r0 + (r1 - r0) * frac);
                                    resamplePos += step;
                                }
                                resamplePos -= frames;
                                lastL = stereoIn[(frames - 1) * 2];
                                lastR = stereoIn[(frames - 1) * 2 + 1];
                                hasLast = true;
                                if (outIdx > 0)
                                {
                                    _ring.WriteStereoBatch(resampledOut, outIdx);
                                }
                            }
                        }

                        hr = captureClient.GetNextPacketSize(out packetLen);
                        if (hr != 0) break;
                    }

                    if (packetPeak > _currentPeak)
                    {
                        _currentPeak = packetPeak;
                    }
                    else
                    {
                        _currentPeak = _currentPeak * 0.78f + packetPeak * 0.22f;
                    }
                }

                try { audioClient.Stop(); } catch { }
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
            }
            finally
            {
                if (pMixFormat != IntPtr.Zero) Marshal.FreeCoTaskMem(pMixFormat);
                if (captureClient != null) Marshal.ReleaseComObject(captureClient);
                if (audioClient != null) Marshal.ReleaseComObject(audioClient);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
                _running = false;
            }
        }

        private static void ConvertToStereoFloat(byte[] raw, int frames, int channels, int bitsPerSample, bool isFloat, float[] destStereo, ref float peak)
        {
            int bytesPerSample = bitsPerSample / 8;
            int stride = channels * bytesPerSample;
            for (int f = 0; f < frames; f++)
            {
                int baseOffset = f * stride;
                float l = ReadSample(raw, baseOffset, bitsPerSample, isFloat);
                float r = (channels >= 2) ? ReadSample(raw, baseOffset + bytesPerSample, bitsPerSample, isFloat) : l;
                destStereo[f * 2] = l;
                destStereo[f * 2 + 1] = r;
                float absL = l < 0 ? -l : l;
                float absR = r < 0 ? -r : r;
                if (absL > peak) peak = absL;
                if (absR > peak) peak = absR;
            }
            if (peak > 1.0f) peak = 1.0f;
        }

        private static float ReadSample(byte[] raw, int offset, int bits, bool isFloat)
        {
            if (isFloat && bits == 32)
            {
                return BitConverter.ToSingle(raw, offset);
            }
            if (bits == 16)
            {
                short v = BitConverter.ToInt16(raw, offset);
                return v / 32768.0f;
            }
            if (bits == 24)
            {
                int v = (raw[offset] << 8) | (raw[offset + 1] << 16) | (raw[offset + 2] << 24);
                return (v >> 8) / 8388608.0f;
            }
            if (bits == 32)
            {
                int v = BitConverter.ToInt32(raw, offset);
                return v / 2147483648.0f;
            }
            return 0.0f;
        }

        public void Dispose()
        {
            Stop();
        }
    }

    public sealed class AudioEngine : IDisposable
    {
        private WasapiCaptureStream _systemStream;
        private WasapiCaptureStream _micStream;
        private float[] _sysTemp;
        private float[] _micTemp;
        private bool _sysEnabled;
        private bool _micEnabled;
        private string _sysDevId;
        private string _micDevId;
        private volatile bool _micMutedLive;

        public float SystemPeak
        {
            get { return (_systemStream != null && _sysEnabled) ? _systemStream.CurrentPeak : 0.0f; }
        }

        public float MicPeak
        {
            get { return (_micStream != null && _micEnabled && !_micMutedLive) ? _micStream.CurrentPeak : 0.0f; }
        }

        public bool MicMutedLive
        {
            get { return _micMutedLive; }
            set { _micMutedLive = value; }
        }

        public AudioEngine()
        {
            _sysTemp = new float[4096];
            _micTemp = new float[4096];
        }

        public static List<AudioDeviceInfo> EnumerateDevices(bool isCapture)
        {
            List<AudioDeviceInfo> list = new List<AudioDeviceInfo>();
            NativeMethods.IMMDeviceEnumerator enumerator = null;
            NativeMethods.IMMDeviceCollection collection = null;
            NativeMethods.IMMDevice defaultDev = null;

            try
            {
                enumerator = (NativeMethods.IMMDeviceEnumerator)(new NativeMethods.MMDeviceEnumeratorComObject());
                string defaultId = "";
                if (enumerator.GetDefaultAudioEndpoint(isCapture ? 1 : 0, 0, out defaultDev) == 0 && defaultDev != null)
                {
                    defaultDev.GetId(out defaultId);
                    Marshal.ReleaseComObject(defaultDev);
                    defaultDev = null;
                }

                int hr = enumerator.EnumAudioEndpoints(isCapture ? 1 : 0, NativeMethods.DEVICE_STATE_ACTIVE, out collection);
                if (hr == 0 && collection != null)
                {
                    uint count;
                    collection.GetCount(out count);
                    NativeMethods.PROPERTYKEY pkey = NativeMethods.PKEY_Device_FriendlyName;
                    for (uint i = 0; i < count; i++)
                    {
                        NativeMethods.IMMDevice dev;
                        if (collection.Item(i, out dev) != 0 || dev == null) continue;
                        try
                        {
                            string id;
                            dev.GetId(out id);
                            string name = isCapture ? "Microphone" : "Speakers";
                            NativeMethods.IPropertyStore store;
                            if (dev.OpenPropertyStore(0, out store) == 0 && store != null)
                            {
                                try
                                {
                                    NativeMethods.PROPVARIANT pv;
                                    if (store.GetValue(ref pkey, out pv) == 0)
                                    {
                                        if (pv.vt == 31 && pv.ptrVal != IntPtr.Zero)
                                        {
                                            name = Marshal.PtrToStringUni(pv.ptrVal);
                                        }
                                        NativeMethods.PropVariantClear(ref pv);
                                    }
                                }
                                finally
                                {
                                    Marshal.ReleaseComObject(store);
                                }
                            }

                            AudioDeviceInfo info = new AudioDeviceInfo();
                            info.Id = id ?? "";
                            info.Name = name ?? "";
                            info.IsDefault = string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                            list.Add(info);
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(dev);
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (defaultDev != null) Marshal.ReleaseComObject(defaultDev);
                if (collection != null) Marshal.ReleaseComObject(collection);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }

            return list;
        }

        public void ConfigureMonitoring(bool sysEnabled, string sysDeviceId, bool micEnabled, string micDeviceId)
        {
            sysDeviceId = sysDeviceId ?? "";
            micDeviceId = micDeviceId ?? "";

            bool sysChanged = (_sysEnabled != sysEnabled) || (_sysDevId != sysDeviceId);
            bool micChanged = (_micEnabled != micEnabled) || (_micDevId != micDeviceId);

            _sysEnabled = sysEnabled;
            _sysDevId = sysDeviceId;
            _micEnabled = micEnabled;
            _micDevId = micDeviceId;

            if (sysChanged)
            {
                if (_systemStream != null)
                {
                    _systemStream.Dispose();
                    _systemStream = null;
                }
                if (_sysEnabled)
                {
                    _systemStream = new WasapiCaptureStream(true, _sysDevId);
                    _systemStream.Start();
                }
            }

            if (micChanged)
            {
                if (_micStream != null)
                {
                    _micStream.Dispose();
                    _micStream = null;
                }
                if (_micEnabled)
                {
                    _micStream = new WasapiCaptureStream(false, _micDevId);
                    _micStream.Start();
                }
            }
        }

        public void SetRecordingState(bool active, bool paused)
        {
            if (_systemStream != null) _systemStream.SetRecordingState(active, paused);
            if (_micStream != null) _micStream.SetRecordingState(active, paused);
        }

        public void PopMixedPcmChunk(int stereoFrames, float sysGain, float micGain, short[] destPcm)
        {
            int floatCount = stereoFrames * 2;
            if (_sysTemp.Length < floatCount) _sysTemp = new float[floatCount];
            if (_micTemp.Length < floatCount) _micTemp = new float[floatCount];

            bool useSys = _sysEnabled && _systemStream != null;
            bool useMic = _micEnabled && _micStream != null && !_micMutedLive;

            if (useSys)
            {
                _systemStream.ReadStereoFloats(_sysTemp, stereoFrames);
            }
            if (useMic)
            {
                _micStream.ReadStereoFloats(_micTemp, stereoFrames);
            }

            for (int i = 0; i < floatCount; i++)
            {
                float sample = 0.0f;
                if (useSys) sample += _sysTemp[i] * sysGain;
                if (useMic) sample += _micTemp[i] * micGain;
                // Soft saturation clamp
                if (sample > 1.0f) sample = 1.0f;
                else if (sample < -1.0f) sample = -1.0f;
                destPcm[i] = (short)(sample * 32767.0f);
            }
        }

        public void Dispose()
        {
            if (_systemStream != null)
            {
                _systemStream.Dispose();
                _systemStream = null;
            }
            if (_micStream != null)
            {
                _micStream.Dispose();
                _micStream = null;
            }
        }
    }
}

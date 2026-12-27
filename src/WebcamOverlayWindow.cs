using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LiteRec
{
    public sealed class WebcamDeviceInfo
    {
        public int Index;
        public string Name;
        public override string ToString() { return Name; }
    }

    public sealed class WebcamOverlayWindow : Window
    {
        private readonly int _cameraIndex;
        private readonly Image _image;
        private readonly Border _frameBorder;
        private Thread _captureThread;
        private volatile bool _running;
        private bool _isCircle;
        private bool _isMirrored;
        private int _sizePreset; // 0 = 140, 1 = 200, 2 = 280
        private WriteableBitmap _wb;

        public event Action ClosedByUser;

        public static List<WebcamDeviceInfo> EnumerateWebcams()
        {
            List<WebcamDeviceInfo> result = new List<WebcamDeviceInfo>();
            NativeMethods.IMFAttributes attrs = null;
            IntPtr ppDevices = IntPtr.Zero;
            uint count = 0;

            try
            {
                if (NativeMethods.MFCreateAttributes(out attrs, 1) != 0 || attrs == null) return result;
                Guid gType = NativeMethods.MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE;
                Guid gVid = NativeMethods.MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID;
                attrs.SetGUID(ref gType, ref gVid);

                if (NativeMethods.MFEnumDeviceSources(attrs, out ppDevices, out count) == 0 && ppDevices != IntPtr.Zero)
                {
                    Guid gName = NativeMethods.MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME;
                    for (uint i = 0; i < count; i++)
                    {
                        IntPtr pAct = Marshal.ReadIntPtr(ppDevices, (int)i * IntPtr.Size);
                        NativeMethods.IMFActivate act = (NativeMethods.IMFActivate)Marshal.GetObjectForIUnknown(pAct);
                        try
                        {
                            string name = "Camera " + (i + 1);
                            uint len;
                            if (act.GetAllocatedString(ref gName, out name, out len) != 0 || string.IsNullOrEmpty(name))
                            {
                                name = "Camera " + (i + 1);
                            }
                            WebcamDeviceInfo info = new WebcamDeviceInfo();
                            info.Index = (int)i;
                            info.Name = name;
                            result.Add(info);
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(act);
                        }
                    }
                    Marshal.FreeCoTaskMem(ppDevices);
                }
            }
            catch
            {
            }
            finally
            {
                if (attrs != null) Marshal.ReleaseComObject(attrs);
            }
            return result;
        }

        public WebcamOverlayWindow(int cameraIndex)
        {
            _cameraIndex = cameraIndex;
            _isCircle = true;
            _isMirrored = true;
            _sizePreset = 1; // 200px

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Cursor = Cursors.SizeAll;
            Title = "LiteRec Webcam PiP";

            _image = new Image();
            _image.Stretch = Stretch.UniformToFill;
            _image.RenderTransformOrigin = new Point(0.5, 0.5);
            _image.RenderTransform = new ScaleTransform(-1.0, 1.0);

            _frameBorder = new Border();
            _frameBorder.Background = Theme.Surface;
            _frameBorder.BorderBrush = Theme.Accent;
            _frameBorder.BorderThickness = new Thickness(2.5);
            _frameBorder.Child = _image;

            Content = _frameBorder;
            ApplyLayout();

            // Place bottom-right of primary work area
            Rect work = SystemParameters.WorkArea;
            Left = Math.Max(12, work.Right - Width - 22);
            Top = Math.Max(12, work.Bottom - Height - 22);

            MouseLeftButtonDown += OnDragStart;
            ContextMenu = BuildContextMenu();
            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();

            MenuItem circleItem = new MenuItem { Header = "Toggle Circle / Rounded Card" };
            circleItem.Click += delegate { _isCircle = !_isCircle; ApplyLayout(); };
            menu.Items.Add(circleItem);

            MenuItem mirrorItem = new MenuItem { Header = "Toggle Mirror Horizontal" };
            mirrorItem.Click += delegate
            {
                _isMirrored = !_isMirrored;
                _image.RenderTransform = new ScaleTransform(_isMirrored ? -1.0 : 1.0, 1.0);
            };
            menu.Items.Add(mirrorItem);

            menu.Items.Add(new Separator());

            MenuItem szSmall = new MenuItem { Header = "Size: Small (140 px)" };
            szSmall.Click += delegate { _sizePreset = 0; ApplyLayout(); };
            menu.Items.Add(szSmall);

            MenuItem szMed = new MenuItem { Header = "Size: Medium (200 px)" };
            szMed.Click += delegate { _sizePreset = 1; ApplyLayout(); };
            menu.Items.Add(szMed);

            MenuItem szLarge = new MenuItem { Header = "Size: Large (280 px)" };
            szLarge.Click += delegate { _sizePreset = 2; ApplyLayout(); };
            menu.Items.Add(szLarge);

            menu.Items.Add(new Separator());

            MenuItem hideItem = new MenuItem { Header = "Close Webcam Overlay" };
            hideItem.Click += delegate
            {
                Close();
                Action cb = ClosedByUser;
                if (cb != null) cb();
            };
            menu.Items.Add(hideItem);
            return menu;
        }

        private void ApplyLayout()
        {
            double baseSz = (_sizePreset == 0) ? 140.0 : (_sizePreset == 2 ? 280.0 : 200.0);
            if (_isCircle)
            {
                Width = baseSz;
                Height = baseSz;
                _frameBorder.CornerRadius = new CornerRadius(baseSz / 2.0);
                _image.Clip = new EllipseGeometry(new Point((baseSz - 5.0) / 2.0, (baseSz - 5.0) / 2.0), (baseSz - 5.0) / 2.0, (baseSz - 5.0) / 2.0);
            }
            else
            {
                Width = Math.Round(baseSz * 1.33);
                Height = baseSz;
                _frameBorder.CornerRadius = new CornerRadius(14.0);
                _image.Clip = new RectangleGeometry(new Rect(0, 0, Width - 5.0, Height - 5.0), 12.0, 12.0);
            }
        }

        private void OnDragStart(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _running = true;
            _captureThread = new Thread(WebcamLoop);
            _captureThread.IsBackground = true;
            _captureThread.Name = "LiteRec-WebcamPiP";
            _captureThread.Start();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            StopCapture();
        }

        public void StopCapture()
        {
            _running = false;
            if (_captureThread != null && _captureThread.IsAlive)
            {
                _captureThread.Join(1200);
            }
            _captureThread = null;
        }

        private void WebcamLoop()
        {
            NativeMethods.IMFAttributes enumAttr = null;
            NativeMethods.IMFAttributes srAttr = null;
            NativeMethods.IMFMediaSource source = null;
            NativeMethods.IMFSourceReader reader = null;
            NativeMethods.IMFMediaType rgbType = null;
            IntPtr ppDevices = IntPtr.Zero;

            try
            {
                if (NativeMethods.MFCreateAttributes(out enumAttr, 1) != 0) return;
                Guid gType = NativeMethods.MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE;
                Guid gVid = NativeMethods.MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID;
                enumAttr.SetGUID(ref gType, ref gVid);

                uint count;
                if (NativeMethods.MFEnumDeviceSources(enumAttr, out ppDevices, out count) != 0 || count == 0 || ppDevices == IntPtr.Zero)
                {
                    return;
                }

                int idx = Math.Max(0, Math.Min((int)count - 1, _cameraIndex));
                IntPtr pTarget = Marshal.ReadIntPtr(ppDevices, idx * IntPtr.Size);
                NativeMethods.IMFActivate act = (NativeMethods.IMFActivate)Marshal.GetObjectForIUnknown(pTarget);

                // Release other activate pointers
                for (int i = 0; i < (int)count; i++)
                {
                    if (i != idx)
                    {
                        IntPtr pOther = Marshal.ReadIntPtr(ppDevices, i * IntPtr.Size);
                        if (pOther != IntPtr.Zero) Marshal.Release(pOther);
                    }
                }
                Marshal.FreeCoTaskMem(ppDevices);
                ppDevices = IntPtr.Zero;

                Guid iidSource = NativeMethods.IID_IMFMediaSource;
                object srcObj;
                int hrAct = act.ActivateObject(ref iidSource, out srcObj);
                Marshal.ReleaseComObject(act);
                if (hrAct != 0 || srcObj == null) return;
                source = (NativeMethods.IMFMediaSource)srcObj;

                NativeMethods.MFCreateAttributes(out srAttr, 1);
                Guid gVp = NativeMethods.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
                srAttr.SetUINT32(ref gVp, 1);
                if (NativeMethods.MFCreateSourceReaderFromMediaSource(source, srAttr, out reader) != 0 || reader == null) return;

                NativeMethods.MFCreateMediaType(out rgbType);
                Guid gMaj = NativeMethods.MF_MT_MAJOR_TYPE;
                Guid gSub = NativeMethods.MF_MT_SUBTYPE;
                Guid mtV = NativeMethods.MFMediaType_Video;
                Guid subRgb = NativeMethods.MFVideoFormat_RGB32;
                rgbType.SetGUID(ref gMaj, ref mtV);
                rgbType.SetGUID(ref gSub, ref subRgb);
                if (reader.SetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, rgbType) != 0) return;

                int camW = 640;
                int camH = 480;
                int stride = camW * 4;
                NativeMethods.IMFMediaType curType;
                if (reader.GetCurrentMediaType(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out curType) == 0 && curType != null)
                {
                    Guid gFs = NativeMethods.MF_MT_FRAME_SIZE;
                    ulong packed;
                    if (curType.GetUINT64(ref gFs, out packed) == 0)
                    {
                        uint uw, uh;
                        NativeMethods.Unpack2UInt32(packed, out uw, out uh);
                        camW = (int)uw;
                        camH = (int)uh;
                    }
                    Guid gStr = NativeMethods.MF_MT_DEFAULT_STRIDE;
                    uint uStr;
                    if (curType.GetUINT32(ref gStr, out uStr) == 0)
                    {
                        stride = (int)uStr;
                    }
                    else
                    {
                        stride = camW * 4;
                    }
                    Marshal.ReleaseComObject(curType);
                }

                byte[] frameBytes = new byte[camW * camH * 4];
                int outStride = camW * 4;

                while (_running)
                {
                    uint actIdx, flags;
                    long ts;
                    NativeMethods.IMFSample sample;
                    int hr = reader.ReadSample(NativeMethods.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out actIdx, out flags, out ts, out sample);
                    if (hr != 0)
                    {
                        Thread.Sleep(25);
                        continue;
                    }
                    if (sample == null)
                    {
                        Thread.Sleep(10);
                        continue;
                    }

                    try
                    {
                        NativeMethods.IMFMediaBuffer buf;
                        if (sample.ConvertToContiguousBuffer(out buf) == 0 && buf != null)
                        {
                            try
                            {
                                IntPtr ptr;
                                uint maxL, curL;
                                if (buf.Lock(out ptr, out maxL, out curL) == 0)
                                {
                                    int absStr = Math.Abs(stride);
                                    if (stride > 0 && absStr == outStride && curL >= (uint)frameBytes.Length)
                                    {
                                        Marshal.Copy(ptr, frameBytes, 0, frameBytes.Length);
                                    }
                                    else
                                    {
                                        for (int y = 0; y < camH; y++)
                                        {
                                            int sr = (stride < 0) ? (camH - 1 - y) : y;
                                            if ((uint)((sr + 1) * absStr) <= curL)
                                            {
                                                Marshal.Copy(IntPtr.Add(ptr, sr * absStr), frameBytes, y * outStride, outStride);
                                            }
                                        }
                                    }
                                    buf.Unlock();

                                    byte[] copyForUi = new byte[frameBytes.Length];
                                    Buffer.BlockCopy(frameBytes, 0, copyForUi, 0, frameBytes.Length);
                                    int wCap = camW;
                                    int hCap = camH;
                                    int sCap = outStride;

                                    Dispatcher.BeginInvoke((Action)delegate
                                    {
                                        if (!_running) return;
                                        if (_wb == null || _wb.PixelWidth != wCap || _wb.PixelHeight != hCap)
                                        {
                                            _wb = new WriteableBitmap(wCap, hCap, 96, 96, PixelFormats.Bgr32, null);
                                            _image.Source = _wb;
                                        }
                                        _wb.WritePixels(new Int32Rect(0, 0, wCap, hCap), copyForUi, sCap, 0);
                                    });
                                }
                            }
                            finally
                            {
                                Marshal.ReleaseComObject(buf);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(sample);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (ppDevices != IntPtr.Zero) Marshal.FreeCoTaskMem(ppDevices);
                if (rgbType != null) Marshal.ReleaseComObject(rgbType);
                if (reader != null) Marshal.ReleaseComObject(reader);
                if (source != null)
                {
                    try { source.Shutdown(); } catch { }
                    Marshal.ReleaseComObject(source);
                }
                if (srAttr != null) Marshal.ReleaseComObject(srAttr);
                if (enumAttr != null) Marshal.ReleaseComObject(enumAttr);
            }
        }
    }
}

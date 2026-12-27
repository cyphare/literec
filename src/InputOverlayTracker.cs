using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteRec
{
    public sealed class InputOverlayTracker : IDisposable
    {
        private struct ClickRipple
        {
            public int ScreenX;
            public int ScreenY;
            public bool IsRightClick;
            public long StartTicks;
        }

        private readonly object _lockObj;
        private readonly List<ClickRipple> _ripples;
        private string _lastKeyText;
        private long _lastKeyTicks;
        private IntPtr _mouseHook;
        private IntPtr _kbdHook;
        private NativeMethods.LowLevelHookProc _mouseProc;
        private NativeMethods.LowLevelHookProc _kbdProc;
        private bool _hooksInstalled;

        public InputOverlayTracker()
        {
            _lockObj = new object();
            _ripples = new List<ClickRipple>();
            _lastKeyText = "";
            _lastKeyTicks = 0;
            _mouseProc = MouseHookCallback;
            _kbdProc = KeyboardHookCallback;
        }

        public void StartHooks()
        {
            if (_hooksInstalled) return;
            IntPtr hMod = NativeMethods.GetModuleHandle(null);
            _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, hMod, 0);
            _kbdHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _kbdProc, hMod, 0);
            _hooksInstalled = true;
        }

        public void StopHooks()
        {
            if (!_hooksInstalled) return;
            if (_mouseHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
            if (_kbdHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_kbdHook);
                _kbdHook = IntPtr.Zero;
            }
            _hooksInstalled = false;
            lock (_lockObj)
            {
                _ripples.Clear();
                _lastKeyText = "";
            }
        }

        public void InjectSyntheticRipple(int screenX, int screenY, bool isRightClick)
        {
            lock (_lockObj)
            {
                ClickRipple r = new ClickRipple();
                r.ScreenX = screenX;
                r.ScreenY = screenY;
                r.IsRightClick = isRightClick;
                r.StartTicks = Stopwatch.GetTimestamp();
                _ripples.Add(r);
            }
        }

        public void InjectSyntheticKeystroke(string label)
        {
            lock (_lockObj)
            {
                _lastKeyText = label ?? "";
                _lastKeyTicks = Stopwatch.GetTimestamp();
            }
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == NativeMethods.WM_LBUTTONDOWN || msg == NativeMethods.WM_RBUTTONDOWN)
                {
                    NativeMethods.MSLLHOOKSTRUCT info = (NativeMethods.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.MSLLHOOKSTRUCT));
                    ClickRipple r = new ClickRipple();
                    r.ScreenX = info.pt.X;
                    r.ScreenY = info.pt.Y;
                    r.IsRightClick = (msg == NativeMethods.WM_RBUTTONDOWN);
                    r.StartTicks = Stopwatch.GetTimestamp();
                    lock (_lockObj)
                    {
                        _ripples.Add(r);
                        if (_ripples.Count > 16) _ripples.RemoveAt(0);
                    }
                }
            }
            return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN)
                {
                    NativeMethods.KBDLLHOOKSTRUCT info = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));
                    Keys key = (Keys)info.vkCode;
                    string label = FormatKeyCombo(key);
                    if (!string.IsNullOrEmpty(label))
                    {
                        lock (_lockObj)
                        {
                            _lastKeyText = label;
                            _lastKeyTicks = Stopwatch.GetTimestamp();
                        }
                    }
                }
            }
            return NativeMethods.CallNextHookEx(_kbdHook, nCode, wParam, lParam);
        }

        private static bool IsKeyDown(int vk)
        {
            return (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private static string FormatKeyCombo(Keys key)
        {
            // Ignore standalone modifier keys
            if (key == Keys.LControlKey || key == Keys.RControlKey || key == Keys.ControlKey ||
                key == Keys.LShiftKey || key == Keys.RShiftKey || key == Keys.ShiftKey ||
                key == Keys.LMenu || key == Keys.RMenu || key == Keys.Menu ||
                key == Keys.LWin || key == Keys.RWin)
            {
                return "";
            }

            bool ctrl = IsKeyDown(0x11);
            bool shift = IsKeyDown(0x10);
            bool alt = IsKeyDown(0x12);
            bool win = IsKeyDown(0x5B) || IsKeyDown(0x5C);

            string keyName = FriendlyKeyName(key);
            if (string.IsNullOrEmpty(keyName)) return "";

            List<string> parts = new List<string>();
            if (ctrl) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            if (win) parts.Add("Win");
            parts.Add(keyName);
            return string.Join(" + ", parts.ToArray());
        }

        private static string FriendlyKeyName(Keys key)
        {
            if (key >= Keys.A && key <= Keys.Z) return key.ToString();
            if (key >= Keys.D0 && key <= Keys.D9) return ((char)('0' + (key - Keys.D0))).ToString();
            if (key >= Keys.F1 && key <= Keys.F12) return key.ToString();
            if (key == Keys.Return) return "Enter";
            if (key == Keys.Escape) return "Esc";
            if (key == Keys.Space) return "Space";
            if (key == Keys.Tab) return "Tab";
            if (key == Keys.Back) return "Backspace";
            if (key == Keys.Delete) return "Del";
            if (key == Keys.Up) return "Up";
            if (key == Keys.Down) return "Down";
            if (key == Keys.Left) return "Left";
            if (key == Keys.Right) return "Right";
            if (key == Keys.Home) return "Home";
            if (key == Keys.End) return "End";
            if (key == Keys.PageUp) return "PgUp";
            if (key == Keys.PageDown) return "PgDn";
            if (key == Keys.PrintScreen) return "PrtSc";
            return "";
        }

        public void RenderOverlaysOntoFrame(Graphics g, IntPtr memDC, Rectangle captureBounds, bool drawCursor, bool drawHalo, bool drawRipples, bool drawKeystrokes)
        {
            long now = Stopwatch.GetTimestamp();
            double freq = (double)Stopwatch.Frequency;

            // 1. Cursor info lookup (used for halo + cursor drawing)
            bool hasCursor = false;
            NativeMethods.CURSORINFO pci = new NativeMethods.CURSORINFO();
            pci.cbSize = Marshal.SizeOf(typeof(NativeMethods.CURSORINFO));
            if ((drawCursor || drawHalo) && NativeMethods.GetCursorInfo(ref pci))
            {
                if ((pci.flags & NativeMethods.CURSOR_SHOWING) != 0 && pci.hCursor != IntPtr.Zero)
                {
                    hasCursor = true;
                }
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 2. Cursor Halo Spotlight
            if (drawHalo && hasCursor)
            {
                int cx = pci.ptScreenPos.X - captureBounds.X;
                int cy = pci.ptScreenPos.Y - captureBounds.Y;
                if (cx >= -40 && cy >= -40 && cx <= captureBounds.Width + 40 && cy <= captureBounds.Height + 40)
                {
                    using (SolidBrush haloFill = new SolidBrush(Color.FromArgb(72, 250, 204, 21)))
                    using (Pen haloRing = new Pen(Color.FromArgb(145, 245, 158, 11), 2.0f))
                    {
                        g.FillEllipse(haloFill, cx - 22, cy - 22, 44, 44);
                        g.DrawEllipse(haloRing, cx - 22, cy - 22, 44, 44);
                    }
                }
            }

            // 3. Click Ripples
            if (drawRipples)
            {
                List<ClickRipple> active = null;
                lock (_lockObj)
                {
                    for (int i = _ripples.Count - 1; i >= 0; i--)
                    {
                        double ageSec = (now - _ripples[i].StartTicks) / freq;
                        if (ageSec > 0.45)
                        {
                            _ripples.RemoveAt(i);
                        }
                    }
                    if (_ripples.Count > 0)
                    {
                        active = new List<ClickRipple>(_ripples);
                    }
                }

                if (active != null)
                {
                    for (int i = 0; i < active.Count; i++)
                    {
                        ClickRipple r = active[i];
                        double t = (now - r.StartTicks) / (freq * 0.45);
                        if (t < 0.0) t = 0.0;
                        if (t > 1.0) continue;
                        double easeOut = 1.0 - Math.Pow(1.0 - t, 3.0);
                        float radius = (float)(10.0 + easeOut * 34.0);
                        int alpha = (int)((1.0 - t) * 220.0);
                        if (alpha < 4) continue;

                        int rx = r.ScreenX - captureBounds.X;
                        int ry = r.ScreenY - captureBounds.Y;
                        Color baseColor = r.IsRightClick ? Color.FromArgb(alpha, 59, 130, 246) : Color.FromArgb(alpha, 239, 68, 68);
                        using (Pen p = new Pen(baseColor, 3.0f))
                        using (SolidBrush fill = new SolidBrush(Color.FromArgb(alpha / 5, baseColor.R, baseColor.G, baseColor.B)))
                        {
                            g.FillEllipse(fill, rx - radius, ry - radius, radius * 2.0f, radius * 2.0f);
                            g.DrawEllipse(p, rx - radius, ry - radius, radius * 2.0f, radius * 2.0f);
                        }
                    }
                }
            }

            // 4. Keystroke OSD Pill
            if (drawKeystrokes)
            {
                string kText = "";
                double kAge = 999.0;
                lock (_lockObj)
                {
                    if (!string.IsNullOrEmpty(_lastKeyText))
                    {
                        kText = _lastKeyText;
                        kAge = (now - _lastKeyTicks) / freq;
                        if (kAge > 1.6)
                        {
                            _lastKeyText = "";
                            kText = "";
                        }
                    }
                }

                if (!string.IsNullOrEmpty(kText))
                {
                    double opacity = 1.0;
                    if (kAge > 1.2) opacity = Math.Max(0.0, 1.0 - ((kAge - 1.2) / 0.4));
                    int bgAlpha = (int)(225 * opacity);
                    int txtAlpha = (int)(250 * opacity);
                    int bdrAlpha = (int)(160 * opacity);
                    if (txtAlpha > 8)
                    {
                        using (Font font = new Font("Segoe UI", 13.0f, FontStyle.Bold, GraphicsUnit.Point))
                        {
                            SizeF sz = g.MeasureString(kText, font);
                            int padX = 14;
                            int padY = 8;
                            int boxW = (int)Math.Ceiling(sz.Width) + padX * 2;
                            int boxH = (int)Math.Ceiling(sz.Height) + padY * 2;
                            int x = 18;
                            int y = Math.Max(12, captureBounds.Height - boxH - 18);

                            using (GraphicsPath pill = CreateRoundedRect(x, y, boxW, boxH, 10))
                            using (SolidBrush bg = new SolidBrush(Color.FromArgb(bgAlpha, 11, 15, 23)))
                            using (Pen bdr = new Pen(Color.FromArgb(bdrAlpha, 59, 130, 246), 1.5f))
                            using (SolidBrush txt = new SolidBrush(Color.FromArgb(txtAlpha, 248, 250, 252)))
                            {
                                g.FillPath(bg, pill);
                                g.DrawPath(bdr, pill);
                                g.DrawString(kText, font, txt, x + padX, y + padY);
                            }
                        }
                    }
                }
            }

            // 5. Real Windows Cursor Icon (drawn via GDI onto memDC - MUST free hbmMask, hbmColor, hIconCopy!)
            if (drawCursor && hasCursor)
            {
                IntPtr hIcon = NativeMethods.CopyIcon(pci.hCursor);
                if (hIcon != IntPtr.Zero)
                {
                    try
                    {
                        NativeMethods.ICONINFO iconInfo;
                        if (NativeMethods.GetIconInfo(hIcon, out iconInfo))
                        {
                            try
                            {
                                int drawX = pci.ptScreenPos.X - iconInfo.xHotspot - captureBounds.X;
                                int drawY = pci.ptScreenPos.Y - iconInfo.yHotspot - captureBounds.Y;
                                if (drawX >= -64 && drawY >= -64 && drawX <= captureBounds.Width + 64 && drawY <= captureBounds.Height + 64)
                                {
                                    // Flush GDI+ before raw GDI DrawIconEx on same DC
                                    g.Flush();
                                    NativeMethods.DrawIconEx(memDC, drawX, drawY, hIcon, 0, 0, 0, IntPtr.Zero, NativeMethods.DI_NORMAL);
                                }
                            }
                            finally
                            {
                                if (iconInfo.hbmMask != IntPtr.Zero) NativeMethods.DeleteObject(iconInfo.hbmMask);
                                if (iconInfo.hbmColor != IntPtr.Zero) NativeMethods.DeleteObject(iconInfo.hbmColor);
                            }
                        }
                    }
                    finally
                    {
                        NativeMethods.DestroyIcon(hIcon);
                    }
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(int x, int y, int width, int height, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + width - d, y, d, d, 270, 90);
            path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
            path.AddArc(x, y + height - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public void Dispose()
        {
            StopHooks();
        }
    }
}

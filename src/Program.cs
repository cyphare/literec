using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace LiteRec
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            NativeMethods.SetProcessDPIAware();
            int mfHr = NativeMethods.MFStartup(NativeMethods.MF_VERSION, 0);

            try
            {
                if (args != null && args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Console.IsOutputRedirected)
                    {
                        NativeMethods.AttachConsole(-1);
                    }
                    return RunSelfTest(mfHr);
                }

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Theme.ApplyDarkTheme(app);

                app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    MessageBox.Show("LiteRec encountered an error:\n" + e.Exception.Message, "LiteRec", MessageBoxButton.OK, MessageBoxImage.Error);
                    e.Handled = true;
                };

                MainWindow win = new MainWindow();
                app.MainWindow = win;
                win.Show();
                return app.Run();
            }
            finally
            {
                NativeMethods.MFShutdown();
            }
        }

        private static int RunSelfTest(int mfHr)
        {
            int failures = 0;
            string tmpDir = Path.Combine(Path.GetTempPath(), "LiteRec_SelfTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);

            try
            {
                Console.WriteLine("LiteRec Automated Engine Self-Test (MFStartup=0x" + mfHr.ToString("X") + ")");

                // 1. Device Enumeration
                Forms.Screen[] screens = Forms.Screen.AllScreens;
                List<AudioDeviceInfo> renderDevs = AudioEngine.EnumerateDevices(false);
                List<AudioDeviceInfo> micDevs = AudioEngine.EnumerateDevices(true);
                List<WebcamDeviceInfo> cams = WebcamOverlayWindow.EnumerateWebcams();
                if (screens.Length >= 1 && renderDevs.Count >= 1 && micDevs.Count >= 1 && cams.Count >= 1)
                {
                    Console.WriteLine(string.Format("[PASS] Devices: Monitors={0} ({1}x{2}), Loopback={3}, Mic={4}, Webcams={5} ({6})",
                        screens.Length, screens[0].Bounds.Width, screens[0].Bounds.Height, renderDevs.Count, micDevs.Count, cams.Count, cams[0].Name));
                }
                else
                {
                    Console.WriteLine(string.Format("[FAIL] Devices: Monitors={0}, Loopback={1}, Mic={2}, Webcams={3}",
                        screens.Length, renderDevs.Count, micDevs.Count, cams.Count));
                    failures++;
                }

                // 2. Full-Screen MP4 Recording (2.2s @ 30fps H.264 + AAC + cursor/ripple/keystroke)
                string fullMp4 = Path.Combine(tmpDir, "fullscreen.mp4");
                using (AudioEngine audio = new AudioEngine())
                using (InputOverlayTracker tracker = new InputOverlayTracker())
                using (RecordingEngine rec = new RecordingEngine(audio, tracker))
                {
                    audio.ConfigureMonitoring(true, "", true, "");
                    Thread.Sleep(150);

                    Rectangle primary = screens[0].Bounds;
                    RecordingConfig cfg = new RecordingConfig();
                    cfg.TargetMode = CaptureTargetMode.FullScreen;
                    cfg.CaptureBounds = primary;
                    cfg.OutputPath = fullMp4;
                    cfg.OutputFormat = "MP4";
                    cfg.Fps = 30;
                    cfg.VideoBitrate = 6000000;
                    cfg.CaptureSystemAudio = true;
                    cfg.CaptureMicrophone = true;
                    cfg.ShowCursor = true;
                    cfg.ShowCursorHalo = true;
                    cfg.ShowClickRipples = true;
                    cfg.ShowKeystrokes = true;

                    rec.Start(cfg);
                    Thread.Sleep(400);
                    tracker.InjectSyntheticRipple(primary.X + 240, primary.Y + 200, false);
                    tracker.InjectSyntheticKeystroke("Ctrl + Shift + R");
                    Thread.Sleep(1850);
                    rec.Stop();

                    long sz = File.Exists(fullMp4) ? new FileInfo(fullMp4).Length : 0;
                    int frames, rw, rh;
                    double stdDev, dur;
                    MediaTools.InspectDecodedFrames(fullMp4, out frames, out rw, out rh, out stdDev, out dur);
                    MediaInfo probe = MediaTools.ProbeMedia(fullMp4, false);

                    bool ok = (sz > 15000 && rw == (primary.Width & ~1) && rh == (primary.Height & ~1) && frames >= 35 && stdDev > 0.5 && dur >= 1.8 && dur <= 3.0 && probe.HasAudio);
                    Console.WriteLine(string.Format("[{0}] MP4 FullScreen Recording: Size={1}B, Res={2}x{3}, Frames={4}, StdDev={5:0.0}, Dur={6:0.00}s, HasAudio={7}, Err={8}",
                        ok ? "PASS" : "FAIL", sz, rw, rh, frames, stdDev, dur, probe.HasAudio, rec.LastError ?? "none"));
                    if (!ok) failures++;
                }

                // 3. Pause / Resume Continuity (1.0s active -> 1.0s paused -> 1.0s active => ~2.0s duration)
                string pauseMp4 = Path.Combine(tmpDir, "pause_resume.mp4");
                using (AudioEngine audio = new AudioEngine())
                using (InputOverlayTracker tracker = new InputOverlayTracker())
                using (RecordingEngine rec = new RecordingEngine(audio, tracker))
                {
                    audio.ConfigureMonitoring(true, "", false, "");
                    Thread.Sleep(100);

                    RecordingConfig cfg = new RecordingConfig();
                    cfg.CaptureBounds = new Rectangle(0, 0, 640, 360);
                    cfg.OutputPath = pauseMp4;
                    cfg.OutputFormat = "MP4";
                    cfg.Fps = 30;
                    cfg.VideoBitrate = 3000000;
                    cfg.CaptureSystemAudio = true;

                    rec.Start(cfg);
                    Thread.Sleep(1000);
                    rec.Pause();
                    Thread.Sleep(1000);
                    rec.Resume();
                    Thread.Sleep(1000);
                    rec.Stop();

                    MediaInfo mi = MediaTools.ProbeMedia(pauseMp4, false);
                    bool ok = (File.Exists(pauseMp4) && mi.DurationSeconds >= 1.6 && mi.DurationSeconds <= 2.55);
                    Console.WriteLine(string.Format("[{0}] Pause/Resume Continuity: ProbedDur={1:0.00}s (expected ~2.0s with 1.0s pause removed)",
                        ok ? "PASS" : "FAIL", mi.DurationSeconds));
                    if (!ok) failures++;
                }

                // 4. MP4 Trimmer (0.4s to 1.5s => ~1.1s)
                string trimmedMp4 = Path.Combine(tmpDir, "trimmed.mp4");
                bool trimRes = MediaTools.TrimMp4(fullMp4, trimmedMp4, 0.4, 1.5, null);
                int tFrames, tw, th;
                double tStd, tDur;
                MediaTools.InspectDecodedFrames(trimmedMp4, out tFrames, out tw, out th, out tStd, out tDur);
                bool trimOk = (trimRes && File.Exists(trimmedMp4) && tFrames >= 15 && tDur >= 0.75 && tDur <= 1.45);
                Console.WriteLine(string.Format("[{0}] MP4 Trimmer: Res={1}x{2}, Frames={3}, Dur={4:0.00}s",
                    trimOk ? "PASS" : "FAIL", tw, th, tFrames, tDur));
                if (!trimOk) failures++;

                // 5. MP4-to-GIF & Direct GIF Verification (GIF89a + NETSCAPE2.0 + >= 8 GCE frame blocks)
                string fromMp4Gif = Path.Combine(tmpDir, "from_mp4.gif");
                bool gifConv = MediaTools.ConvertMp4ToGif(fullMp4, fromMp4Gif, 0.1, 1.4, 12, 480, null);
                string directGif = Path.Combine(tmpDir, "direct.gif");
                using (InputOverlayTracker tracker = new InputOverlayTracker())
                using (RecordingEngine rec = new RecordingEngine(null, tracker))
                {
                    RecordingConfig gcfg = new RecordingConfig();
                    gcfg.CaptureBounds = new Rectangle(0, 0, 480, 270);
                    gcfg.OutputPath = directGif;
                    gcfg.OutputFormat = "GIF";
                    gcfg.Fps = 12;
                    gcfg.GifMaxWidth = 480;
                    rec.Start(gcfg);
                    Thread.Sleep(1100);
                    rec.Stop();
                }

                int convGce, directGce;
                bool convValid = VerifyGifStructure(fromMp4Gif, out convGce);
                bool directValid = VerifyGifStructure(directGif, out directGce);
                bool gifOk = (gifConv && convValid && convGce >= 8 && directValid && directGce >= 8);
                Console.WriteLine(string.Format("[{0}] MP4-to-GIF & Direct GIF: MP4->GIF(valid={1}, frames={2}), DirectGIF(valid={3}, frames={4})",
                    gifOk ? "PASS" : "FAIL", convValid, convGce, directValid, directGce));
                if (!gifOk) failures++;

                // 6. Screenshot Capture
                string shotPng = Path.Combine(tmpDir, "shot.png");
                BitmapSource shot = RecordingEngine.CaptureScreenshot(new Rectangle(0, 0, 640, 360), shotPng, false);
                MediaInfo shotInfo = MediaTools.ProbeMedia(shotPng, false);
                bool shotOk = (shot != null && File.Exists(shotPng) && shotInfo.Width == 640 && shotInfo.Height == 360);
                Console.WriteLine(string.Format("[{0}] Screenshot: Path={1}, Res={2}x{3}",
                    shotOk ? "PASS" : "FAIL", Path.GetFileName(shotPng), shotInfo.Width, shotInfo.Height));
                if (!shotOk) failures++;

                Console.WriteLine(failures == 0 ? "ALL SELFTESTS PASSED" : ("SELFTEST FAILURES: " + failures));
                Console.Out.Flush();
                return failures == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] Unhandled exception in selftest: " + ex.ToString());
                Console.Out.Flush();
                return 1;
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static bool VerifyGifStructure(string path, out int gceCount)
        {
            gceCount = 0;
            if (!File.Exists(path)) return false;
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 40) return false;
            string hdr = Encoding.ASCII.GetString(data, 0, 6);
            if (hdr != "GIF89a") return false;

            byte[] needle = Encoding.ASCII.GetBytes("NETSCAPE2.0");
            bool hasLoop = false;
            for (int i = 0; i <= data.Length - needle.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (data[i + j] != needle[j]) { match = false; break; }
                }
                if (match) { hasLoop = true; break; }
            }

            for (int i = 0; i < data.Length - 3; i++)
            {
                if (data[i] == 0x21 && data[i + 1] == 0xF9 && data[i + 2] == 0x04)
                {
                    gceCount++;
                }
            }
            return hasLoop && data[data.Length - 1] == 0x3B;
        }
    }
}

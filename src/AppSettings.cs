using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace LiteRec
{
    public sealed class AppSettings
    {
        public string OutputDirectory;
        public string OutputFormat; // "MP4" or "GIF"
        public int Fps;
        public string QualityPreset; // "Light", "Balanced", "High", "Ultra"
        public bool CaptureSystemAudio;
        public bool CaptureMicrophone;
        public string SystemAudioDeviceId;
        public string MicrophoneDeviceId;
        public double SystemAudioGain;
        public double MicrophoneGain;
        public bool ShowCursor;
        public bool ShowCursorHalo;
        public bool ShowClickRipples;
        public bool ShowKeystrokes;
        public bool ShowWebcam;
        public bool ShowRegionFrame;
        public int CountdownSeconds;
        public bool HideMainWindowOnRecord;
        public int AutoStopMinutes;
        public int GifMaxWidth;

        public AppSettings()
        {
            string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(videos))
            {
                videos = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            OutputDirectory = Path.Combine(videos, "LiteRec");
            OutputFormat = "MP4";
            Fps = 30;
            QualityPreset = "Balanced";
            CaptureSystemAudio = true;
            CaptureMicrophone = false;
            SystemAudioDeviceId = "";
            MicrophoneDeviceId = "";
            SystemAudioGain = 1.0;
            MicrophoneGain = 1.0;
            ShowCursor = true;
            ShowCursorHalo = false;
            ShowClickRipples = true;
            ShowKeystrokes = false;
            ShowWebcam = false;
            ShowRegionFrame = true;
            CountdownSeconds = 3;
            HideMainWindowOnRecord = true;
            AutoStopMinutes = 0;
            GifMaxWidth = 640;
        }

        public uint GetVideoBitrate()
        {
            if (QualityPreset == "Light") return 3000000;
            if (QualityPreset == "High") return 12000000;
            if (QualityPreset == "Ultra") return 20000000;
            return 6000000; // Balanced
        }

        public static string GetSettingsFilePath()
        {
            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string portable = Path.Combine(exeDir, "literec.ini");
                string testProbe = Path.Combine(exeDir, ".literec_write_test");
                if (File.Exists(portable))
                {
                    return portable;
                }
                File.WriteAllText(testProbe, "ok");
                File.Delete(testProbe);
                return portable;
            }
            catch
            {
                string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiteRec");
                Directory.CreateDirectory(appData);
                return Path.Combine(appData, "literec.ini");
            }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            string path = GetSettingsFilePath();
            if (!File.Exists(path))
            {
                EnsureOutputDir(s.OutputDirectory);
                return s;
            }

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    map[key] = val;
                }

                string v;
                if (map.TryGetValue("OutputDirectory", out v) && !string.IsNullOrEmpty(v)) s.OutputDirectory = v;
                if (map.TryGetValue("OutputFormat", out v) && (v == "MP4" || v == "GIF")) s.OutputFormat = v;
                int iv;
                if (map.TryGetValue("Fps", out v) && int.TryParse(v, out iv) && (iv == 15 || iv == 24 || iv == 30 || iv == 60)) s.Fps = iv;
                if (map.TryGetValue("QualityPreset", out v) && (v == "Light" || v == "Balanced" || v == "High" || v == "Ultra")) s.QualityPreset = v;
                bool bv;
                if (map.TryGetValue("CaptureSystemAudio", out v) && bool.TryParse(v, out bv)) s.CaptureSystemAudio = bv;
                if (map.TryGetValue("CaptureMicrophone", out v) && bool.TryParse(v, out bv)) s.CaptureMicrophone = bv;
                if (map.TryGetValue("SystemAudioDeviceId", out v)) s.SystemAudioDeviceId = v;
                if (map.TryGetValue("MicrophoneDeviceId", out v)) s.MicrophoneDeviceId = v;
                double dv;
                if (map.TryGetValue("SystemAudioGain", out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out dv))
                    s.SystemAudioGain = Math.Max(0.0, Math.Min(2.0, dv));
                if (map.TryGetValue("MicrophoneGain", out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out dv))
                    s.MicrophoneGain = Math.Max(0.0, Math.Min(2.0, dv));
                if (map.TryGetValue("ShowCursor", out v) && bool.TryParse(v, out bv)) s.ShowCursor = bv;
                if (map.TryGetValue("ShowCursorHalo", out v) && bool.TryParse(v, out bv)) s.ShowCursorHalo = bv;
                if (map.TryGetValue("ShowClickRipples", out v) && bool.TryParse(v, out bv)) s.ShowClickRipples = bv;
                if (map.TryGetValue("ShowKeystrokes", out v) && bool.TryParse(v, out bv)) s.ShowKeystrokes = bv;
                if (map.TryGetValue("ShowWebcam", out v) && bool.TryParse(v, out bv)) s.ShowWebcam = bv;
                if (map.TryGetValue("ShowRegionFrame", out v) && bool.TryParse(v, out bv)) s.ShowRegionFrame = bv;
                if (map.TryGetValue("CountdownSeconds", out v) && int.TryParse(v, out iv) && (iv == 0 || iv == 3 || iv == 5)) s.CountdownSeconds = iv;
                if (map.TryGetValue("HideMainWindowOnRecord", out v) && bool.TryParse(v, out bv)) s.HideMainWindowOnRecord = bv;
                if (map.TryGetValue("AutoStopMinutes", out v) && int.TryParse(v, out iv) && iv >= 0 && iv <= 240) s.AutoStopMinutes = iv;
                if (map.TryGetValue("GifMaxWidth", out v) && int.TryParse(v, out iv) && iv >= 320 && iv <= 1920) s.GifMaxWidth = iv;
            }
            catch
            {
                // Ignore malformed settings and fall back to defaults
            }

            EnsureOutputDir(s.OutputDirectory);
            return s;
        }

        public void Save()
        {
            try
            {
                EnsureOutputDir(OutputDirectory);
                string path = GetSettingsFilePath();
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# LiteRec Portable Configuration");
                sb.AppendLine("OutputDirectory=" + OutputDirectory);
                sb.AppendLine("OutputFormat=" + OutputFormat);
                sb.AppendLine("Fps=" + Fps.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("QualityPreset=" + QualityPreset);
                sb.AppendLine("CaptureSystemAudio=" + CaptureSystemAudio.ToString());
                sb.AppendLine("CaptureMicrophone=" + CaptureMicrophone.ToString());
                sb.AppendLine("SystemAudioDeviceId=" + (SystemAudioDeviceId ?? ""));
                sb.AppendLine("MicrophoneDeviceId=" + (MicrophoneDeviceId ?? ""));
                sb.AppendLine("SystemAudioGain=" + SystemAudioGain.ToString("0.00", CultureInfo.InvariantCulture));
                sb.AppendLine("MicrophoneGain=" + MicrophoneGain.ToString("0.00", CultureInfo.InvariantCulture));
                sb.AppendLine("ShowCursor=" + ShowCursor.ToString());
                sb.AppendLine("ShowCursorHalo=" + ShowCursorHalo.ToString());
                sb.AppendLine("ShowClickRipples=" + ShowClickRipples.ToString());
                sb.AppendLine("ShowKeystrokes=" + ShowKeystrokes.ToString());
                sb.AppendLine("ShowWebcam=" + ShowWebcam.ToString());
                sb.AppendLine("ShowRegionFrame=" + ShowRegionFrame.ToString());
                sb.AppendLine("CountdownSeconds=" + CountdownSeconds.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("HideMainWindowOnRecord=" + HideMainWindowOnRecord.ToString());
                sb.AppendLine("AutoStopMinutes=" + AutoStopMinutes.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("GifMaxWidth=" + GifMaxWidth.ToString(CultureInfo.InvariantCulture));
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Best-effort persistence
            }
        }

        public static void EnsureOutputDir(string dir)
        {
            try
            {
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
            }
            catch
            {
            }
        }
    }
}

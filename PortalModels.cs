using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PortalDeck
{
    public class PortalConfig
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string FolderPath { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string AccentHex { get; set; } = "#0D9488";
        public double Left { get; set; } = 80;
        public double Top { get; set; } = 80;
        public bool IsExpanded { get; set; } = true;
        public bool AutoHideOriginal { get; set; } = true;
        public bool IsGameLauncher { get; set; } = false;
        public bool FetchSteamCovers { get; set; } = true;
        public string LauncherBgMode { get; set; } = "steam"; // "dark", "steam", "custom"
        public string CustomBgPath { get; set; } = string.Empty;
    }

    public class AppConfig
    {
        public string Language { get; set; } = "ru";
        public List<PortalConfig> Portals { get; set; } = new();

        private static string ConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PortalDeck", "config.json");

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    return JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
                }
            }
            catch { }
            return new AppConfig();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
                File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }

    public class PortalFileItem
    {
        public string FullPath { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public ImageSource? Icon { get; set; }
    }

    public static class FolderHelper
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbSizeFileInfo, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;

        public static void SetFolderHidden(string folderPath, bool hide)
        {
            try
            {
                if (!Directory.Exists(folderPath)) return;
                var attr = File.GetAttributes(folderPath);
                if (hide)
                    File.SetAttributes(folderPath, attr | FileAttributes.Hidden);
                else
                    File.SetAttributes(folderPath, attr & ~FileAttributes.Hidden);
            }
            catch { }
        }

        public static ImageSource? GetSystemIcon(string path)
        {
            try
            {
                var shinfo = new SHFILEINFO();
                IntPtr hImg = SHGetFileInfo(path, 0, ref shinfo, (uint)Marshal.SizeOf(shinfo), SHGFI_ICON | SHGFI_LARGEICON);
                if (hImg != IntPtr.Zero && shinfo.hIcon != IntPtr.Zero)
                {
                    var img = Imaging.CreateBitmapSourceFromHIcon(shinfo.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    img.Freeze();
                    DestroyIcon(shinfo.hIcon);
                    return img;
                }
            }
            catch { }
            return null;
        }

        public static Icon CreateTrayIcon()
        {
            var bmp = new Bitmap(32, 32);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using var bg = new SolidBrush(System.Drawing.Color.FromArgb(22, 22, 26));
            using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(20, 184, 166), 2f);
            g.FillEllipse(bg, 1, 1, 30, 30);
            g.DrawEllipse(pen, 1, 1, 30, 30);

            using var folder = new SolidBrush(System.Drawing.Color.FromArgb(20, 184, 166));
            g.FillRectangle(folder, 7, 9, 8, 3);
            g.FillRectangle(folder, 7, 11, 18, 12);

            return Icon.FromHandle(bmp.GetHicon());
        }
    }

    public static class SteamCoverService
    {
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

        private static string CacheDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PortalDeck", "Covers");

        public static async Task<ImageSource?> GetCoverAsync(string gameName)
        {
            try
            {
                Directory.CreateDirectory(CacheDir);
                string cleanName = Regex.Replace(gameName, @"[^\w\s\-]", "").Trim();
                if (string.IsNullOrWhiteSpace(cleanName)) return null;

                string safeFile = Regex.Replace(cleanName.ToLowerInvariant(), @"\s+", "_") + ".jpg";
                string cachedPath = Path.Combine(CacheDir, safeFile);

                if (File.Exists(cachedPath))
                    return LoadImageFromDisk(cachedPath);

                string url = $"https://steampowered.com{Uri.EscapeDataString(cleanName)}&l=english&cc=US";
                string json = await Http.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("items", out var items) && items.GetArrayLength() > 0)
                {
                    int appId = items[0].GetProperty("id").GetInt32();
                    string coverUrl = $"https://steamstatic.com{appId}/library_600x900_2x.jpg";
                    byte[] imgBytes = await Http.GetByteArrayAsync(coverUrl);
                    await File.WriteAllBytesAsync(cachedPath, imgBytes);
                    return LoadImageFromDisk(cachedPath);
                }
            }
            catch { }
            return null;
        }

        private static BitmapImage LoadImageFromDisk(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 360;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        public static void DeleteCover(string gameName)
        {
            try
            {
                string cleanName = Regex.Replace(gameName, @"[^\w\s\-]", "").Trim();
                if (string.IsNullOrWhiteSpace(cleanName)) return;

                string safeFile = Regex.Replace(cleanName.ToLowerInvariant(), @"\s+", "_") + ".jpg";
                string cachedPath = Path.Combine(CacheDir, safeFile);
                string heroPath = Path.Combine(CacheDir, safeFile.Replace(".jpg", "_hero.jpg"));

                if (File.Exists(cachedPath)) File.Delete(cachedPath);
                if (File.Exists(heroPath)) File.Delete(heroPath);
            }
            catch { }
        }

        public static async Task<ImageSource?> GetHeroBgAsync(string gameName)
        {
            try
            {
                Directory.CreateDirectory(CacheDir);
                string cleanName = Regex.Replace(gameName, @"[^\w\s\-]", "").Trim();
                if (string.IsNullOrWhiteSpace(cleanName)) return null;

                string safeFile = Regex.Replace(cleanName.ToLowerInvariant(), @"\s+", "_") + "_hero.jpg";
                string cachedPath = Path.Combine(CacheDir, safeFile);

                if (File.Exists(cachedPath))
                    return LoadImageFromDisk(cachedPath);

                string url = $"https://steampowered.com{Uri.EscapeDataString(cleanName)}&l=english&cc=US";
                string json = await Http.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("items", out var items) && items.GetArrayLength() > 0)
                {
                    int appId = items[0].GetProperty("id").GetInt32();
                    byte[]? imgBytes = null;

                    try
                    {
                        imgBytes = await Http.GetByteArrayAsync($"https://steamstatic.com{appId}/library_hero.jpg");
                    }
                    catch
                    {
                        imgBytes = await Http.GetByteArrayAsync($"https://steamstatic.com{appId}/header.jpg");
                    }

                    if (imgBytes != null && imgBytes.Length > 0)
                    {
                        await File.WriteAllBytesAsync(cachedPath, imgBytes);
                        return LoadImageFromDisk(cachedPath);
                    }
                }
            }
            catch { }
            return null;
        }
    }
}

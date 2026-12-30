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
        public string AccentHex { get; set; } = "#18181D"; // Классический тёмный по умолчанию
        public double Left { get; set; } = 80;
        public double Top { get; set; } = 80;
        public double Width { get; set; } = 330;
        public double Height { get; set; } = 340;
        public bool IsExpanded { get; set; } = true;
        public bool AutoHideOriginal { get; set; } = true;
        public bool IsGameLauncher { get; set; } = false;
        public bool FetchSteamCovers { get; set; } = true;
        public string LauncherBgMode { get; set; } = "steam"; // "dark", "steam", "bloodborne", "re", "cyberpunk", "elden", "custom"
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
                    File.SetAttributes(folderPath, attr | FileAttributes.Hidden | FileAttributes.System);
                else
                    File.SetAttributes(folderPath, attr & ~FileAttributes.Hidden & ~FileAttributes.System);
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

        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        public static System.Windows.Input.Cursor CreateGrabCursor(bool grabbing = false)
        {
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var fill = new SolidBrush(System.Drawing.Color.White);
                using var outline = new System.Drawing.Pen(System.Drawing.Color.FromArgb(20, 20, 26), 2f);

                if (!grabbing)
                {
                    // Увеличенная открытая ладонь (Grab 32x32)
                    int[] fx = { 7, 11, 15, 19 };
                    int[] fh = { 10, 13, 13, 10 };
                    int[] fy = { 6, 3, 3, 6 };
                    for (int i = 0; i < 4; i++)
                    {
                        g.FillRectangle(fill, fx[i], fy[i], 4, fh[i]);
                        g.DrawRectangle(outline, fx[i], fy[i], 4, fh[i]);
                    }
                    g.FillEllipse(fill, 6, 13, 19, 14);
                    g.DrawEllipse(outline, 6, 13, 19, 14);
                    g.FillRectangle(fill, 2, 15, 6, 7);
                    g.DrawRectangle(outline, 2, 15, 6, 7);
                }
                else
                {
                    // Увеличенный сжатый кулак (Grabbing 32x32)
                    g.FillEllipse(fill, 7, 11, 18, 15);
                    g.DrawEllipse(outline, 7, 11, 18, 15);
                    for (int i = 0; i < 4; i++)
                    {
                        g.FillRectangle(fill, 8 + i * 4, 9, 4, 5);
                        g.DrawRectangle(outline, 8 + i * 4, 9, 4, 5);
                    }
                }
            }

            var info = new ICONINFO
            {
                fIcon = false,
                xHotspot = 16,
                yHotspot = 16,
                hbmMask = bmp.GetHbitmap(),
                hbmColor = bmp.GetHbitmap()
            };

            IntPtr ptr = CreateIconIndirect(ref info);
            DeleteObject(info.hbmMask);
            DeleteObject(info.hbmColor);
            bmp.Dispose();

            return CursorInteropHelper.Create(new Microsoft.Win32.SafeHandles.SafeFileHandle(ptr, true));
        }

    }
        public static class SteamCoverService
    {
        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/124.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Referrer = new Uri("https://steampowered.com");
            return client;
        }

        private static string CacheDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PortalDeck", "Covers");

        private static string NormalizeGameName(string rawName)
        {
            string spaced = Regex.Replace(rawName, @"([A-Z]{2,})([A-Z][a-z])", "$1 $2");
            spaced = Regex.Replace(spaced, @"([a-z])([A-Z])", "$1 $2");
            spaced = Regex.Replace(spaced, @"([a-zA-Z])(\d)", "$1 $2");
            return Regex.Replace(spaced, @"[^\w\s\-]", " ").Trim();
        }

        private static async Task<(int? appId, string? tinyImage)> SearchSteamAsync(string rawName)
        {
            string q = NormalizeGameName(rawName);
            if (string.IsNullOrWhiteSpace(q)) return (null, null);

            try
            {
                string apiHost = "https://store." + "steampowered.com";
                string url = apiHost + "/api/storesearch/?term=" + Uri.EscapeDataString(q) + "&l=english&cc=US";
                string json = await Http.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("items", out var items) && items.GetArrayLength() > 0)
                {
                    // Ищем основную игру, пропуская DLC и саундтреки, если есть выбор
                    JsonElement chosen = items[0];
                    foreach (var item in items.EnumerateArray())
                    {
                        string itemName = item.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? "" : "";
                        if (!itemName.Contains("DLC", StringComparison.OrdinalIgnoreCase) &&
                            !itemName.Contains("Soundtrack", StringComparison.OrdinalIgnoreCase))
                        {
                            chosen = item;
                            break;
                        }
                    }

                    int id = chosen.GetProperty("id").GetInt32();
                    string? tiny = chosen.TryGetProperty("tiny_image", out var tProp) ? tProp.GetString() : null;
                    return (id, tiny);
                }
            }
            catch { }

            return (null, null);
        }

        public static async Task<ImageSource?> GetCoverAsync(string gameName)
        {
            try
            {
                Directory.CreateDirectory(CacheDir);
                string cleanName = NormalizeGameName(gameName);
                if (string.IsNullOrWhiteSpace(cleanName)) return null;

                string safeFile = Regex.Replace(cleanName.ToLowerInvariant(), @"\s+", "_") + ".jpg";
                string cachedPath = Path.Combine(CacheDir, safeFile);

                if (File.Exists(cachedPath))
                    return LoadImageFromDisk(cachedPath);

                var (appId, tinyImage) = await SearchSteamAsync(gameName);
                if (appId == null) return null;

                string cdnHost = "https://shared.akamai.steamstatic.com";
                string cdnLegacy = "https://cdn.akamai.steamstatic.com";

                var candidates = new List<string>();

                // 1. Сначала проверяем вертикальные постеры с актуальным хэшем из tinyImage
                if (!string.IsNullOrEmpty(tinyImage))
                {
                    string cleanTiny = tinyImage.Split('?')[0];
                    candidates.Add(cleanTiny.Replace("capsule_231x87", "library_600x900_2x"));
                    candidates.Add(cleanTiny.Replace("capsule_231x87", "library_600x900"));
                    candidates.Add(cleanTiny.Replace("capsule_231x87", "library_capsule"));
                }

                // 2. Классические прямые пути к вертикальным постерам
                candidates.Add(cdnHost + $"/store_item_assets/steam/apps/{appId}/library_600x900_2x.jpg");
                candidates.Add(cdnHost + $"/store_item_assets/steam/apps/{appId}/library_600x900.jpg");
                candidates.Add(cdnLegacy + $"/steam/apps/{appId}/library_600x900.jpg");

                // 3. Запасные горизонтальные баннеры (если вертикальный постер отсутствует)
                if (!string.IsNullOrEmpty(tinyImage))
                {
                    candidates.Add(tinyImage.Replace("capsule_231x87", "header"));
                }
                candidates.Add(cdnHost + $"/store_item_assets/steam/apps/{appId}/header.jpg");

                foreach (var coverUrl in candidates)
                {
                    try
                    {
                        byte[] imgBytes = await Http.GetByteArrayAsync(coverUrl);
                        if (imgBytes.Length > 1000)
                        {
                            await File.WriteAllBytesAsync(cachedPath, imgBytes);
                            return LoadImageFromDisk(cachedPath);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        public static async Task<ImageSource?> GetHeroBgAsync(string gameName)
        {
            try
            {
                Directory.CreateDirectory(CacheDir);
                string cleanName = NormalizeGameName(gameName);
                if (string.IsNullOrWhiteSpace(cleanName)) return null;

                string safeFile = Regex.Replace(cleanName.ToLowerInvariant(), @"\s+", "_") + "_hero.jpg";
                string cachedPath = Path.Combine(CacheDir, safeFile);

                if (File.Exists(cachedPath))
                    return LoadImageFromDisk(cachedPath);

                var (appId, tinyImage) = await SearchSteamAsync(gameName);
                if (appId == null) return null;

                string cdnHost = "https://shared.akamai.steamstatic.com";
                string cdnLegacy = "https://cdn.akamai.steamstatic.com";
                
                var candidates = new List<string>
                {
                    cdnHost + $"/store_item_assets/steam/apps/{appId}/library_hero.jpg",
                    cdnLegacy + $"/steam/apps/{appId}/library_hero.jpg",
                    cdnHost + $"/store_item_assets/steam/apps/{appId}/header.jpg"
                };

                if (!string.IsNullOrEmpty(tinyImage))
                {
                    candidates.Add(tinyImage.Replace("capsule_231x87", "page_bg_generated_v6b"));
                    candidates.Add(tinyImage.Replace("capsule_231x87", "header"));
                }

                foreach (var heroUrl in candidates)
                {
                    try
                    {
                        byte[] imgBytes = await Http.GetByteArrayAsync(heroUrl);
                        if (imgBytes.Length > 1000)
                        {
                            await File.WriteAllBytesAsync(cachedPath, imgBytes);
                            return LoadImageFromDisk(cachedPath);
                        }
                    }
                    catch { }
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
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        public static void DeleteCover(string gameName)
        {
            try
            {
                string cleanName = NormalizeGameName(gameName);
                if (string.IsNullOrWhiteSpace(cleanName)) return;

                string safeFile = Regex.Replace(cleanName.ToLowerInvariant(), @"\s+", "_") + ".jpg";
                string cachedPath = Path.Combine(CacheDir, safeFile);
                string heroPath = Path.Combine(CacheDir, safeFile.Replace(".jpg", "_hero.jpg"));

                if (File.Exists(cachedPath)) File.Delete(cachedPath);
                if (File.Exists(heroPath)) File.Delete(heroPath);
            }
            catch { }
        }
    }
}

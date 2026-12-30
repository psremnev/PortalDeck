using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PortalDeck
{
    public partial class PortalWidget : Window
    {
        private readonly PortalConfig _portal;
        private readonly Action _onChanged;
        private readonly Action<PortalWidget> _onRemove;
        private string _lang;
        private bool _isInitializing = true;
        private List<PortalFileItem> _allItems = new();
        private FileSystemWatcher? _watcher;

        private double _hue = 174; // 0..360
        private double _sat = 0.91; // 0..1
        private double _val = 0.58; // 0..1
        private bool _isDraggingWheel;
        private bool _isDraggingVal;

        public PortalWidget(PortalConfig portal, string lang, Action onChanged, Action<PortalWidget> onRemove)
        {
            InitializeComponent();
            _portal = portal;
            _lang = lang;
            _onChanged = onChanged;
            _onRemove = onRemove;

            Left = _portal.Left;
            Top = _portal.Top;
            TxtTitle.Text = _portal.Title;

            RenderColorWheel();
            ApplyAccentColor(_portal.AccentHex);
            SyncSettingsUI();
            ApplyLanguage(_lang);
            ApplyExpandState();

            _isInitializing = false;

            LoadFiles();
            SetupWatcher();
        }

        public void ApplyLanguage(string lang)
        {
            _lang = lang;
            bool ru = lang == "ru";
            ChkAutoHide.Content = ru ? "Автоскрытие оригинала" : "Auto-hide original folder";
            ChkGameMode.Content = ru ? "Игровой лаунчер" : "Game launcher mode";
            ChkSteamCovers.Content = ru ? "Обложки из Steam" : "Fetch Steam covers";
            BtnDeleteWidget.Content = ru ? "🗑 Убрать виджет (вернуть папку)" : "🗑 Remove widget (restore folder)";
        }

        public void SyncSettingsUI()
        {
            _isInitializing = true;
            ChkAutoHide.IsChecked = _portal.AutoHideOriginal;
            ChkGameMode.IsChecked = _portal.IsGameLauncher;
            ChkSteamCovers.IsChecked = _portal.FetchSteamCovers;
            ChkSteamCovers.Visibility = _portal.IsGameLauncher ? Visibility.Visible : Visibility.Collapsed;
            _isInitializing = false;
        }

        private void RenderColorWheel()
        {
            int size = 140;
            var wb = new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null);
            byte[] pixels = new byte[size * size * 4];
            double rMax = size / 2.0;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    double dx = x - rMax;
                    double dy = y - rMax;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    int idx = (y * size + x) * 4;

                    if (dist <= rMax)
                    {
                        double hue = (Math.Atan2(dy, dx) * 180.0 / Math.PI + 360.0) % 360.0;
                        double sat = Math.Min(1.0, dist / rMax);
                        var c = HsvToColor(hue, sat, _val);
                        pixels[idx] = c.B;
                        pixels[idx + 1] = c.G;
                        pixels[idx + 2] = c.R;
                        pixels[idx + 3] = dist > rMax - 1.2 ? (byte)((rMax - dist) / 1.2 * 255) : (byte)255;
                    }
                }
            }
            wb.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
            ImgColorWheel.Source = wb;

            var pureColor = HsvToColor(_hue, _sat, 1.0);
            if (ValSliderBg.Background is LinearGradientBrush lgb && lgb.GradientStops.Count > 0)
                lgb.GradientStops[0].Color = pureColor;
        }

        private void Wheel_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _isDraggingWheel = true;
            ((IInputElement)sender).CaptureMouse();
            UpdateWheelFromPoint(e.GetPosition((IInputElement)sender));
        }

        private void Wheel_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_isDraggingWheel) UpdateWheelFromPoint(e.GetPosition((IInputElement)sender));
        }

        private void Wheel_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingWheel) return;
            _isDraggingWheel = false;
            ((IInputElement)sender).ReleaseMouseCapture();
            _onChanged();
        }

        private void UpdateWheelFromPoint(System.Windows.Point p)
        {
            double rMax = 70.0;
            double dx = p.X - rMax;
            double dy = p.Y - rMax;
            double dist = Math.Min(rMax, Math.Sqrt(dx * dx + dy * dy));
            double angle = Math.Atan2(dy, dx);

            _hue = (angle * 180.0 / Math.PI + 360.0) % 360.0;
            _sat = dist / rMax;

            Canvas.SetLeft(WheelCursor, rMax + dist * Math.Cos(angle) - 5);
            Canvas.SetTop(WheelCursor, rMax + dist * Math.Sin(angle) - 5);

            var c = HsvToColor(_hue, _sat, _val);
            _portal.AccentHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            ApplyAccentColor(_portal.AccentHex);
            RenderColorWheel();
        }

        private void Val_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _isDraggingVal = true;
            ((IInputElement)sender).CaptureMouse();
            UpdateValFromPoint(e.GetPosition((IInputElement)sender));
        }

        private void Val_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_isDraggingVal) UpdateValFromPoint(e.GetPosition((IInputElement)sender));
        }

        private void Val_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingVal) return;
            _isDraggingVal = false;
            ((IInputElement)sender).ReleaseMouseCapture();
            _onChanged();
        }
                private void UpdateValFromPoint(System.Windows.Point p)
        {
            double y = Math.Clamp(p.Y, 0, 140);
            _val = 1.0 - (y / 140.0);
            Canvas.SetTop(ValCursor, Math.Clamp(y - 5, 0, 130));

            var c = HsvToColor(_hue, _sat, _val);
            _portal.AccentHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            ApplyAccentColor(_portal.AccentHex);
            RenderColorWheel();
        }

        private static System.Windows.Media.Color HsvToColor(double h, double s, double v)
        {
            int hi = Convert.ToInt32(Math.Floor(h / 60)) % 6;
            double f = h / 60 - Math.Floor(h / 60);
            byte val = (byte)(v * 255);
            byte p = (byte)(v * (1 - s) * 255);
            byte q = (byte)(v * (1 - f * s) * 255);
            byte t = (byte)(v * (1 - (1 - f) * s) * 255);

            return hi switch
            {
                0 => System.Windows.Media.Color.FromRgb(val, t, p),
                1 => System.Windows.Media.Color.FromRgb(q, val, p),
                2 => System.Windows.Media.Color.FromRgb(p, val, t),
                3 => System.Windows.Media.Color.FromRgb(p, q, val),
                4 => System.Windows.Media.Color.FromRgb(t, p, val),
                _ => System.Windows.Media.Color.FromRgb(val, p, q)
            };
        }

        private void ApplyAccentColor(string hex)
        {
            try
            {
                var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                var brush = new SolidColorBrush(color);
                MainCard.BorderBrush = brush;
                BtnColorWheel.Background = brush;
            }
            catch { }
        }

        private void BtnColorWheel_Click(object sender, RoutedEventArgs e)
        {
            RenderColorWheel();
            RadialColorPopup.IsOpen = !RadialColorPopup.IsOpen;
        }

        private void Header_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && EditTitleBox.Visibility != Visibility.Visible)
            {
                DragMove();
                _portal.Left = Left;
                _portal.Top = Top;
                _onChanged();
            }
        }

        private void TxtTitle_MouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            TxtTitle.Visibility = Visibility.Collapsed;
            EditTitleBox.Text = _portal.Title;
            EditTitleBox.Visibility = Visibility.Visible;
            EditTitleBox.Focus();
            EditTitleBox.SelectAll();
        }

        private void CommitTitleEdit()
        {
            if (EditTitleBox.Visibility != Visibility.Visible) return;
            string newTitle = EditTitleBox.Text.Trim();
            if (!string.IsNullOrEmpty(newTitle))
            {
                _portal.Title = newTitle;
                TxtTitle.Text = newTitle;
                _onChanged();
            }
            EditTitleBox.Visibility = Visibility.Collapsed;
            TxtTitle.Visibility = Visibility.Visible;
        }

        private void EditTitleBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter) CommitTitleEdit();
            else if (e.Key == Key.Escape)
            {
                EditTitleBox.Visibility = Visibility.Collapsed;
                TxtTitle.Visibility = Visibility.Visible;
            }
        }

        private void EditTitleBox_LostFocus(object sender, RoutedEventArgs e) => CommitTitleEdit();

        private void BtnSearch_Click(object sender, RoutedEventArgs e)
        {
            if (SearchBar.Visibility == Visibility.Visible)
            {
                SearchBar.Visibility = Visibility.Collapsed;
                TxtSearch.Text = string.Empty;
            }
            else
            {
                if (!_portal.IsExpanded && !_portal.IsGameLauncher)
                {
                    _portal.IsExpanded = true;
                    ApplyExpandState();
                }
                SearchBar.Visibility = Visibility.Visible;
                TxtSearch.Focus();
            }
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            string query = TxtSearch.Text.Trim();
            if (string.IsNullOrEmpty(query))
                FilesList.ItemsSource = _allItems;
            else
                FilesList.ItemsSource = _allItems.Where(f => f.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        private void BtnToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_portal.IsGameLauncher && !_portal.IsExpanded)
            {
                OpenGameLauncher();
                return;
            }

            _portal.IsExpanded = !_portal.IsExpanded;
            ApplyExpandState();
            _onChanged();
        }

        private void ApplyExpandState()
        {
            if (_portal.IsGameLauncher)
            {
                _portal.IsExpanded = false;
                ContentArea.Visibility = Visibility.Collapsed;
                BtnToggle.Content = "▶";
            }
            else
            {
                ContentArea.Visibility = _portal.IsExpanded ? Visibility.Visible : Visibility.Collapsed;
                BtnToggle.Content = _portal.IsExpanded ? "▾" : "▸";
            }
        }

        private void OpenGameLauncher()
        {
            LoadFiles();
            var launcher = new GameLauncherWindow(_portal, _allItems, _lang, () =>
            {
                SyncSettingsUI();
                ApplyExpandState();
                _onChanged();
            }, () => _onRemove(this));
            launcher.ShowDialog();
        }

        private void BtnSettings_Click(object sender, RoutedEventArgs e)
        {
            SettingsPanel.Visibility = SettingsPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;

            _portal.AutoHideOriginal = ChkAutoHide.IsChecked == true;
            _portal.IsGameLauncher = ChkGameMode.IsChecked == true;
            _portal.FetchSteamCovers = ChkSteamCovers.IsChecked == true;

            ChkSteamCovers.Visibility = _portal.IsGameLauncher ? Visibility.Visible : Visibility.Collapsed;
            FolderHelper.SetFolderHidden(_portal.FolderPath, _portal.AutoHideOriginal);

            ApplyExpandState();
            _onChanged();
        }

        private void BtnDeleteWidget_Click(object sender, RoutedEventArgs e)
        {
            _watcher?.Dispose();
            _onRemove(this);
        }

        private void SetupWatcher()
        {
            if (!Directory.Exists(_portal.FolderPath)) return;
            _watcher = new FileSystemWatcher(_portal.FolderPath)
            {
                IncludeSubdirectories = false,
                EnableRaisingEvents = true
            };
            _watcher.Created += (_, _) => Dispatcher.Invoke(LoadFiles);
            _watcher.Deleted += (_, e) => Dispatcher.Invoke(() =>
            {
                string deletedName = System.IO.Path.GetFileNameWithoutExtension(e.Name ?? "");
                SteamCoverService.DeleteCover(deletedName);
                LoadFiles();
            });
            _watcher.Renamed += (_, _) => Dispatcher.Invoke(LoadFiles);
        }

        public void LoadFiles()
        {
            if (!Directory.Exists(_portal.FolderPath)) return;
            var list = new List<PortalFileItem>();

            foreach (var entry in Directory.GetFileSystemEntries(_portal.FolderPath))
            {
                var name = System.IO.Path.GetFileName(entry);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                list.Add(new PortalFileItem
                {
                    FullPath = entry,
                    DisplayName = System.IO.Path.GetFileNameWithoutExtension(entry),
                    Icon = FolderHelper.GetSystemIcon(entry)
                });
            }

            _allItems = list;
            FilesList.ItemsSource = _allItems;
        }

        private void FileItem_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is Border border && border.Tag is string path)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                }
                catch { }
            }
        }
    }
}

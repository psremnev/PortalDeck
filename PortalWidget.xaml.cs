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
        private DateTime _settingsClosedAt = DateTime.MinValue;

        private static readonly System.Windows.Input.Cursor GrabCursor = FolderHelper.CreateGrabCursor(false);
        private static readonly System.Windows.Input.Cursor GrabbingCursor = FolderHelper.CreateGrabCursor(true);

        private double _hue = 240;
        private double _sat = 0.17;
        private double _val = 0.11;
        private bool _isDraggingWheel;
        private bool _isDraggingVal;

        public PortalWidget(PortalConfig portal, string lang, Action onChanged, Action<PortalWidget> onRemove)
        {
            InitializeComponent();
            SettingsPopup.Closed += (_, _) => _settingsClosedAt = DateTime.Now;
            _portal = portal;
            _lang = lang;
            _onChanged = onChanged;
            _onRemove = onRemove;

            Left = _portal.Left;
            Top = _portal.Top;
            TxtTitle.Text = _portal.Title;

            // Лапка на всём свободном пространстве виджета
            MainCard.Cursor = GrabCursor;

            Deactivated += (_, _) => CommitTitleEdit();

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
            e.Handled = true;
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
            e.Handled = true;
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
                var baseColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                var bgColor = System.Windows.Media.Color.FromArgb(236, baseColor.R, baseColor.G, baseColor.B);
                var brush = new SolidColorBrush(baseColor);

                MainCard.Background = new SolidColorBrush(bgColor);
                MainCard.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(85, 255, 255, 255));
                BtnColorWheel.Background = brush;
                BtnMiniColor.Background = brush;
            }
            catch { }
        }

        private void BtnColorWheel_Click(object sender, RoutedEventArgs e)
        {
            RenderColorWheel();
            RadialColorPopup.IsOpen = !RadialColorPopup.IsOpen;
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_isInitializing || _portal.IsGameLauncher || !_portal.IsExpanded) return;

            if (Width >= 248) _portal.Width = Width;
            if (Height >= 146) _portal.Height = Height;
            _onChanged();
        }

        private void MainCard_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            var source = e.OriginalSource as DependencyObject;
            while (source != null && source != MainCard)
            {
                if (source == TxtTitle ||
                    source is System.Windows.Controls.Primitives.ButtonBase ||
                    source is System.Windows.Controls.TextBox ||
                    (source is Border b && b.Tag is string))
                {
                    return; // Пропускаем клик к заголовку, кнопкам, полю ввода или ярлыкам
                }
                source = VisualTreeHelper.GetParent(source);
            }

            if (EditTitleBorder.Visibility == Visibility.Visible)
            {
                CommitTitleEdit();
                return;
            }

            MainCard.Cursor = GrabbingCursor;
            DragMove();
            MainCard.Cursor = GrabCursor;
            SnapToEdgesAndWidgets();
            _portal.Left = Left;
            _portal.Top = Top;
            _onChanged();
        }

        private void SnapToEdgesAndWidgets()
        {
            const double gap = 12.0;      // Ровный отступ от края экрана и между виджетами
            const double snapDist = 18.0; // Зона срабатывания магнита

            var workArea = SystemParameters.WorkArea;
            double newLeft = Left;
            double newTop = Top;

            // 1. Прилипание к краям рабочей области экрана с отступом 12px
            if (Math.Abs(newLeft - (workArea.Left + gap)) < snapDist)
                newLeft = workArea.Left + gap;
            else if (Math.Abs((newLeft + ActualWidth) - (workArea.Right - gap)) < snapDist)
                newLeft = workArea.Right - gap - ActualWidth;

            if (Math.Abs(newTop - (workArea.Top + gap)) < snapDist)
                newTop = workArea.Top + gap;
            else if (Math.Abs((newTop + ActualHeight) - (workArea.Bottom - gap)) < snapDist)
                newTop = workArea.Bottom - gap - ActualHeight;

            // 2. Прилипание к другим открытым виджетам PortalWidget с отступом 12px
            foreach (Window w in System.Windows.Application.Current.Windows)
            {
                if (w is PortalWidget other && other != this && other.IsVisible)
                {
                    // Прилипание по горизонтали (слева или справа от соседа)
                    if (Math.Abs(newLeft - (other.Left + other.ActualWidth + gap)) < snapDist)
                        newLeft = other.Left + other.ActualWidth + gap;
                    else if (Math.Abs((newLeft + ActualWidth + gap) - other.Left) < snapDist)
                        newLeft = other.Left - ActualWidth - gap;

                    // Выравнивание по левому краю соседа, если один под другим
                    if (Math.Abs(newLeft - other.Left) < snapDist)
                        newLeft = other.Left;

                    // Прилипание по вертикали (сверху или снизу от соседа)
                    if (Math.Abs(newTop - (other.Top + other.ActualHeight + gap)) < snapDist)
                        newTop = other.Top + other.ActualHeight + gap;
                    else if (Math.Abs((newTop + ActualHeight + gap) - other.Top) < snapDist)
                        newTop = other.Top - ActualHeight - gap;

                    // Выравнивание по верхнему краю соседа, если стоят в ряд
                    if (Math.Abs(newTop - other.Top) < snapDist)
                        newTop = other.Top;
                }
            }

            Left = newLeft;
            Top = newTop;
        }

        private void Widget_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled) return;
            SettingsPopup.IsOpen = true;
            e.Handled = true;
        }

        private void TxtTitle_MouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            TxtTitle.Visibility = Visibility.Collapsed;
            EditTitleBox.Text = _portal.Title;
            EditTitleBorder.Visibility = Visibility.Visible;
            EditTitleBox.Focus();
            EditTitleBox.SelectAll();
        }

        private void CommitTitleEdit()
        {
            if (EditTitleBorder.Visibility != Visibility.Visible) return;
            string newTitle = EditTitleBox.Text.Trim();
            if (!string.IsNullOrEmpty(newTitle))
            {
                _portal.Title = newTitle;
                TxtTitle.Text = newTitle;
                _onChanged();
            }
            EditTitleBorder.Visibility = Visibility.Collapsed;
            TxtTitle.Visibility = Visibility.Visible;
        }

        private void EditTitleBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter) CommitTitleEdit();
            else if (e.Key == Key.Escape)
            {
                EditTitleBorder.Visibility = Visibility.Collapsed;
                TxtTitle.Visibility = Visibility.Visible;
            }
        }

        private void EditTitleBox_LostFocus(object sender, RoutedEventArgs e) => CommitTitleEdit();

        private void BtnToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_portal.IsGameLauncher)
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
            _isInitializing = true;

            if (_portal.IsGameLauncher)
            {
                NormalModeGrid.Visibility = Visibility.Collapsed;
                LauncherTileGrid.Visibility = Visibility.Visible;
                ResizeMode = ResizeMode.NoResize;
                MinWidth = 108;
                MinHeight = 108;
                Width = 108;
                Height = 108;
            }
            else
            {
                LauncherTileGrid.Visibility = Visibility.Collapsed;
                NormalModeGrid.Visibility = Visibility.Visible;

                if (!_portal.IsExpanded)
                {
                    // Запрещаем растягивание в свёрнутом состоянии
                    ContentArea.Visibility = Visibility.Collapsed;
                    ResizeMode = ResizeMode.NoResize;
                    MinWidth = 248;
                    MinHeight = 56;
                    Width = Math.Max(248, _portal.Width);
                    Height = 56;
                    BtnToggle.Content = "▸";
                }
                else
                {
                    ContentArea.Visibility = Visibility.Visible;
                    ResizeMode = ResizeMode.CanResize;
                    MinWidth = 248;
                    MinHeight = 146;
                    Width = Math.Max(248, _portal.Width);
                    Height = Math.Max(146, _portal.Height);
                    BtnToggle.Content = "▾";
                }

                LoadFiles();
            }

            _isInitializing = false;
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
            if ((DateTime.Now - _settingsClosedAt).TotalMilliseconds < 200)
                return;

            SettingsPopup.PlacementTarget = _portal.IsGameLauncher ? BtnMiniSettings : BtnSettings;
            SettingsPopup.IsOpen = !SettingsPopup.IsOpen;
        }

        private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (Directory.Exists(_portal.FolderPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_portal.FolderPath}\"") { UseShellExecute = true });
            }
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;

            bool wasLauncher = _portal.IsGameLauncher;
            _portal.AutoHideOriginal = ChkAutoHide.IsChecked == true;
            _portal.IsGameLauncher = ChkGameMode.IsChecked == true;
            _portal.FetchSteamCovers = ChkSteamCovers.IsChecked == true;

            if (wasLauncher && !_portal.IsGameLauncher)
                _portal.IsExpanded = true;

            ChkSteamCovers.Visibility = _portal.IsGameLauncher ? Visibility.Visible : Visibility.Collapsed;
            FolderHelper.SetFolderHidden(_portal.FolderPath, _portal.AutoHideOriginal);

            ApplyExpandState();
            _onChanged();
        }

        private void BtnDeleteWidget_Click(object sender, RoutedEventArgs e)
        {
            SettingsPopup.IsOpen = false;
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
            FilesList.ItemsSource = null;
            FilesList.ItemsSource = _allItems;
        }

                private void FileItem_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (sender is Border border && border.Tag is string path)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                }
                catch { }
            }
        }

        private void FileItem_RightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        private void MenuDeleteShortcut_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem item && item.Tag is string path)
            {
                bool ru = _lang == "ru";
                var res = System.Windows.MessageBox.Show(
                    ru ? $"Удалить ярлык «{System.IO.Path.GetFileNameWithoutExtension(path)}»?" : $"Delete shortcut «{System.IO.Path.GetFileNameWithoutExtension(path)}»?",
                    "PortalDeck", MessageBoxButton.YesNo, MessageBoxImage.Question);

                if (res != MessageBoxResult.Yes) return;

                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, true);
                    else if (File.Exists(path)) File.Delete(path);
                    SteamCoverService.DeleteCover(System.IO.Path.GetFileNameWithoutExtension(path));
                    LoadFiles();
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(ex.Message, "PortalDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }
    }
}

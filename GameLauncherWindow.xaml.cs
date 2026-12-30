using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PortalDeck
{
    public partial class GameLauncherWindow : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetState(uint dwUserIndex, ref XINPUT_STATE pState);

        private readonly PortalConfig _portal;
        private readonly List<PortalFileItem> _items;
        private readonly Dictionary<string, ImageSource?> _covers = new();
        private readonly Dictionary<string, ImageSource?> _heroBgs = new();
        private readonly Action _onSettingsChanged;
        private readonly Action _onRemoveWidget;
        private readonly string _lang;
        private readonly DispatcherTimer _clockTimer;
        private readonly DispatcherTimer _gamepadTimer;
        private ushort _prevButtons;
        private DateTime _lastStickMove = DateTime.MinValue;
        private DateTime _settingsClosedAt = DateTime.MinValue;
        private int _selectedIndex;
        private bool _isInitializing = true;

        private static readonly (System.Windows.Media.Color C1, System.Windows.Media.Color C2)[] PosterGradients =
        {
            (System.Windows.Media.Color.FromRgb(15, 23, 42), System.Windows.Media.Color.FromRgb(13, 148, 136)),
            (System.Windows.Media.Color.FromRgb(30, 27, 75), System.Windows.Media.Color.FromRgb(124, 58, 237)),
            (System.Windows.Media.Color.FromRgb(49, 16, 47), System.Windows.Media.Color.FromRgb(219, 39, 119)),
            (System.Windows.Media.Color.FromRgb(23, 37, 84), System.Windows.Media.Color.FromRgb(37, 99, 235)),
            (System.Windows.Media.Color.FromRgb(6, 44, 34), System.Windows.Media.Color.FromRgb(5, 150, 105)),
            (System.Windows.Media.Color.FromRgb(69, 26, 3), System.Windows.Media.Color.FromRgb(217, 119, 6))
        };

        public GameLauncherWindow(PortalConfig portal, List<PortalFileItem> items, string lang,
            Action onSettingsChanged, Action onRemoveWidget)
        {
            InitializeComponent();
            SettingsPopup.Closed += (_, _) => _settingsClosedAt = DateTime.Now;
            _portal = portal;
            _items = items;
            _lang = lang;
            _onSettingsChanged = onSettingsChanged;
            _onRemoveWidget = onRemoveWidget;

            ApplyAccentColor();
            ApplyLanguage();

            // Часы в правом верхнем углу
            TxtClock.Text = DateTime.Now.ToString("HH:mm");
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (_, _) => TxtClock.Text = DateTime.Now.ToString("HH:mm");
            _clockTimer.Start();

            // Опрос Xbox-геймпада (XInput)
            _gamepadTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _gamepadTimer.Tick += GamepadTimer_Tick;
            _gamepadTimer.Start();

            Closed += (_, _) =>
            {
                _clockTimer.Stop();
                _gamepadTimer.Stop();
            };

            ChkAutoHide.IsChecked = _portal.AutoHideOriginal;
            ChkGameMode.IsChecked = _portal.IsGameLauncher;
            ChkSteamCovers.IsChecked = _portal.FetchSteamCovers;
            ChkSteamCovers.Visibility = _portal.IsGameLauncher ? Visibility.Visible : Visibility.Collapsed;

            foreach (ComboBoxItem item in CmbBgPreset.Items)
            {
                if (item.Tag?.ToString() == _portal.LauncherBgMode)
                {
                    CmbBgPreset.SelectedItem = item;
                    break;
                }
            }
            if (CmbBgPreset.SelectedItem == null) CmbBgPreset.SelectedIndex = 0;

            _isInitializing = false;

            RenderCarousel();
            if (_portal.FetchSteamCovers)
                _ = LoadAllCoversAsync();
        }

        private void GamepadTimer_Tick(object? sender, EventArgs e)
        {
            try
            {
                var state = new XINPUT_STATE();
                if (XInputGetState(0, ref state) != 0) return;

                ushort btn = state.Gamepad.wButtons;
                ushort newlyPressed = (ushort)(btn & ~_prevButtons);
                _prevButtons = btn;

                const ushort DPAD_LEFT = 0x0004;
                const ushort DPAD_RIGHT = 0x0008;
                const ushort START = 0x0010;
                const ushort BTN_A = 0x1000;
                const ushort BTN_B = 0x2000;

                bool moveLeft = (newlyPressed & DPAD_LEFT) != 0;
                bool moveRight = (newlyPressed & DPAD_RIGHT) != 0;

                if ((DateTime.Now - _lastStickMove).TotalMilliseconds > 220)
                {
                    if (state.Gamepad.sThumbLX < -16000) { moveLeft = true; _lastStickMove = DateTime.Now; }
                    else if (state.Gamepad.sThumbLX > 16000) { moveRight = true; _lastStickMove = DateTime.Now; }
                }

                if (moveLeft && _selectedIndex > 0) { _selectedIndex--; RenderCarousel(); }
                if (moveRight && _selectedIndex < _items.Count - 1) { _selectedIndex++; RenderCarousel(); }

                if ((newlyPressed & BTN_A) != 0) LaunchSelected();
                if ((newlyPressed & START) != 0) SettingsPopup.IsOpen = !SettingsPopup.IsOpen;
                if ((newlyPressed & BTN_B) != 0)
                {
                    if (SettingsPopup.IsOpen) SettingsPopup.IsOpen = false;
                    else Close();
                }
            }
            catch { }
        }

        private void ApplyLanguage()
        {
            bool ru = _lang == "ru";
            TxtEscHint.Text = ru ? "Для выхода Esc" : "Press Esc to exit";
            BtnPlay.Content = ru ? "▶ Запустить" : "▶ Play";
            LblHintNav.Text = ru ? "Выбор игры" : "Select game";
            LblHintOptions.Text = ru ? "Настройки (Start)" : "Options (Start)";
            LblHintPlay.Text = ru ? "Запустить (Enter)" : "Play (Enter)";
            LblHintBack.Text = ru ? "Выход (Esc)" : "Back (Esc)";
            ChkAutoHide.Content = ru ? "Автоскрытие оригинала" : "Auto-hide original folder";
            ChkGameMode.Content = ru ? "Игровой лаунчер" : "Game launcher mode";
            ChkSteamCovers.Content = ru ? "Обложки из Steam" : "Fetch Steam covers";
            LblBgMode.Text = ru ? "Обои лаунчера:" : "Launcher wallpaper:";
            BtnDeleteWidget.Content = ru ? "🗑 Убрать виджет (вернуть папку)" : "🗑 Remove widget (restore folder)";
        }

        private void ApplyAccentColor()
        {
            try
            {
                var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_portal.AccentHex);
                if (color.R < 40 && color.G < 40 && color.B < 45)
                    BtnPlay.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(13, 148, 136));
                else
                    BtnPlay.Background = new SolidColorBrush(color);
            }
            catch { }
        }

        private async Task LoadAllCoversAsync()
        {
            foreach (var item in _items)
            {
                var cover = await SteamCoverService.GetCoverAsync(item.DisplayName);
                if (cover != null)
                {
                    _covers[item.FullPath] = cover;
                    RenderCarousel();
                }
            }
        }
                private void RenderCarousel()
        {
            CarouselPanel.Children.Clear();
            if (_items.Count == 0)
            {
                TxtSelectedGame.Text = _lang == "ru" ? "Папка пуста" : "Folder is empty";
                BtnPlay.Visibility = Visibility.Collapsed;
                UpdateBackgroundForCurrentGame();
                return;
            }

            BtnPlay.Visibility = Visibility.Visible;
            _selectedIndex = Math.Clamp(_selectedIndex, 0, _items.Count - 1);
            TxtSelectedGame.Text = _items[_selectedIndex].DisplayName;

            var accentColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_portal.AccentHex);
            if (accentColor.R < 40 && accentColor.G < 40 && accentColor.B < 45)
                accentColor = System.Windows.Media.Color.FromRgb(20, 184, 166);
            var accentBrush = new SolidColorBrush(accentColor);

            int start = Math.Max(0, _selectedIndex - 1);
            int end = Math.Min(_items.Count - 1, _selectedIndex + 5);

            for (int idx = start; idx <= end; idx++)
            {
                var item = _items[idx];
                bool isSelected = idx == _selectedIndex;
                double w = isSelected ? 220 : 155;
                double h = isSelected ? 330 : 232;

                var pair = PosterGradients[Math.Abs(item.DisplayName.GetHashCode()) % PosterGradients.Length];

                var card = new Border
                {
                    Width = w,
                    Height = h,
                    Margin = new Thickness(0, 0, 18, 0),
                    VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
                    CornerRadius = new CornerRadius(14),
                    Background = new LinearGradientBrush(pair.C1, pair.C2, 45),
                    BorderBrush = isSelected ? accentBrush : new SolidColorBrush(System.Windows.Media.Color.FromArgb(45, 255, 255, 255)),
                    BorderThickness = new Thickness(isSelected ? 3 : 1),
                    Opacity = isSelected ? 1.0 : 0.75,
                    ClipToBounds = true,
                    Cursor = System.Windows.Input.Cursors.Hand
                };

                if (_portal.FetchSteamCovers && _covers.TryGetValue(item.FullPath, out var cover) && cover is BitmapSource bmp)
                {
                    if (bmp.PixelHeight >= bmp.PixelWidth)
                    {
                        card.Child = new System.Windows.Controls.Image { Source = bmp, Stretch = Stretch.UniformToFill };
                    }
                    else
                    {
                        var grid = new Grid();
                        var bannerImg = new System.Windows.Controls.Image
                        {
                            Source = bmp,
                            Stretch = Stretch.Uniform,
                            VerticalAlignment = System.Windows.VerticalAlignment.Top,
                            Margin = new Thickness(0, isSelected ? 24 : 16, 0, 0)
                        };
                        grid.Children.Add(bannerImg);

                        var bottomPlate = new Border
                        {
                            VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
                            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(165, 10, 10, 14)),
                            Padding = new Thickness(10, 12, 10, 14),
                            Child = new TextBlock
                            {
                                Text = item.DisplayName,
                                Foreground = System.Windows.Media.Brushes.White,
                                FontSize = isSelected ? 14.5 : 12,
                                FontWeight = FontWeights.SemiBold,
                                TextAlignment = TextAlignment.Center,
                                TextWrapping = TextWrapping.Wrap,
                                MaxHeight = 46,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            }
                        };
                        grid.Children.Add(bottomPlate);
                        card.Child = grid;
                    }
                }
                else
                {
                    var grid = new Grid();
                    var iconCircle = new Border
                    {
                        Width = isSelected ? 84 : 60,
                        Height = isSelected ? 84 : 60,
                        CornerRadius = new CornerRadius(42),
                        Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(55, 0, 0, 0)),
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 0, 32),
                        Child = new System.Windows.Controls.Image
                        {
                            Source = item.Icon,
                            Width = isSelected ? 48 : 34,
                            Height = isSelected ? 48 : 34
                        }
                    };
                    grid.Children.Add(iconCircle);

                    var bottomPlate = new Border
                    {
                        VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
                        Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 10, 10, 14)),
                        Padding = new Thickness(10, 10, 10, 12),
                        Child = new TextBlock
                        {
                            Text = item.DisplayName,
                            Foreground = System.Windows.Media.Brushes.White,
                            FontSize = isSelected ? 14.5 : 12,
                            FontWeight = FontWeights.SemiBold,
                            TextAlignment = TextAlignment.Center,
                            TextWrapping = TextWrapping.Wrap,
                            MaxHeight = 42,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        }
                    };
                    grid.Children.Add(bottomPlate);
                    card.Child = grid;
                }

                int capturedIdx = idx;
                card.MouseLeftButtonDown += (_, _) =>
                {
                    if (_selectedIndex == capturedIdx) LaunchSelected();
                    else { _selectedIndex = capturedIdx; RenderCarousel(); }
                };

                CarouselPanel.Children.Add(card);
            }

            UpdateBackgroundForCurrentGame();
        }

        private async void UpdateBackgroundForCurrentGame()
        {
            string mode = _portal.LauncherBgMode;
            RootBgGrid.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(11, 12, 16));

            if (mode == "dark" || _items.Count == 0)
            {
                ImgBgHero.Source = null;
                return;
            }

            string? embeddedFile = mode switch
            {
                "bloodborne" => "bloodborne_gothic.jpg",
                "re" => "resident_evil.jpg",
                "cyberpunk" => "cyberpunk.jpg",
                "elden" => "elden_ring.jpg",
                _ => null
            };

            if (!string.IsNullOrEmpty(embeddedFile))
            {
                try
                {
                    var uri = new Uri($"pack://application:,,,/Wallpapers/{embeddedFile}", UriKind.Absolute);
                    ImgBgHero.Source = new BitmapImage(uri);
                }
                catch { ImgBgHero.Source = null; }
                return;
            }

            if (mode == "custom" && System.IO.File.Exists(_portal.CustomBgPath))
            {
                try
                {
                    ImgBgHero.Source = new BitmapImage(new Uri(_portal.CustomBgPath));
                }
                catch { ImgBgHero.Source = null; }
                return;
            }

            if (mode == "steam")
            {
                var currentItem = _items[_selectedIndex];
                if (_heroBgs.TryGetValue(currentItem.FullPath, out var cachedHero))
                {
                    ImgBgHero.Source = cachedHero;
                    return;
                }

                var hero = await SteamCoverService.GetHeroBgAsync(currentItem.DisplayName);
                _heroBgs[currentItem.FullPath] = hero;
                if (_portal.LauncherBgMode == mode && _items.Count > _selectedIndex && _items[_selectedIndex].FullPath == currentItem.FullPath)
                {
                    ImgBgHero.Source = hero;
                }
            }
        }

        private void CmbBgPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (CmbBgPreset.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            {
                if (tag == "custom" && !System.IO.File.Exists(_portal.CustomBgPath))
                {
                    BtnPickBg_Click(sender, e);
                    return;
                }
                _portal.LauncherBgMode = tag;
                _onSettingsChanged();
                UpdateBackgroundForCurrentGame();
            }
        }

                private void BtnPickBg_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.webp" };
            if (dlg.ShowDialog() == true)
            {
                _portal.CustomBgPath = dlg.FileName;
                _portal.LauncherBgMode = "custom";
                _isInitializing = true;
                foreach (ComboBoxItem it in CmbBgPreset.Items)
                {
                    if (it.Tag?.ToString() == "custom") { CmbBgPreset.SelectedItem = it; break; }
                }
                _isInitializing = false;
                _onSettingsChanged();
                UpdateBackgroundForCurrentGame();
            }
        }

        private void LaunchSelected()
        {
            if (_items.Count == 0) return;
            try
            {
                Process.Start(new ProcessStartInfo(_items[_selectedIndex].FullPath) { UseShellExecute = true });
                Close();
            }
            catch { }
        }

        private void BtnPlay_Click(object sender, RoutedEventArgs e) => LaunchSelected();

        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (SettingsPopup.IsOpen) SettingsPopup.IsOpen = false;
                else Close();
            }
            else if (e.Key == Key.Left && _selectedIndex > 0)
            {
                _selectedIndex--;
                RenderCarousel();
            }
            else if (e.Key == Key.Right && _selectedIndex < _items.Count - 1)
            {
                _selectedIndex++;
                RenderCarousel();
            }
            else if (e.Key == Key.Enter)
            {
                LaunchSelected();
            }
        }

        private void Window_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta > 0 && _selectedIndex > 0)
            {
                _selectedIndex--;
                RenderCarousel();
            }
            else if (e.Delta < 0 && _selectedIndex < _items.Count - 1)
            {
                _selectedIndex++;
                RenderCarousel();
            }
        }

        private void BtnSettings_Click(object sender, RoutedEventArgs e)
        {
            if ((DateTime.Now - _settingsClosedAt).TotalMilliseconds < 200)
                return;

            SettingsPopup.IsOpen = !SettingsPopup.IsOpen;
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;

            _portal.AutoHideOriginal = ChkAutoHide.IsChecked == true;
            _portal.IsGameLauncher = ChkGameMode.IsChecked == true;
            _portal.FetchSteamCovers = ChkSteamCovers.IsChecked == true;

            ChkSteamCovers.Visibility = _portal.IsGameLauncher ? Visibility.Visible : Visibility.Collapsed;
            FolderHelper.SetFolderHidden(_portal.FolderPath, _portal.AutoHideOriginal);
            _onSettingsChanged();

            if (!_portal.IsGameLauncher)
            {
                SettingsPopup.IsOpen = false;
                Close();
                return;
            }

            RenderCarousel();
            if (_portal.FetchSteamCovers)
                _ = LoadAllCoversAsync();
        }

        private void BtnDeleteWidget_Click(object sender, RoutedEventArgs e)
        {
            SettingsPopup.IsOpen = false;
            Close();
            _onRemoveWidget();
        }
    }
}

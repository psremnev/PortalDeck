using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PortalDeck
{
    public partial class GameLauncherWindow : Window
    {
        private readonly PortalConfig _portal;
        private readonly List<PortalFileItem> _items;
        private readonly Dictionary<string, ImageSource?> _covers = new();
        private readonly Dictionary<string, ImageSource?> _heroBgs = new();
        private readonly Action _onSettingsChanged;
        private readonly Action _onRemoveWidget;
        private readonly string _lang;
        private int _selectedIndex;
        private bool _isInitializing = true;

        public GameLauncherWindow(PortalConfig portal, List<PortalFileItem> items, string lang,
            Action onSettingsChanged, Action onRemoveWidget)
        {
            InitializeComponent();
            _portal = portal;
            _items = items;
            _lang = lang;
            _onSettingsChanged = onSettingsChanged;
            _onRemoveWidget = onRemoveWidget;

            TxtLauncherTitle.Text = _portal.Title;
            ApplyAccentColor();
            ApplyLanguage();

            ChkAutoHide.IsChecked = _portal.AutoHideOriginal;
            ChkGameMode.IsChecked = _portal.IsGameLauncher;
            ChkSteamCovers.IsChecked = _portal.FetchSteamCovers;
            ChkSteamCovers.Visibility = _portal.IsGameLauncher ? Visibility.Visible : Visibility.Collapsed;

            RbBgDark.IsChecked = _portal.LauncherBgMode == "dark";
            RbBgSteam.IsChecked = _portal.LauncherBgMode == "steam";
            RbBgCustom.IsChecked = _portal.LauncherBgMode == "custom";
            _isInitializing = false;

            RenderCarousel();
            if (_portal.FetchSteamCovers)
                _ = LoadAllCoversAsync();
        }

        private void ApplyLanguage()
        {
            bool ru = _lang == "ru";
            TxtEscHint.Text = ru ? "Для выхода Esc" : "Press Esc to exit";
            BtnPlay.Content = ru ? "▶ Запустить" : "▶ Play";
            TxtNavHint.Text = ru
                ? "← →  Выбор игры      |      Enter  Запустить      |      Esc  Выход"
                : "← →  Select game      |      Enter  Play      |      Esc  Exit";
            ChkAutoHide.Content = ru ? "Автоскрытие оригинала" : "Auto-hide original folder";
            ChkGameMode.Content = ru ? "Игровой лаунчер" : "Game launcher mode";
            ChkSteamCovers.Content = ru ? "Обложки из Steam" : "Fetch Steam covers";
            LblBgMode.Text = ru ? "Фон лаунчера:" : "Launcher background:";
            RbBgDark.Content = ru ? "Тёмный" : "Dark";
            RbBgSteam.Content = ru ? "Фон игры из Steam" : "Steam game background";
            RbBgCustom.Content = ru ? "Своя картинка" : "Custom image";
            BtnDeleteWidget.Content = ru ? "🗑 Убрать виджет (вернуть папку)" : "🗑 Remove widget (restore folder)";
        }

        private void ApplyAccentColor()
        {
            try
            {
                var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_portal.AccentHex);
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
            var accentBrush = new SolidColorBrush(accentColor);

            // Лента Steam Deck UI: активная крупная карточка слева, остальные в ряд справа
            int start = Math.Max(0, _selectedIndex - 1);
            int end = Math.Min(_items.Count - 1, _selectedIndex + 5);

            for (int idx = start; idx <= end; idx++)
            {
                var item = _items[idx];
                bool isSelected = idx == _selectedIndex;
                double w = isSelected ? 220 : 155;
                double h = isSelected ? 330 : 232;

                var card = new Border
                {
                    Width = w,
                    Height = h,
                    Margin = new Thickness(0, 0, 18, 0),
                    VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
                    CornerRadius = new CornerRadius(14),
                    Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(24, 25, 32)),
                    BorderBrush = isSelected ? accentBrush : new SolidColorBrush(System.Windows.Media.Color.FromArgb(45, 255, 255, 255)),
                    BorderThickness = new Thickness(isSelected ? 3 : 1),
                    Opacity = isSelected ? 1.0 : 0.72,
                    ClipToBounds = true,
                    Cursor = System.Windows.Input.Cursors.Hand
                };

                if (_portal.FetchSteamCovers && _covers.TryGetValue(item.FullPath, out var cover) && cover != null)
                {
                    card.Child = new System.Windows.Controls.Image { Source = cover, Stretch = Stretch.UniformToFill };
                }
                else
                {
                    var stack = new StackPanel
                    {
                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center
                    };
                    stack.Children.Add(new System.Windows.Controls.Image
                    {
                        Source = item.Icon,
                        Width = isSelected ? 68 : 48,
                        Height = isSelected ? 68 : 48,
                        Margin = new Thickness(0, 0, 0, 12)
                    });
                    stack.Children.Add(new TextBlock
                    {
                        Text = item.DisplayName,
                        Foreground = System.Windows.Media.Brushes.White,
                        FontSize = isSelected ? 15 : 12.5,
                        FontWeight = FontWeights.SemiBold,
                        TextAlignment = TextAlignment.Center,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(10, 0, 10, 0)
                    });
                    card.Child = stack;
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
            if (_portal.LauncherBgMode == "dark" || _items.Count == 0)
            {
                ImgBgHero.Source = null;
                return;
            }

            if (_portal.LauncherBgMode == "custom" && System.IO.File.Exists(_portal.CustomBgPath))
            {
                try
                {
                    var bmp = new System.Windows.Media.Imaging.BitmapImage(new Uri(_portal.CustomBgPath));
                    ImgBgHero.Source = bmp;
                }
                catch { ImgBgHero.Source = null; }
                return;
            }

            if (_portal.LauncherBgMode == "steam")
            {
                var currentItem = _items[_selectedIndex];
                if (_heroBgs.TryGetValue(currentItem.FullPath, out var cachedHero))
                {
                    ImgBgHero.Source = cachedHero;
                    return;
                }

                var hero = await SteamCoverService.GetHeroBgAsync(currentItem.DisplayName);
                _heroBgs[currentItem.FullPath] = hero;
                if (_items.Count > _selectedIndex && _items[_selectedIndex].FullPath == currentItem.FullPath)
                {
                    ImgBgHero.Source = hero;
                }
            }
        }

        private void BgMode_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            if (RbBgDark.IsChecked == true) _portal.LauncherBgMode = "dark";
            else if (RbBgSteam.IsChecked == true) _portal.LauncherBgMode = "steam";
            else if (RbBgCustom.IsChecked == true) _portal.LauncherBgMode = "custom";

            _onSettingsChanged();
            UpdateBackgroundForCurrentGame();
        }

        private void BtnPickBg_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Images|*.jpg;*.jpeg;*.png;*.webp"
            };
            if (dlg.ShowDialog() == true)
            {
                _portal.CustomBgPath = dlg.FileName;
                _portal.LauncherBgMode = "custom";
                RbBgCustom.IsChecked = true;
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
                if (SettingsPanel.Visibility == Visibility.Visible)
                    SettingsPanel.Visibility = Visibility.Collapsed;
                else
                    Close();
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
            if (e.Delta > 0 && _selectedIndex > 0) { _selectedIndex--; RenderCarousel(); }
            else if (e.Delta < 0 && _selectedIndex < _items.Count - 1) { _selectedIndex++; RenderCarousel(); }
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
            _onSettingsChanged();

            if (!_portal.IsGameLauncher)
            {
                Close();
                return;
            }

            RenderCarousel();
            if (_portal.FetchSteamCovers)
                _ = LoadAllCoversAsync();
        }

        private void BtnDeleteWidget_Click(object sender, RoutedEventArgs e)
        {
            Close();
            _onRemoveWidget();
        }
    }
}

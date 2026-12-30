using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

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

        private static readonly string[] RadialColors =
        {
            "#0D9488", "#14B8A6", "#06B6D4", "#3B82F6",
            "#6366F1", "#8B5CF6", "#EC4899", "#EF4444",
            "#F97316", "#F59E0B", "#22C55E", "#A1A1AA"
        };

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

            BuildRadialPalette();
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

        private void BuildRadialPalette()
        {
            RadialCanvas.Children.Clear();
            double cx = 80, cy = 80, radius = 56;

            for (int i = 0; i < RadialColors.Length; i++)
            {
                string hex = RadialColors[i];
                double angle = (2 * Math.PI * i / RadialColors.Length) - Math.PI / 2;
                double x = cx + radius * Math.Cos(angle) - 13;
                double y = cy + radius * Math.Sin(angle) - 13;

                var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                var dot = new Ellipse
                {
                    Width = 26,
                    Height = 26,
                    Fill = new SolidColorBrush(color),
                    Stroke = System.Windows.Media.Brushes.White,
                    StrokeThickness = 1.5,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Tag = hex
                };

                dot.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    _portal.AccentHex = hex;
                    ApplyAccentColor(hex);
                    RadialColorPopup.IsOpen = false;
                    _onChanged();
                };

                Canvas.SetLeft(dot, x);
                Canvas.SetTop(dot, y);
                RadialCanvas.Children.Add(dot);
            }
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
            // Если включён режим игрового лаунчера — при раскрытии запускаем полноэкранную карусель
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

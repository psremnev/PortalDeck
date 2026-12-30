using Microsoft.Win32;
using System.IO;
using System.Windows;

namespace PortalDeck
{
    public class TrayManager
    {
        private const string AUTOSTART_KEY = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string APP_NAME = "PortalDeck";

        private readonly System.Windows.Forms.NotifyIcon _notifyIcon;
        private readonly AppConfig _config;
        private readonly List<PortalWidget> _widgets = new();

        public TrayManager()
        {
            _config = AppConfig.Load();

            _notifyIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = FolderHelper.CreateTrayIcon(),
                Visible = true,
                Text = "PortalDeck"
            };

            RebuildMenu();
            _notifyIcon.MouseClick += (_, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left)
                    AddNewFolderPortal();
            };

            // Восстанавливаем сохранённые виджеты при запуске
            foreach (var portal in _config.Portals.ToList())
            {
                if (Directory.Exists(portal.FolderPath))
                    SpawnWidget(portal);
            }

            // Если при первом запуске папок ещё нет, сразу предлагаем выбрать первую
            if (_config.Portals.Count == 0)
            {
                AddNewFolderPortal();
            }
        }

        private bool IsRu => _config.Language == "ru";

        private void RebuildMenu()
        {
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add(IsRu ? "+ Добавить папку" : "+ Add folder", null, (_, _) => AddNewFolderPortal());
            menu.Items.Add(IsRu ? "Вернуть все скрытые папки" : "Restore all hidden folders", null, (_, _) => RestoreAllHidden());
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

            var autoItem = new System.Windows.Forms.ToolStripMenuItem(IsRu ? "Автозапуск с Windows" : "Run at startup")
            {
                Checked = IsAutoStartEnabled()
            };
            autoItem.Click += (_, _) =>
            {
                ToggleAutoStart(!autoItem.Checked);
                RebuildMenu();
            };
            menu.Items.Add(autoItem);

            menu.Items.Add(IsRu ? "Язык: Русский (Switch to EN)" : "Language: English (Переключить на RU)", null, (_, _) =>
            {
                _config.Language = IsRu ? "en" : "ru";
                _config.Save();
                RebuildMenu();
                foreach (var w in _widgets) w.ApplyLanguage(_config.Language);
            });

            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(IsRu ? "Выход" : "Exit", null, (_, _) => ExitApp());

            _notifyIcon.ContextMenuStrip = menu;
        }

        public void AddNewFolderPortal()
        {
            var dialog = new OpenFolderDialog
            {
                Title = IsRu ? "Выберите папку для виджета PortalDeck" : "Select folder for PortalDeck widget",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };

            if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.FolderName))
            {
                var dirInfo = new DirectoryInfo(dialog.FolderName);
                var portal = new PortalConfig
                {
                    FolderPath = dirInfo.FullName,
                    Title = dirInfo.Name,
                    Left = 100 + (_widgets.Count * 35),
                    Top = 100 + (_widgets.Count * 35),
                    AutoHideOriginal = true
                };

                _config.Portals.Add(portal);
                _config.Save();

                if (portal.AutoHideOriginal)
                    FolderHelper.SetFolderHidden(portal.FolderPath, true);

                SpawnWidget(portal);
            }
        }

        private void SpawnWidget(PortalConfig portal)
        {
            if (portal.AutoHideOriginal)
                FolderHelper.SetFolderHidden(portal.FolderPath, true);

            var widget = new PortalWidget(portal, _config.Language,
                onChanged: () => _config.Save(),
                onRemove: w =>
                {
                    FolderHelper.SetFolderHidden(portal.FolderPath, false);
                    _config.Portals.Remove(portal);
                    _config.Save();
                    _widgets.Remove(w);
                    w.Close();
                });

            _widgets.Add(widget);
            widget.Show();
        }

        private void RestoreAllHidden()
        {
            foreach (var p in _config.Portals)
            {
                p.AutoHideOriginal = false;
                FolderHelper.SetFolderHidden(p.FolderPath, false);
            }
            _config.Save();
            foreach (var w in _widgets) w.SyncSettingsUI();

            System.Windows.MessageBox.Show(
                IsRu ? "Все привязанные папки снова отображаются на рабочем столе." : "All linked folders are now visible on Desktop.",
                "PortalDeck", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static bool IsAutoStartEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(AUTOSTART_KEY, false);
            return key?.GetValue(APP_NAME) != null;
        }

        private static void ToggleAutoStart(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(AUTOSTART_KEY, true);
                if (key == null) return;
                if (enable)
                {
                    string? exe = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exe)) key.SetValue(APP_NAME, $"\"{exe}\"");
                }
                else
                {
                    key.DeleteValue(APP_NAME, false);
                }
            }
            catch { }
        }

         private void ExitApp()
        {
            foreach (var p in _config.Portals)
            {
                FolderHelper.SetFolderHidden(p.FolderPath, false);
            }

            _notifyIcon.Dispose();
            System.Windows.Application.Current.Shutdown();
        }
    }
}

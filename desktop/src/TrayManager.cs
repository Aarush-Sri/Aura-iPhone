using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DesktopBot
{
    public sealed class TrayManager : IDisposable
    {
        private readonly Forms.NotifyIcon _notifyIcon;
        private readonly MainWindow _mainWindow;
        private readonly SpriteEngine _spriteEngine;
        private readonly AuraAlertClient _alertClient;
        private readonly Icon _trayIcon;
        private readonly DispatcherTimer _replaySummaryTimer;

        private Forms.ToolStripMenuItem _visibilityItem;
        private Forms.ToolStripMenuItem _alertsMenu;
        private string _lastBalloonAlertId;
        private int _pendingReplayCount;
        private AlertRecord _pendingReplayFirst;

        public event Action ExitRequested;

        public TrayManager(MainWindow mainWindow, SpriteEngine spriteEngine, AuraAlertClient alertClient)
        {
            _mainWindow = mainWindow;
            _spriteEngine = spriteEngine;
            _alertClient = alertClient;
            _trayIcon = _spriteEngine.CreateTrayIcon(32);

            _notifyIcon = new Forms.NotifyIcon();
            _notifyIcon.Icon = _trayIcon;
            _notifyIcon.Text = "HoodieBot Voice Companion";
            _notifyIcon.Visible = true;
            _notifyIcon.ContextMenuStrip = BuildTrayMenu();
            _notifyIcon.MouseClick += OnTrayMouseClick;
            _notifyIcon.BalloonTipClicked += OnBalloonTipClicked;

            _replaySummaryTimer = new DispatcherTimer(DispatcherPriority.Normal, _mainWindow.Dispatcher);
            _replaySummaryTimer.Interval = TimeSpan.FromMilliseconds(750);
            _replaySummaryTimer.Tick += OnReplaySummaryTick;

            _mainWindow.StateOrConfigChanged += RefreshMenuLabels;

            if (_alertClient != null)
            {
                _alertClient.LiveAlertReceived += OnLiveAlertReceived;
                _alertClient.ReplayedAlertReceived += OnReplayedAlertReceived;
                _alertClient.AlertUpdated += OnAlertUpdated;
                _alertClient.ConnectionStateChanged += OnAlertConnectionChanged;
                _alertClient.ErrorOccurred += OnAlertErrorOccurred;
            }
        }

        private Forms.ContextMenuStrip BuildTrayMenu()
        {
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Opening += delegate { RefreshAlertsSubmenu(); RefreshMenuLabels(); };

            string voiceKey = GlobalHotkey.FormatHotkey(_mainWindow.Config.HotkeyModifiers, _mainWindow.Config.HotkeyVirtualKey);
            string typeKey = GlobalHotkey.FormatHotkey(_mainWindow.Config.TypeHotkeyModifiers, _mainWindow.Config.TypeHotkeyVirtualKey);

            Forms.ToolStripMenuItem voiceItem = new Forms.ToolStripMenuItem("Voice (" + voiceKey + ")");
            voiceItem.Click += delegate
            {
                _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _mainWindow.ToggleVoiceSession();
                }));
            };
            menu.Items.Add(voiceItem);

            Forms.ToolStripMenuItem typeItem = new Forms.ToolStripMenuItem("Ask (" + typeKey + ")");
            typeItem.Click += delegate
            {
                _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _mainWindow.ToggleTextInput();
                }));
            };
            menu.Items.Add(typeItem);

            _alertsMenu = new Forms.ToolStripMenuItem("Alerts");
            menu.Items.Add(_alertsMenu);
            RefreshAlertsSubmenu();

            _visibilityItem = new Forms.ToolStripMenuItem(_mainWindow.Visibility == Visibility.Visible ? "Hide Island" : "Show Island");
            _visibilityItem.Click += delegate
            {
                _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_mainWindow.Visibility == Visibility.Visible) _mainWindow.HideToTray();
                    else _mainWindow.ShowFromTray();
                    RefreshMenuLabels();
                }));
            };
            menu.Items.Add(_visibilityItem);

            menu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem settingsItem = new Forms.ToolStripMenuItem("Settings...");
            settingsItem.Click += delegate
            {
                _mainWindow.Dispatcher.BeginInvoke(new Action(delegate { _mainWindow.OpenSettings(); }));
            };
            menu.Items.Add(settingsItem);

            Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("Exit");
            exitItem.Click += delegate
            {
                if (ExitRequested != null) ExitRequested();
            };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void RefreshAlertsSubmenu()
        {
            if (_alertsMenu == null) return;
            _alertsMenu.DropDownItems.Clear();

            if (_alertClient == null)
            {
                _alertsMenu.Text = "Alerts";
                Forms.ToolStripMenuItem na = new Forms.ToolStripMenuItem("Unavailable");
                na.Enabled = false;
                _alertsMenu.DropDownItems.Add(na);
                return;
            }

            List<AlertRecord> active = _alertClient.GetActiveAlerts();
            _alertsMenu.Text = active.Count > 0
                ? string.Format("Alerts ({0})", active.Count)
                : "Alerts";

            Forms.ToolStripMenuItem statusItem = new Forms.ToolStripMenuItem("Stream: " + _alertClient.ConnectionStatus);
            statusItem.Enabled = false;
            _alertsMenu.DropDownItems.Add(statusItem);

            if (active.Count > 0)
            {
                _alertsMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
                int max = Math.Min(6, active.Count);
                for (int i = 0; i < max; i++)
                {
                    AlertRecord rec = active[i];
                    string prefix = rec.IsUrgent ? "[!] " : (rec.IsHighPriority ? "* " : "");
                    string label = prefix + TrimForBalloon(string.IsNullOrEmpty(rec.Title) ? rec.Source : rec.Title, 42);
                    Forms.ToolStripMenuItem item = new Forms.ToolStripMenuItem(label);
                    string capturedId = rec.AlertId;
                    item.Click += delegate
                    {
                        _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            AlertRecord target = _alertClient.GetAlert(capturedId);
                            if (target != null)
                            {
                                _mainWindow.ShowAlertInIsland(target, true);
                            }
                        }));
                    };
                    _alertsMenu.DropDownItems.Add(item);
                }
            }
            else
            {
                Forms.ToolStripMenuItem emptyItem = new Forms.ToolStripMenuItem("No active alerts");
                emptyItem.Enabled = false;
                _alertsMenu.DropDownItems.Add(emptyItem);
            }

            _alertsMenu.DropDownItems.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem checkNowItem = new Forms.ToolStripMenuItem("Check Now");
            checkNowItem.Click += delegate
            {
                CheckAlertsNowFromTray();
            };
            _alertsMenu.DropDownItems.Add(checkNowItem);

            Forms.ToolStripMenuItem testItem = new Forms.ToolStripMenuItem("Send Test Alert");
            testItem.Click += delegate
            {
                SendTestAlertFromTray();
            };
            _alertsMenu.DropDownItems.Add(testItem);
        }

        private async void CheckAlertsNowFromTray()
        {
            if (_alertClient == null) return;
            try
            {
                int found = await _alertClient.SyncAlertsNowAsync(CancellationToken.None);
                var ignored = _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                {
                    RefreshMenuLabels();
                    if (found == 0)
                    {
                        ShowBalloon("AURA Alerts", "No new alerts found.", Forms.ToolTipIcon.Info, 3000, null);
                    }
                }));
            }
            catch (Exception ex)
            {
                var ignored = _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                {
                    ShowBalloon("AURA Alerts Sync Failed", ex.Message, Forms.ToolTipIcon.Warning, 5000, null);
                }));
            }
        }

        private async void SendTestAlertFromTray()
        {
            if (_alertClient == null) return;
            try
            {
                await _alertClient.SendTestAlertAsync(
                    "Desktop Test",
                    "Connected successfully",
                    "high",
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                var ignored = _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                {
                    ShowBalloon("AURA Test Alert Failed", ex.Message, Forms.ToolTipIcon.Warning, 5000, null);
                }));
            }
        }

        private void OnLiveAlertReceived(AlertRecord alert)
        {
            _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
            {
                RefreshMenuLabels();
                string title = !string.IsNullOrEmpty(alert.Title)
                    ? alert.Title
                    : (alert.IsDigest ? "AURA Digest" : "AURA Alert");
                string body = !string.IsNullOrEmpty(alert.Body)
                    ? alert.Body
                    : (!string.IsNullOrEmpty(alert.Reason) ? alert.Reason : "New notification from AURA.");
                Forms.ToolTipIcon icon = alert.IsHighPriority ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info;
                int timeoutMs = alert.IsHighPriority ? 8000 : 5000;
                ShowBalloon(title, body, icon, timeoutMs, alert.AlertId);
            }));
        }

        private void OnReplayedAlertReceived(AlertRecord alert)
        {
            _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
            {
                _pendingReplayCount++;
                _pendingReplayFirst = alert;
                _replaySummaryTimer.Stop();
                _replaySummaryTimer.Start();
                RefreshMenuLabels();
            }));
        }

        private void OnReplaySummaryTick(object sender, EventArgs e)
        {
            _replaySummaryTimer.Stop();
            int count = _pendingReplayCount;
            AlertRecord first = _pendingReplayFirst;
            _pendingReplayCount = 0;
            _pendingReplayFirst = null;

            if (count <= 0) return;
            if (count == 1 && first != null)
            {
                string title = !string.IsNullOrEmpty(first.Title) ? first.Title : "Missed AURA Alert";
                string body = !string.IsNullOrEmpty(first.Body) ? first.Body : "Delivered while disconnected.";
                ShowBalloon(
                    title,
                    body,
                    first.IsHighPriority ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info,
                    5000,
                    first.AlertId);
            }
            else
            {
                string targetId = first != null ? first.AlertId : null;
                ShowBalloon(
                    string.Format("{0} missed AURA alerts", count),
                    "Open Alerts from the tray menu to review.",
                    Forms.ToolTipIcon.Info,
                    5000,
                    targetId);
            }
        }

        private void OnAlertUpdated(AlertRecord alert)
        {
            _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
            {
                RefreshMenuLabels();
            }));
        }

        private void OnAlertConnectionChanged(string status)
        {
            _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
            {
                RefreshMenuLabels();
            }));
        }

        private void OnAlertErrorOccurred(string error)
        {
            _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
            {
                ShowBalloon("AURA Alerts", error, Forms.ToolTipIcon.Warning, 6000, null);
                RefreshMenuLabels();
            }));
        }

        private void ShowBalloon(string title, string body, Forms.ToolTipIcon icon, int timeoutMs, string alertId)
        {
            _lastBalloonAlertId = alertId;
            try
            {
                string safeTitle = TrimForBalloon((title ?? "AURA Alert").Replace('\r', ' ').Replace('\n', ' '), 60);
                string safeBody = TrimForBalloon(body ?? string.Empty, 240);
                if (string.IsNullOrEmpty(safeBody)) safeBody = "Open HoodieBot to view.";
                _notifyIcon.ShowBalloonTip(timeoutMs, safeTitle, safeBody, icon);
            }
            catch
            {
                // Ignore transient shell notification errors.
            }
        }

        private void OnBalloonTipClicked(object sender, EventArgs e)
        {
            string targetId = _lastBalloonAlertId;
            _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_alertClient == null) return;
                AlertRecord target = !string.IsNullOrEmpty(targetId) ? _alertClient.GetAlert(targetId) : null;
                if (target == null)
                {
                    List<AlertRecord> active = _alertClient.GetActiveAlerts();
                    if (active.Count > 0) target = active[0];
                }
                if (target != null)
                {
                    _mainWindow.ShowAlertInIsland(target, true);
                }
                else
                {
                    _mainWindow.ShowFromTray();
                }
            }));
        }

        internal static string TrimForBalloon(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string trimmed = text.Trim();
            if (maxLength <= 1 || trimmed.Length <= maxLength) return trimmed;
            return trimmed.Substring(0, maxLength - 1).TrimEnd() + "…";
        }

        private void RefreshMenuLabels()
        {
            if (_visibilityItem != null)
            {
                _visibilityItem.Text = (_mainWindow.Visibility == Visibility.Visible) ? "Hide Island" : "Show Island";
            }

            if (_alertClient != null)
            {
                int count = _alertClient.ActiveAlertCount;
                if (_alertsMenu != null)
                {
                    _alertsMenu.Text = count > 0 ? string.Format("Alerts ({0})", count) : "Alerts";
                }
                string tip = count > 0
                    ? string.Format("HoodieBot ({0} alert{1})", count, count == 1 ? "" : "s")
                    : "HoodieBot Voice Companion";
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _notifyIcon.Text = tip;
            }
        }

        private void OnTrayMouseClick(object sender, Forms.MouseEventArgs e)
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                _mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_mainWindow.Visibility == Visibility.Visible) _mainWindow.HideToTray();
                    else _mainWindow.ShowFromTray();
                    RefreshMenuLabels();
                }));
            }
        }

        public void Dispose()
        {
            _replaySummaryTimer.Stop();
            _mainWindow.StateOrConfigChanged -= RefreshMenuLabels;
            if (_alertClient != null)
            {
                _alertClient.LiveAlertReceived -= OnLiveAlertReceived;
                _alertClient.ReplayedAlertReceived -= OnReplayedAlertReceived;
                _alertClient.AlertUpdated -= OnAlertUpdated;
                _alertClient.ConnectionStateChanged -= OnAlertConnectionChanged;
                _alertClient.ErrorOccurred -= OnAlertErrorOccurred;
            }
            _notifyIcon.BalloonTipClicked -= OnBalloonTipClicked;
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            if (_trayIcon != null && _trayIcon != SystemIcons.Application)
            {
                _trayIcon.Dispose();
            }
        }
    }
}

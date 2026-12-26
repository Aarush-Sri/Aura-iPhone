using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DesktopBot
{
    public sealed class MainWindow : Window
    {
        private const int BarCount = 5;
        private const double WindowHostWidth = 480.0;
        private const double WindowHostHeight = 360.0;
        private const double MaxContentWidth = 396.0;
        private const double MaxOutputHeight = 248.0;

        // Crisp Dynamic Island spring physics (subtle settle, zero wobble)
        private const double OpenStiffness = 410.0;
        private const double OpenDamping = 29.0;
        private const double HideLambda = 36.0;
        private const double BarLambda = 28.0;

        private readonly string _configPath;
        private readonly SpriteEngine _spriteEngine;
        private readonly CloudAiClient _aiClient;
        private readonly AuraVoiceClient _voiceClient;
        private readonly AuraAlertClient _alertClient;
        private readonly PcmMicStreamer _micStreamer;
        private readonly PcmAudioPlayer _audioPlayer;
        private readonly GlobalHotkey _hotkey;
        private readonly List<ChatTurn> _history;

        private BotConfig _config;
        private BotState _state;
        private CancellationTokenSource _apiCts;
        private CancellationTokenSource _voiceCts;
        private readonly System.Text.StringBuilder _streamingReply = new System.Text.StringBuilder();
        private string _lastRawReply = string.Empty;
        private bool _voiceSessionActive;
        private bool _pushToTalkActive;
        private bool _voiceReplyDone;
        private int _audioTalkingSignaled;

        private enum IslandSurfaceMode
        {
            Compact,
            TapExpanded,
            Listening,
            Thinking,
            Input,
            Output,
            Alert
        }

        private IslandSurfaceMode _surfaceMode;

        // Minimal matte obsidian Dynamic Island shell
        private readonly Border _shadowOuter;
        private readonly Border _islandPill;
        private readonly Border _islandInnerRim;

        // Pre-allocated waveform bars & brushes (0 allocations per frame)
        private readonly Rectangle[] _bars;
        private readonly SolidColorBrush[] _barBrushes;
        private readonly double[] _barHeights;
        private readonly double[] _barEnvelopes;
        private readonly StackPanel _spectrumHost;

        // Header elements
        private readonly Grid _headerRow;
        private readonly Ellipse _alertPriorityDot;
        private readonly TextBlock _statusLabel;
        private readonly Border _headerDivider;
        private readonly StackPanel _outputHeaderActions;
        private readonly Button _copyBtn;
        private readonly Path _copyIconPath;

        // VSync-driven delta-time animation loop (auto-stops when hidden/settled)
        private readonly Stopwatch _frameClock;
        private long _lastFrameTicks;
        private bool _isRenderingHooked;
        private double _phase;
        private double _currentWidth;
        private double _targetWidth;
        private double _widthVelocity;
        private double _currentHeight;
        private double _targetHeight;
        private double _heightVelocity;
        private double _micLevel;
        private int _pendingMicLevel;
        private bool _hideAfterShrink;
        private bool _hasActiveMorph;

        // Inner adaptive panels
        private readonly Grid _tapControlsPanel;
        private readonly Border _inputPanel;
        private readonly Border _inputFieldBorder;
        private readonly TextBox _inputBox;
        private readonly TextBlock _inputPlaceholder;
        private readonly Button _sendBtn;
        private readonly Path _sendIconPath;
        private readonly Border _outputPanel;
        private readonly StackPanel _outputContent;
        private readonly ScrollViewer _outputScroll;

        // Proactive alert panel
        private readonly Border _alertPanel;
        private readonly StackPanel _alertRoot;
        private readonly ScrollViewer _alertScroll;
        private readonly TextBlock _alertTitleText;
        private readonly TextBlock _alertBodyText;
        private readonly TextBlock _alertReasonText;
        private readonly TextBlock _alertFeedbackText;
        private readonly WrapPanel _alertSuggestedActionsPanel;
        private readonly StackPanel _alertActionsRow;
        private readonly Button _alertAckBtn;
        private readonly Button _alertSnoozeBtn;
        private readonly Button _alertDismissBtn;
        private AlertRecord _currentAlert;
        private bool _alertActionInFlight;

        private readonly DispatcherTimer _subtitleHideTimer;
        private readonly DispatcherTimer _copyFeedbackTimer;

        private bool _isMouseDown;
        private bool _isDragging;
        private Point _mouseDownScreenPos;
        private double _windowStartLeft;
        private double _windowStartTop;

        private SettingsWindow _openSettingsWindow;

        public event Action ExitRequested;
        public event Action StateOrConfigChanged;

        public BotConfig Config { get { return _config; } }
        public BotState CurrentState { get { return _state; } }

        public MainWindow(
            BotConfig config,
            string configPath,
            SpriteEngine spriteEngine,
            CloudAiClient aiClient,
            AuraVoiceClient voiceClient,
            AuraAlertClient alertClient,
            PcmMicStreamer micStreamer,
            PcmAudioPlayer audioPlayer)
        {
            _config = config;
            _configPath = configPath;
            _spriteEngine = spriteEngine;
            _aiClient = aiClient;
            _voiceClient = voiceClient;
            _alertClient = alertClient;
            _micStreamer = micStreamer;
            _audioPlayer = audioPlayer;
            _hotkey = new GlobalHotkey();
            _history = new List<ChatTurn>();
            _state = BotState.Idle;
            _surfaceMode = IslandSurfaceMode.Compact;
            _frameClock = Stopwatch.StartNew();

            _currentWidth = 104;
            _targetWidth = 104;
            _currentHeight = 32;
            _targetHeight = 32;

            Title = "HoodieBot";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            // Fixed window size prevents OS SetWindowPos/layered bitmap realloc on every animation frame.
            SizeToContent = SizeToContent.Manual;
            Width = WindowHostWidth;
            Height = WindowHostHeight;
            ShowActivated = false;
            Topmost = _config.AlwaysOnTop;
            ShowInTaskbar = _config.ShowInTaskbar;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            // Click-through container (Background = null lets clicks pass directly through transparent space)
            Grid root = new Grid
            {
                Background = null,
                Width = WindowHostWidth,
                Height = WindowHostHeight,
                Margin = new Thickness(0)
            };

            // Soft dark edge shadow (no double-ring halo on light or dark wallpapers)
            _shadowOuter = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8, 0, 0),
                BorderBrush = UiTheme.ShadowOuterBrush,
                BorderThickness = new Thickness(0, 0, 0, 2),
                CornerRadius = new CornerRadius(10),
                Background = null,
                IsHitTestVisible = true
            };

            _islandPill = new Border
            {
                Width = _currentWidth,
                Height = _currentHeight,
                Background = UiTheme.IslandBgGradient,
                BorderBrush = UiTheme.ShadowInnerBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9.5),
                Cursor = Cursors.Hand,
                ClipToBounds = true
            };

            // Inner 1px specular hairline (sits INSIDE the black body for crisp hardware-like finish)
            _islandInnerRim = new Border
            {
                BorderBrush = UiTheme.IslandRimGradient,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8.5)
            };

            _islandPill.MouseLeftButtonDown += OnIslandMouseLeftButtonDown;
            _islandPill.MouseMove += OnIslandMouseMove;
            _islandPill.MouseLeftButtonUp += OnIslandMouseLeftButtonUp;
            _islandPill.MouseRightButtonUp += OnIslandMouseRightButtonUp;
            _islandPill.MouseUp += OnIslandMouseUp;
            _islandPill.MouseEnter += delegate
            {
                if (_subtitleHideTimer.IsEnabled)
                {
                    _subtitleHideTimer.Stop();
                }
            };
            _islandPill.MouseLeave += delegate
            {
                if (_state == BotState.Idle && !_subtitleHideTimer.IsEnabled)
                {
                    if (_surfaceMode == IslandSurfaceMode.Output)
                    {
                        _subtitleHideTimer.Interval = TimeSpan.FromSeconds(4);
                        _subtitleHideTimer.Start();
                    }
                    else if (_surfaceMode == IslandSurfaceMode.Alert && _currentAlert != null && !_currentAlert.IsHighPriority)
                    {
                        _subtitleHideTimer.Interval = TimeSpan.FromSeconds(8);
                        _subtitleHideTimer.Start();
                    }
                }
            };

            Grid capsuleLayout = new Grid();
            capsuleLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            capsuleLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            capsuleLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });

            // Minimal header row (used for Compact, Listening, Thinking, Talking, and Output)
            _headerRow = new Grid
            {
                Height = 32,
                Margin = new Thickness(12, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftCluster = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(leftCluster, 0);

            _bars = new Rectangle[BarCount];
            _barBrushes = new SolidColorBrush[BarCount];
            _barHeights = new double[BarCount];
            _barEnvelopes = new double[BarCount];

            _spectrumHost = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Height = 18
            };

            double center = (BarCount - 1) / 2.0;
            for (int i = 0; i < BarCount; i++)
            {
                double dist = Math.Abs(i - center) / center;
                _barEnvelopes[i] = 0.40 + 0.60 * Math.Cos(dist * Math.PI * 0.45);
                _barHeights[i] = 3.0 + 3.8 * _barEnvelopes[i];

                SolidColorBrush brush = new SolidColorBrush(UiTheme.IdleBarColor);
                _barBrushes[i] = brush;

                Rectangle bar = new Rectangle
                {
                    Width = 2.4,
                    Height = _barHeights[i],
                    RadiusX = 1.2,
                    RadiusY = 1.2,
                    Margin = new Thickness(1.6, 0, 1.6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Fill = brush
                };
                _bars[i] = bar;
                _spectrumHost.Children.Add(bar);
            }
            leftCluster.Children.Add(_spectrumHost);

            _alertPriorityDot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Fill = UiTheme.ListeningBrush,
                Visibility = Visibility.Collapsed
            };
            leftCluster.Children.Add(_alertPriorityDot);

            _statusLabel = new TextBlock
            {
                Text = string.Empty,
                FontFamily = UiTheme.DisplayFont,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = UiTheme.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Visibility = Visibility.Collapsed
            };
            leftCluster.Children.Add(_statusLabel);
            _headerRow.Children.Add(leftCluster);

            // Minimal right-aligned actions in Output mode (Copy when available + Dismiss)
            _outputHeaderActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            Grid.SetColumn(_outputHeaderActions, 1);

            _copyBtn = UiTheme.CreateIconActionButton(
                "M 4 4 L 4 2 A 1 1 0 0 1 5 1 L 11 1 A 1 1 0 0 1 12 2 L 12 8 A 1 1 0 0 1 11 9 L 9 9 M 2 4 L 8 4 A 1 1 0 0 1 9 5 L 9 11 A 1 1 0 0 1 8 12 L 2 12 A 1 1 0 0 1 1 11 L 1 5 A 1 1 0 0 1 2 4 Z",
                11, 11,
                "Copy",
                OnCopyClicked,
                out _copyIconPath);
            _copyBtn.Width = 22;
            _copyBtn.Height = 22;
            _copyBtn.Margin = new Thickness(2, 0, 0, 0);
            _outputHeaderActions.Children.Add(_copyBtn);

            Path closeIcon;
            Button closeBtn = UiTheme.CreateIconActionButton(
                "M 3 3 L 11 11 M 11 3 L 3 11",
                9.5, 9.5,
                "Close (Esc)",
                delegate { BeginHideAnimation(); },
                out closeIcon);
            closeBtn.Width = 22;
            closeBtn.Height = 22;
            closeBtn.Margin = new Thickness(2, 0, 0, 0);
            _outputHeaderActions.Children.Add(closeBtn);

            _headerRow.Children.Add(_outputHeaderActions);
            Grid.SetRow(_headerRow, 0);
            capsuleLayout.Children.Add(_headerRow);

            // Hairline divider under Output header
            _headerDivider = new Border
            {
                Height = 1,
                Background = UiTheme.DividerBrush,
                Margin = new Thickness(14, 0, 14, 6),
                Visibility = Visibility.Collapsed
            };
            Grid.SetRow(_headerDivider, 1);
            capsuleLayout.Children.Add(_headerDivider);

            // Content slot (Row 2)
            Grid contentSlot = new Grid();
            Grid.SetRow(contentSlot, 2);

            // A. Single-row minimal action strip (no extra header, no icons, no cards)
            _tapControlsPanel = new Grid
            {
                Margin = new Thickness(6, 5, 6, 5),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            for (int c = 0; c < 4; c++)
            {
                _tapControlsPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            string voiceKey = GlobalHotkey.FormatHotkey(_config.HotkeyModifiers, _config.HotkeyVirtualKey);
            string typeKey = GlobalHotkey.FormatHotkey(_config.TypeHotkeyModifiers, _config.TypeHotkeyVirtualKey);

            Button micBtn = MakeInlineActionButton(
                "Voice",
                string.IsNullOrEmpty(voiceKey) ? "Realtime voice" : ("Voice (" + voiceKey + ")"),
                UiTheme.ListeningBrush,
                delegate { ToggleVoiceSession(); });
            Grid.SetColumn(micBtn, 0);
            _tapControlsPanel.Children.Add(micBtn);

            Button typeBtn = MakeInlineActionButton(
                "Ask",
                string.IsNullOrEmpty(typeKey) ? "Ask HoodieBot" : ("Ask (" + typeKey + ")"),
                UiTheme.TextPrimaryBrush,
                delegate { ShowTextInput(); });
            Grid.SetColumn(typeBtn, 1);
            _tapControlsPanel.Children.Add(typeBtn);

            Button clearBtn = MakeInlineActionButton(
                "Clear",
                "Clear conversation",
                UiTheme.DangerBrush,
                delegate
                {
                    _history.Clear();
                    _aiClient.ResetSession();
                    _lastRawReply = string.Empty;
                    ShowSubtitle("Cleared.", 2);
                });
            Grid.SetColumn(clearBtn, 2);
            _tapControlsPanel.Children.Add(clearBtn);

            Button settingsBtn = MakeInlineActionButton(
                "Settings",
                "Settings",
                UiTheme.TextPrimaryBrush,
                delegate
                {
                    BeginHideAnimation();
                    OpenSettings();
                });
            Grid.SetColumn(settingsBtn, 3);
            _tapControlsPanel.Children.Add(settingsBtn);

            contentSlot.Children.Add(_tapControlsPanel);

            // B. Direct single-row command input (no redundant header)
            _inputPanel = new Border
            {
                Margin = new Thickness(12, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };

            _inputFieldBorder = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0)
            };

            Grid inputGrid = new Grid();
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid textBoxHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(textBoxHost, 0);

            _inputPlaceholder = new TextBlock
            {
                Text = "Ask anything…",
                Foreground = UiTheme.TextMutedBrush,
                FontFamily = UiTheme.SansFont,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };

            _inputBox = new TextBox
            {
                Background = Brushes.Transparent,
                Foreground = UiTheme.TextPrimaryBrush,
                CaretBrush = UiTheme.TextPrimaryBrush,
                SelectionBrush = UiTheme.AccentSoftBrush,
                BorderThickness = new Thickness(0),
                FontFamily = UiTheme.SansFont,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0, 2, 8, 2)
            };
            _inputBox.KeyDown += OnInputBoxKeyDown;
            _inputBox.TextChanged += delegate
            {
                bool empty = string.IsNullOrWhiteSpace(_inputBox.Text);
                _inputPlaceholder.Visibility = string.IsNullOrEmpty(_inputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                _sendBtn.IsEnabled = !empty;
                _sendBtn.Background = empty ? (Brush)UiTheme.SendDisabledBgBrush : UiTheme.AccentGradient;
                _sendIconPath.Stroke = empty ? UiTheme.SendDisabledInkBrush : UiTheme.AccentInkBrush;
            };

            textBoxHost.Children.Add(_inputPlaceholder);
            textBoxHost.Children.Add(_inputBox);

            _sendBtn = CreateSendButton(out _sendIconPath);
            _sendBtn.IsEnabled = false;
            _sendBtn.Background = UiTheme.SendDisabledBgBrush;
            _sendIconPath.Stroke = UiTheme.SendDisabledInkBrush;
            _sendBtn.Click += delegate { SubmitTypedInput(); };
            Grid.SetColumn(_sendBtn, 1);

            inputGrid.Children.Add(textBoxHost);
            inputGrid.Children.Add(_sendBtn);
            _inputFieldBorder.Child = inputGrid;
            _inputPanel.Child = _inputFieldBorder;
            contentSlot.Children.Add(_inputPanel);

            // C. Clean high-contrast output panel
            _outputPanel = new Border
            {
                Margin = new Thickness(14, 0, 12, 12),
                VerticalAlignment = VerticalAlignment.Top,
                Visibility = Visibility.Collapsed
            };

            // Prevent accidental dismiss when clicking/scrolling inside output text
            _outputPanel.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            _outputPanel.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };

            _outputContent = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            _outputScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = MaxOutputHeight,
                Focusable = false,
                Content = _outputContent
            };
            UiTheme.ApplyMinimalScrollViewer(_outputScroll);
            _outputPanel.Child = _outputScroll;
            contentSlot.Children.Add(_outputPanel);

            // D. Proactive alert notification panel
            _alertPanel = new Border
            {
                Margin = new Thickness(14, 0, 12, 12),
                VerticalAlignment = VerticalAlignment.Top,
                Visibility = Visibility.Collapsed
            };
            _alertPanel.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            _alertPanel.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };

            _alertRoot = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            StackPanel alertTextStack = new StackPanel { Orientation = Orientation.Vertical };

            _alertTitleText = new TextBlock
            {
                FontFamily = UiTheme.DisplayFont,
                FontSize = 13.4,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextPrimaryBrush,
                TextWrapping = TextWrapping.Wrap
            };
            alertTextStack.Children.Add(_alertTitleText);

            _alertBodyText = new TextBlock
            {
                FontFamily = UiTheme.SansFont,
                FontSize = 12.1,
                LineHeight = 17.5,
                Foreground = UiTheme.BodyTextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            alertTextStack.Children.Add(_alertBodyText);

            _alertReasonText = new TextBlock
            {
                FontFamily = UiTheme.SmallFont,
                FontSize = 10.8,
                Foreground = UiTheme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0),
                Visibility = Visibility.Collapsed
            };
            alertTextStack.Children.Add(_alertReasonText);

            _alertFeedbackText = new TextBlock
            {
                FontFamily = UiTheme.SmallFont,
                FontSize = 11.0,
                Foreground = UiTheme.WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            alertTextStack.Children.Add(_alertFeedbackText);

            _alertScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 176,
                Focusable = false,
                Content = alertTextStack
            };
            UiTheme.ApplyMinimalScrollViewer(_alertScroll);
            _alertRoot.Children.Add(_alertScroll);

            _alertSuggestedActionsPanel = new WrapPanel
            {
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _alertRoot.Children.Add(_alertSuggestedActionsPanel);

            _alertActionsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 10, 0, 0)
            };

            _alertAckBtn = UiTheme.CreatePrimaryButton("Acknowledge", OnAlertAckClicked);
            _alertAckBtn.Padding = new Thickness(12, 5, 12, 5);
            _alertAckBtn.FontSize = 11.6;
            _alertAckBtn.Focusable = false;
            _alertActionsRow.Children.Add(_alertAckBtn);

            _alertSnoozeBtn = UiTheme.CreateSecondaryButton("Snooze 30m", OnAlertSnoozeClicked);
            _alertSnoozeBtn.Padding = new Thickness(10, 5, 10, 5);
            _alertSnoozeBtn.FontSize = 11.4;
            _alertSnoozeBtn.Margin = new Thickness(6, 0, 0, 0);
            _alertSnoozeBtn.Focusable = false;
            _alertActionsRow.Children.Add(_alertSnoozeBtn);

            _alertDismissBtn = UiTheme.CreateSecondaryButton("Dismiss", OnAlertDismissClicked);
            _alertDismissBtn.Padding = new Thickness(10, 5, 10, 5);
            _alertDismissBtn.FontSize = 11.4;
            _alertDismissBtn.Margin = new Thickness(6, 0, 0, 0);
            _alertDismissBtn.Focusable = false;
            _alertActionsRow.Children.Add(_alertDismissBtn);

            _alertRoot.Children.Add(_alertActionsRow);
            _alertPanel.Child = _alertRoot;
            contentSlot.Children.Add(_alertPanel);

            capsuleLayout.Children.Add(contentSlot);
            _islandInnerRim.Child = capsuleLayout;
            _islandPill.Child = _islandInnerRim;
            _shadowOuter.Child = _islandPill;
            root.Children.Add(_shadowOuter);

            Content = root;

            // Timers (only used for one-shot auto-hide & copy icon confirmation)
            _subtitleHideTimer = new DispatcherTimer(DispatcherPriority.Normal);
            _subtitleHideTimer.Interval = TimeSpan.FromSeconds(4);
            _subtitleHideTimer.Tick += delegate
            {
                _subtitleHideTimer.Stop();
                if (_state == BotState.Idle)
                {
                    BeginHideAnimation();
                }
            };

            _copyFeedbackTimer = new DispatcherTimer(DispatcherPriority.Normal);
            _copyFeedbackTimer.Interval = TimeSpan.FromMilliseconds(1200);
            _copyFeedbackTimer.Tick += delegate
            {
                _copyFeedbackTimer.Stop();
                if (_copyIconPath != null) _copyIconPath.Stroke = UiTheme.TextSecondaryBrush;
            };

            // Wire AURA realtime voice streaming (zero local STT/TTS)
            _micStreamer.ChunkReady += _voiceClient.SendAudioChunkFireAndForget;
            _micStreamer.AudioLevelChanged += OnMicLevelChanged;
            _audioPlayer.PlaybackIdle += OnAudioPlaybackIdle;
            _audioPlayer.PlaybackError += OnVoiceErrorOccurred;

            _voiceClient.Ready += OnVoiceReady;
            _voiceClient.AudioChunkReceived += OnVoiceAudioChunkReceived;
            _voiceClient.TranscriptPartial += OnVoiceTranscriptPartial;
            _voiceClient.TranscriptFinal += OnVoiceTranscriptFinal;
            _voiceClient.TextDelta += OnVoiceTextDelta;
            _voiceClient.ToolCallStarted += OnVoiceToolCallStarted;
            _voiceClient.ReplyDone += OnVoiceReplyDone;
            _voiceClient.Interrupted += OnVoiceInterrupted;
            _voiceClient.ErrorOccurred += OnVoiceErrorOccurred;
            _voiceClient.Disconnected += OnVoiceDisconnected;

            if (_alertClient != null)
            {
                _alertClient.LiveAlertReceived += OnLiveAlertReceived;
                _alertClient.AlertUpdated += OnAlertUpdatedFromClient;
            }

            Deactivated += delegate
            {
                if (_surfaceMode == IslandSurfaceMode.TapExpanded || _surfaceMode == IslandSurfaceMode.Input)
                {
                    BeginHideAnimation();
                }
            };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    if (_voiceSessionActive || _pushToTalkActive || _state == BotState.Talking || _state == BotState.Listening)
                    {
                        StopVoiceSession();
                    }
                    else if (_state == BotState.Thinking && _apiCts != null)
                    {
                        _apiCts.Cancel();
                    }
                    BeginHideAnimation();
                    e.Handled = true;
                }
            };

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;
        }

        public void InitializeHidden()
        {
            new WindowInteropHelper(this).EnsureHandle();
            PositionWindowSafely();
            Visibility = Visibility.Hidden;
            if (_alertClient != null)
            {
                _alertClient.Start(_config);
            }
        }

        private void StartRenderLoop()
        {
            if (_isRenderingHooked) return;
            _isRenderingHooked = true;
            _lastFrameTicks = _frameClock.ElapsedTicks;
            CompositionTarget.Rendering += OnRenderFrame;
        }

        private void StopRenderLoop()
        {
            if (!_isRenderingHooked) return;
            _isRenderingHooked = false;
            CompositionTarget.Rendering -= OnRenderFrame;
        }

        private void EnsureVisibleForDock()
        {
            _hideAfterShrink = false;
            PositionWindowSafely();
            if (Visibility != Visibility.Visible)
            {
                // Start near target size with slight velocity for organic Dynamic Island pop-in
                _currentWidth = Math.Max(98, _targetWidth * 0.84);
                _currentHeight = Math.Max(28, _targetHeight * 0.84);
                _widthVelocity = 0.0;
                _heightVelocity = 0.0;
                ApplyPillDimensions(_currentWidth, _currentHeight);
                Show();
                WindowState = WindowState.Normal;
                if (StateOrConfigChanged != null) StateOrConfigChanged();
            }
            StartRenderLoop();
        }

        private void BeginHideAnimation()
        {
            _subtitleHideTimer.Stop();
            _hideAfterShrink = true;
            _hasActiveMorph = true;
            _widthVelocity = 0.0;
            _heightVelocity = 0.0;
            _surfaceMode = IslandSurfaceMode.Compact;
            _tapControlsPanel.Visibility = Visibility.Collapsed;
            _inputPanel.Visibility = Visibility.Collapsed;
            _outputPanel.Visibility = Visibility.Collapsed;
            _alertPanel.Visibility = Visibility.Collapsed;
            _alertPriorityDot.Visibility = Visibility.Collapsed;
            _headerDivider.Visibility = Visibility.Collapsed;
            _outputHeaderActions.Visibility = Visibility.Collapsed;
            _statusLabel.Visibility = Visibility.Collapsed;
            _targetWidth = 90;
            _targetHeight = 24;
            StartRenderLoop();
        }

        private void ApplyPillDimensions(double w, double h)
        {
            double clampedW = Math.Max(70, w);
            double clampedH = Math.Max(24, h);
            _islandPill.Width = clampedW;
            _islandPill.Height = clampedH;

            // Round corners, but restrained — clean rounded-rect silhouette rather than full capsule pill
            double radius = Math.Min(13.0, Math.Max(9.0, clampedH * 0.28));
            _islandPill.CornerRadius = new CornerRadius(radius);
            _islandInnerRim.CornerRadius = new CornerRadius(Math.Max(7.0, radius - 1.0));
            _shadowOuter.CornerRadius = new CornerRadius(radius + 1.0);
        }

        private static Button MakeInlineActionButton(
            string labelText,
            string tooltip,
            Brush hoverForeground,
            RoutedEventHandler onClick)
        {
            TextBlock label = new TextBlock
            {
                Text = labelText,
                FontFamily = UiTheme.SansFont,
                FontSize = 12.2,
                FontWeight = FontWeights.Medium,
                Foreground = UiTheme.TextSecondaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Border hitArea = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(8),
                Height = 32,
                Margin = new Thickness(1, 0, 1, 0),
                Child = label
            };

            Button btn = new Button
            {
                Content = hitArea,
                ToolTip = tooltip,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Focusable = false
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            tpl.VisualTree = cp;
            tpl.Seal();
            btn.Template = tpl;

            Brush accent = hoverForeground ?? UiTheme.TextPrimaryBrush;
            btn.MouseEnter += delegate
            {
                hitArea.Background = UiTheme.SubtleItemHoverBrush;
                label.Foreground = accent;
            };
            btn.MouseLeave += delegate
            {
                hitArea.Background = Brushes.Transparent;
                label.Foreground = UiTheme.TextSecondaryBrush;
            };
            btn.PreviewMouseLeftButtonDown += delegate
            {
                hitArea.Background = UiTheme.SubtleItemPressedBrush;
            };
            btn.PreviewMouseLeftButtonUp += delegate
            {
                hitArea.Background = btn.IsMouseOver ? UiTheme.SubtleItemHoverBrush : Brushes.Transparent;
            };
            btn.Click += onClick;
            return btn;
        }

        private static Button CreateSendButton(out Path iconPath)
        {
            iconPath = UiTheme.CreateIcon("M 6 10.5 L 6 1.5 M 2.5 5 L 6 1.5 L 9.5 5", 11, 11, UiTheme.AccentInkBrush, 2.0);
            Button btn = new Button
            {
                Content = iconPath,
                Width = 26,
                Height = 26,
                Background = UiTheme.AccentGradient,
                Cursor = Cursors.Hand,
                ToolTip = "Send (Enter)"
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border), "bd");
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7.5));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            tpl.VisualTree = border;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.AccentHoverBrush, "bd"));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.AccentPressedBrush, "bd"));
            tpl.Triggers.Add(pressed);

            tpl.Seal();
            btn.Template = tpl;
            return btn;
        }

        private void OnCopyClicked(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (string.IsNullOrEmpty(_lastRawReply)) return;
            try
            {
                Clipboard.SetText(DirectiveParser.FormatForClipboard(_lastRawReply));
                if (_copyIconPath != null) _copyIconPath.Stroke = UiTheme.TalkingBrush;
                _copyFeedbackTimer.Stop();
                _copyFeedbackTimer.Start();
            }
            catch
            {
                // Clipboard can occasionally be locked by another process; ignore gracefully.
            }
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            RegisterConfiguredHotkey();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            PositionWindowSafely();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _subtitleHideTimer.Stop();
            _copyFeedbackTimer.Stop();
            StopRenderLoop();
            if (_alertClient != null)
            {
                _alertClient.LiveAlertReceived -= OnLiveAlertReceived;
                _alertClient.AlertUpdated -= OnAlertUpdatedFromClient;
                _alertClient.Stop();
            }
            _micStreamer.Stop();
            _audioPlayer.Flush();
            _hotkey.Dispose();
        }

        private void RegisterConfiguredHotkey()
        {
            _hotkey.Attach(this);
            _hotkey.RegisterPushToTalk(
                0xB071,
                _config.HotkeyModifiers,
                _config.HotkeyVirtualKey,
                OnPushToTalkPressed,
                OnPushToTalkReleased);

            if (_config.TypeHotkeyVirtualKey > 0 &&
                !(_config.TypeHotkeyVirtualKey == _config.HotkeyVirtualKey &&
                  _config.TypeHotkeyModifiers == _config.HotkeyModifiers))
            {
                _hotkey.Register(0xB072, _config.TypeHotkeyModifiers, _config.TypeHotkeyVirtualKey, OnTypeHotkeyPressed);
            }
            else
            {
                _hotkey.Unregister(0xB072);
            }
        }

        private void OnPushToTalkPressed()
        {
            if (_pushToTalkActive) return;
            _pushToTalkActive = true;
            StartVoiceSessionAsync(true);
        }

        private void OnPushToTalkReleased()
        {
            if (!_pushToTalkActive) return;
            _pushToTalkActive = false;
            _micStreamer.Stop();

            if (_voiceClient.IsReady)
            {
                Task unused = _voiceClient.SendCommitAsync();
                SetBotState(BotState.Thinking);
            }
            else if (!_voiceSessionActive)
            {
                _state = BotState.Idle;
                BeginHideAnimation();
            }
        }

        private void OnTypeHotkeyPressed()
        {
            ToggleTextInput();
        }

        private void PositionWindowSafely()
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            if (!double.IsNaN(_config.WindowLeft) && !double.IsNaN(_config.WindowTop) &&
                !(_config.WindowLeft == -1 && _config.WindowTop == -1) &&
                _config.WindowLeft >= vLeft - 20 && _config.WindowLeft <= vRight - 50 &&
                _config.WindowTop >= vTop - 20 && _config.WindowTop <= vBottom - 50)
            {
                Left = _config.WindowLeft;
                Top = _config.WindowTop;
            }
            else
            {
                ResetPositionToCorner();
            }
        }

        private void ResetPositionToCorner()
        {
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Left + (workArea.Width - WindowHostWidth) / 2.0;
            Top = workArea.Top + 4;
            _config.WindowLeft = Left;
            _config.WindowTop = Top;
            ConfigStore.SaveConfig(_configPath, _config);
        }

        private void OnIslandMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isMouseDown = true;
            _isDragging = false;
            _mouseDownScreenPos = PointToScreen(e.GetPosition(this));
            _windowStartLeft = Left;
            _windowStartTop = Top;
            _islandPill.CaptureMouse();
            e.Handled = true;
        }

        private void OnIslandMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isMouseDown) return;

            Point currentScreen = PointToScreen(e.GetPosition(this));
            double dx = currentScreen.X - _mouseDownScreenPos.X;
            double dy = currentScreen.Y - _mouseDownScreenPos.Y;

            if (!_isDragging && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5))
            {
                _isDragging = true;
            }

            if (_isDragging)
            {
                Left = _windowStartLeft + dx;
                Top = _windowStartTop + dy;
            }
        }

        private void OnIslandMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isMouseDown) return;
            _isMouseDown = false;
            _islandPill.ReleaseMouseCapture();

            if (_isDragging)
            {
                _isDragging = false;
                _config.WindowLeft = Left;
                _config.WindowTop = Top;
                ConfigStore.SaveConfig(_configPath, _config);
            }
            else
            {
                OnIslandTapped();
            }
            e.Handled = true;
        }

        private void OnIslandTapped()
        {
            if (_state == BotState.Talking)
            {
                InterruptVoiceOutput();
                return;
            }

            if (_state == BotState.Listening || _voiceSessionActive)
            {
                StopVoiceSession();
                BeginHideAnimation();
                return;
            }

            if (_state == BotState.Thinking)
            {
                if (_apiCts != null) _apiCts.Cancel();
                StopVoiceSession();
                _state = BotState.Idle;
                BeginHideAnimation();
                return;
            }

            if (_surfaceMode == IslandSurfaceMode.TapExpanded ||
                _surfaceMode == IslandSurfaceMode.Output ||
                _surfaceMode == IslandSurfaceMode.Input ||
                _surfaceMode == IslandSurfaceMode.Alert)
            {
                BeginHideAnimation();
            }
            else
            {
                SetSurfaceMode(IslandSurfaceMode.TapExpanded);
                EnsureVisibleForDock();
                Activate();
            }
        }

        private void OnIslandMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            ContextMenu menu = BuildContextMenu();
            menu.PlacementTarget = _islandPill;
            menu.IsOpen = true;
            e.Handled = true;
        }

        private void OnIslandMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                ToggleTextInput();
                e.Handled = true;
            }
        }

        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = UiTheme.CreateGlassContextMenu();

            string voiceHotkey = GlobalHotkey.FormatHotkey(_config.HotkeyModifiers, _config.HotkeyVirtualKey);
            string voiceHeader = (_voiceSessionActive || _state == BotState.Listening)
                ? "Stop Voice"
                : (_state == BotState.Talking ? "Interrupt & Listen" : string.Format("Voice  ({0})", voiceHotkey));
            menu.Items.Add(UiTheme.CreateGlassMenuItem(voiceHeader, delegate { ToggleVoiceSession(); }, false));

            string typeHotkey = GlobalHotkey.FormatHotkey(_config.TypeHotkeyModifiers, _config.TypeHotkeyVirtualKey);
            string typeHeader = _surfaceMode == IslandSurfaceMode.Input
                ? "Hide Input"
                : (string.IsNullOrEmpty(typeHotkey) ? "Ask HoodieBot" : string.Format("Ask HoodieBot  ({0})", typeHotkey));
            menu.Items.Add(UiTheme.CreateGlassMenuItem(typeHeader, delegate { ToggleTextInput(); }, false));

            if (_alertClient != null)
            {
                List<AlertRecord> activeAlerts = _alertClient.GetActiveAlerts();
                if (activeAlerts.Count > 0)
                {
                    string alertHeader = string.Format("View Latest Alert  ({0})", activeAlerts.Count);
                    AlertRecord latest = activeAlerts[0];
                    menu.Items.Add(UiTheme.CreateGlassMenuItem(alertHeader, delegate { ShowAlertInIsland(latest, true); }, false));
                }
            }

            menu.Items.Add(UiTheme.CreateGlassSeparator());
            menu.Items.Add(UiTheme.CreateGlassMenuItem("Clear Conversation", delegate
            {
                _history.Clear();
                _aiClient.ResetSession();
                _lastRawReply = string.Empty;
                ShowSubtitle("Conversation cleared.", 2);
            }, false));
            menu.Items.Add(UiTheme.CreateGlassMenuItem("Center at Top", delegate { ResetPositionToCorner(); }, false));
            menu.Items.Add(UiTheme.CreateGlassMenuItem("Settings…", delegate { OpenSettings(); }, false));
            menu.Items.Add(UiTheme.CreateGlassSeparator());
            menu.Items.Add(UiTheme.CreateGlassMenuItem("Hide to Tray", delegate { HideToTray(); }, false));
            menu.Items.Add(UiTheme.CreateGlassMenuItem("Exit", delegate
            {
                if (ExitRequested != null) ExitRequested();
            }, true));

            return menu;
        }

        public void ToggleVoiceSession()
        {
            if (_state == BotState.Talking)
            {
                InterruptVoiceOutput();
                if (!_voiceSessionActive)
                {
                    StartVoiceSessionAsync(false);
                }
                return;
            }

            if (_voiceSessionActive || _state == BotState.Listening)
            {
                StopVoiceSession();
                BeginHideAnimation();
            }
            else
            {
                StartVoiceSessionAsync(false);
            }
        }

        private async void StartVoiceSessionAsync(bool pushToTalk)
        {
            _subtitleHideTimer.Stop();
            if (_state == BotState.Talking)
            {
                InterruptVoiceOutput();
            }
            if (_apiCts != null)
            {
                _apiCts.Cancel();
            }

            _voiceSessionActive = !pushToTalk;
            _voiceReplyDone = false;
            _streamingReply.Clear();
            Interlocked.Exchange(ref _audioTalkingSignaled, 0);
            Interlocked.Exchange(ref _pendingMicLevel, 20);
            _micLevel = 0.22;

            SetSurfaceMode(IslandSurfaceMode.Listening);
            _statusLabel.Text = _voiceClient.IsReady ? "Listening" : "Connecting";
            EnsureVisibleForDock();

            // Start local mic capture right away so the waveform responds immediately; chunks flow once AURA sends "ready".
            string micErr;
            if (!_micStreamer.Start(out micErr))
            {
                _voiceSessionActive = false;
                _pushToTalkActive = false;
                SetBotState(BotState.Idle);
                ShowSubtitle(micErr, 4);
                return;
            }

            if (_voiceClient.IsConnected)
            {
                if (_voiceClient.IsReady)
                {
                    _statusLabel.Text = "Listening";
                }
                return;
            }

            if (_voiceCts != null)
            {
                _voiceCts.Cancel();
                _voiceCts.Dispose();
            }
            _voiceCts = new CancellationTokenSource();
            CancellationToken ct = _voiceCts.Token;

            try
            {
                await _voiceClient.ConnectAsync(_config, ct);
                if (ct.IsCancellationRequested)
                {
                    _micStreamer.Stop();
                    return;
                }
                if (pushToTalk && !_pushToTalkActive)
                {
                    _micStreamer.Stop();
                    await _voiceClient.SendCommitAsync();
                }
            }
            catch (OperationCanceledException)
            {
                _micStreamer.Stop();
            }
            catch (Exception ex)
            {
                _micStreamer.Stop();
                _voiceSessionActive = false;
                _pushToTalkActive = false;
                SetBotState(BotState.Idle);
                ShowSubtitle(ex.Message, 5);
            }
        }

        private void InterruptVoiceOutput()
        {
            _audioPlayer.Flush();
            Interlocked.Exchange(ref _audioTalkingSignaled, 0);
            Task unused = _voiceClient.SendInterruptAsync();
            if (_voiceSessionActive)
            {
                SetBotState(BotState.Listening);
            }
            else
            {
                SetBotState(BotState.Idle);
            }
        }

        private void StopVoiceSession()
        {
            _voiceSessionActive = false;
            _pushToTalkActive = false;
            _voiceReplyDone = false;
            Interlocked.Exchange(ref _audioTalkingSignaled, 0);
            if (_voiceCts != null)
            {
                _voiceCts.Cancel();
                _voiceCts.Dispose();
                _voiceCts = null;
            }
            _micStreamer.Stop();
            _audioPlayer.Flush();
            Task unused = _voiceClient.DisconnectAsync();
            _state = BotState.Idle;
        }

        private void OnMicLevelChanged(int level)
        {
            Interlocked.Exchange(ref _pendingMicLevel, level);
        }

        private void OnVoiceAudioChunkReceived(byte[] pcm24k)
        {
            // Direct low-latency enqueue off the UI thread
            _audioPlayer.Enqueue(pcm24k);
            if (Interlocked.Exchange(ref _audioTalkingSignaled, 1) == 0)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_state != BotState.Talking)
                    {
                        SetBotState(BotState.Talking);
                    }
                }));
            }
        }

        private void OnAudioPlaybackIdle()
        {
            Interlocked.Exchange(ref _audioTalkingSignaled, 0);
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_state == BotState.Talking && (_voiceReplyDone || !_voiceClient.IsConnected))
                {
                    if (_voiceSessionActive && _micStreamer.IsRunning)
                    {
                        SetBotState(BotState.Listening);
                    }
                    else
                    {
                        SetBotState(BotState.Idle);
                        _subtitleHideTimer.Interval = TimeSpan.FromSeconds(4);
                        _subtitleHideTimer.Start();
                    }
                }
            }));
        }

        private void OnVoiceReady()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_micStreamer.IsRunning || _voiceSessionActive || _pushToTalkActive)
                {
                    _state = BotState.Listening;
                    SetSurfaceMode(IslandSurfaceMode.Listening);
                    _statusLabel.Text = "Listening";
                }
            }));
        }

        private void OnVoiceTranscriptPartial(string partial)
        {
            if (string.IsNullOrWhiteSpace(partial)) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_state == BotState.Listening || _surfaceMode == IslandSurfaceMode.Listening)
                {
                    ShowStreamingText(partial, "Listening", UiTheme.ListeningBrush, false);
                }
            }));
        }

        private void OnVoiceTranscriptFinal(string finalText)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _voiceReplyDone = false;
                _streamingReply.Clear();
                if (!string.IsNullOrWhiteSpace(finalText))
                {
                    ShowStreamingText(finalText, "Thinking", UiTheme.AccentBrush, false);
                }
                SetBotState(BotState.Thinking);
            }));
        }

        private void OnVoiceToolCallStarted(string toolName)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _statusLabel.Text = string.IsNullOrEmpty(toolName) ? "Running tool" : ("Running " + toolName);
                _statusLabel.Foreground = UiTheme.AccentBrush;
                _statusLabel.Visibility = Visibility.Visible;
            }));
        }

        private void OnVoiceTextDelta(string delta)
        {
            if (string.IsNullOrEmpty(delta)) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _streamingReply.Append(delta);
                string text = _streamingReply.ToString();
                string label = (_state == BotState.Talking) ? "Speaking" : "Response";
                Brush color = (_state == BotState.Talking) ? UiTheme.TalkingBrush : UiTheme.TextSecondaryBrush;
                ShowStreamingText(text, label, color, true);
            }));
        }

        private void OnVoiceReplyDone(string finalText)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _voiceReplyDone = true;
                string full = !string.IsNullOrWhiteSpace(finalText) ? finalText : _streamingReply.ToString();
                if (!string.IsNullOrWhiteSpace(full))
                {
                    _lastRawReply = full;
                    string label = _audioPlayer.IsPlaying ? "Speaking" : "Response";
                    Brush color = _audioPlayer.IsPlaying ? UiTheme.TalkingBrush : UiTheme.TextMutedBrush;
                    ShowStreamingText(full, label, color, true);
                }
                if (!_audioPlayer.IsPlaying)
                {
                    Interlocked.Exchange(ref _audioTalkingSignaled, 0);
                    if (_voiceSessionActive && _micStreamer.IsRunning)
                    {
                        SetBotState(BotState.Listening);
                    }
                    else
                    {
                        SetBotState(BotState.Idle);
                        _subtitleHideTimer.Interval = TimeSpan.FromSeconds(5);
                        _subtitleHideTimer.Start();
                    }
                }
            }));
        }

        private void OnVoiceInterrupted()
        {
            _audioPlayer.Flush();
            Interlocked.Exchange(ref _audioTalkingSignaled, 0);
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _voiceReplyDone = true;
                if (_voiceSessionActive && _micStreamer.IsRunning)
                {
                    SetBotState(BotState.Listening);
                }
                else
                {
                    SetBotState(BotState.Idle);
                }
            }));
        }

        private void OnVoiceErrorOccurred(string error)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!string.IsNullOrWhiteSpace(error))
                {
                    _micStreamer.Stop();
                    _voiceSessionActive = false;
                    _pushToTalkActive = false;
                    SetBotState(BotState.Idle);
                    ShowSubtitle(error, 5);
                }
            }));
        }

        private void OnVoiceDisconnected()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _micStreamer.Stop();
                _voiceSessionActive = false;
                _pushToTalkActive = false;
                if (_state == BotState.Listening)
                {
                    SetBotState(BotState.Idle);
                }
            }));
        }

        private void MeasureAndSetOutputTarget()
        {
            _outputContent.Measure(new Size(MaxContentWidth, double.PositiveInfinity));
            double desiredW = Math.Min(MaxContentWidth, Math.Max(192.0, Math.Ceiling(_outputContent.DesiredSize.Width)));
            double contentH = Math.Min(MaxOutputHeight, Math.Max(20.0, Math.Ceiling(_outputContent.DesiredSize.Height)));

            _targetWidth = Math.Max(268.0, desiredW + 42.0);
            _targetHeight = 42.0 + contentH + 18.0;
        }

        private void ShowStreamingText(string text, string statusLabel, Brush statusBrush, bool enableCopy)
        {
            _subtitleHideTimer.Stop();
            _lastRawReply = enableCopy ? text : string.Empty;
            MarkdownRenderer.Render(_outputContent, text);
            _outputScroll.ScrollToEnd();
            MeasureAndSetOutputTarget();

            _statusLabel.Text = statusLabel;
            _statusLabel.Foreground = statusBrush;
            _statusLabel.Visibility = Visibility.Visible;

            if (_surfaceMode != IslandSurfaceMode.Output)
            {
                SetSurfaceMode(IslandSurfaceMode.Output);
            }
            else
            {
                _copyBtn.Visibility = enableCopy && !string.IsNullOrEmpty(_lastRawReply) ? Visibility.Visible : Visibility.Collapsed;
                StartRenderLoop();
            }
            EnsureVisibleForDock();
        }

        public void ToggleTextInput()
        {
            if (Visibility == Visibility.Visible && _surfaceMode == IslandSurfaceMode.Input)
            {
                BeginHideAnimation();
            }
            else
            {
                ShowTextInput();
            }
        }

        private void ShowTextInput()
        {
            _subtitleHideTimer.Stop();
            SetSurfaceMode(IslandSurfaceMode.Input);
            EnsureVisibleForDock();
            Activate();
            _inputBox.Focus();
        }

        private void OnInputBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                SubmitTypedInput();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                BeginHideAnimation();
                e.Handled = true;
            }
        }

        private void SubmitTypedInput()
        {
            string text = _inputBox.Text != null ? _inputBox.Text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(text)) return;

            _inputBox.Text = string.Empty;
            HandleUserPromptAsync(text);
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            long now = _frameClock.ElapsedTicks;
            double dt = (double)(now - _lastFrameTicks) / Stopwatch.Frequency;
            _lastFrameTicks = now;
            if (dt <= 0) return;
            if (dt > 0.05) dt = 0.05;

            bool morphSettled;
            if (_hideAfterShrink)
            {
                _currentWidth = UiTheme.Damp(_currentWidth, _targetWidth, HideLambda, dt);
                _currentHeight = UiTheme.Damp(_currentHeight, _targetHeight, HideLambda, dt);
                morphSettled = (_currentWidth == _targetWidth && _currentHeight == _targetHeight);
            }
            else
            {
                bool wDone = UiTheme.SpringStep(ref _currentWidth, ref _widthVelocity, _targetWidth, OpenStiffness, OpenDamping, dt);
                bool hDone = UiTheme.SpringStep(ref _currentHeight, ref _heightVelocity, _targetHeight, OpenStiffness, OpenDamping, dt);
                morphSettled = wDone && hDone;
            }
            _hasActiveMorph = !morphSettled;

            if (morphSettled && _hideAfterShrink)
            {
                _hideAfterShrink = false;
                StopRenderLoop();
                Hide();
                if (StateOrConfigChanged != null) StateOrConfigChanged();
                return;
            }

            if (_hasActiveMorph || _hideAfterShrink)
            {
                ApplyPillDimensions(_currentWidth, _currentHeight);
            }

            // Fast reveal: content becomes readable cleanly as the pill springs open
            double reveal = _hideAfterShrink
                ? 0.0
                : Math.Max(0.32, Math.Min(1.0, (_currentWidth - 96.0) / 72.0));
            if (_tapControlsPanel.Visibility == Visibility.Visible) _tapControlsPanel.Opacity = reveal;
            if (_inputPanel.Visibility == Visibility.Visible) _inputPanel.Opacity = reveal;
            if (_outputPanel.Visibility == Visibility.Visible) _outputPanel.Opacity = reveal;
            if (_alertPanel.Visibility == Visibility.Visible) _alertPanel.Opacity = reveal;

            // Stop rendering loop completely when settled and resting in static UI states (0% idle CPU)
            bool needsWaveform = (_state == BotState.Listening || _state == BotState.Thinking || _state == BotState.Talking);
            if (!needsWaveform && morphSettled)
            {
                ApplyRestingBars();
                StopRenderLoop();
                return;
            }

            if (_state == BotState.Listening)
            {
                _phase += dt * 11.5;
                int rawLevel = Interlocked.CompareExchange(ref _pendingMicLevel, -1, -1);
                double normalized = rawLevel >= 0 ? Math.Max(0.2, Math.Min(1.0, rawLevel / 58.0)) : 0.2;
                _micLevel = normalized > _micLevel
                    ? UiTheme.Damp(_micLevel, normalized, 28.0, dt)
                    : UiTheme.Damp(_micLevel, normalized, 10.0, dt);
            }
            else if (_state == BotState.Thinking)
            {
                _phase += dt * 7.5;
            }
            else if (_state == BotState.Talking)
            {
                _phase += dt * 9.8;
            }

            if (_phase > 10000.0) _phase -= 10000.0;

            double center = (BarCount - 1) / 2.0;
            double sweepPos = center + Math.Sin(_phase * 0.85) * center;

            for (int i = 0; i < BarCount; i++)
            {
                double targetH;
                Color barColor;

                if (_state == BotState.Listening)
                {
                    double ripple = 0.52 + 0.48 * Math.Sin(_phase + i * 1.05);
                    targetH = 3.6 + (13.5 * _barEnvelopes[i] * _micLevel * ripple);
                    double edgeRatio = center > 0 ? Math.Abs(i - center) / center : 0.0;
                    barColor = UiTheme.LerpColor(UiTheme.ListeningColor, UiTheme.ListeningAltColor, edgeRatio);
                }
                else if (_state == BotState.Thinking)
                {
                    double dist = i - sweepPos;
                    double pulse = Math.Exp(-(dist * dist) / 1.8);
                    targetH = 3.2 + (9.0 * Math.Max(0.18, pulse));
                    barColor = UiTheme.LerpColor(UiTheme.IndigoColor, UiTheme.AccentColor, pulse);
                }
                else
                {
                    double w1 = 0.5 + 0.5 * Math.Sin(_phase * 1.15 + i * 0.92);
                    double w2 = 0.5 + 0.5 * Math.Cos(_phase * 0.72 - i * 0.72);
                    targetH = 3.4 + (11.0 * _barEnvelopes[i] * (0.45 * w1 + 0.55 * w2));
                    double edgeRatio = center > 0 ? Math.Abs(i - center) / center : 0.0;
                    barColor = UiTheme.LerpColor(UiTheme.TalkingColor, UiTheme.TalkingAltColor, edgeRatio);
                }

                _barHeights[i] = UiTheme.Damp(_barHeights[i], targetH, BarLambda, dt);
                _bars[i].Height = _barHeights[i];
                _barBrushes[i].Color = barColor; // zero allocations!
            }
        }

        private void ApplyRestingBars()
        {
            for (int i = 0; i < BarCount; i++)
            {
                _barHeights[i] = 3.0 + (3.8 * _barEnvelopes[i]);
                _bars[i].Height = _barHeights[i];
                _barBrushes[i].Color = UiTheme.IdleBarColor;
            }
        }

        private async void HandleUserPromptAsync(string userText)
        {
            if (_apiCts != null)
            {
                _apiCts.Cancel();
                _apiCts.Dispose();
            }
            _apiCts = new CancellationTokenSource();
            CancellationToken ct = _apiCts.Token;

            SetBotState(BotState.Thinking);
            EnsureVisibleForDock();

            try
            {
                string systemPrompt = ConfigStore.BuildSystemPrompt(_config, _spriteEngine.AnimationNames);
                string rawReply = await _aiClient.SendMessageAsync(_config, _history, userText, systemPrompt, ct);

                if (ct.IsCancellationRequested) return;

                ParsedReply parsed = DirectiveParser.Parse(rawReply, _spriteEngine.AnimationNames, "talking");

                _history.Add(new ChatTurn("user", userText));
                _history.Add(new ChatTurn("assistant", parsed.RawText));
                while (_history.Count > _config.MaxHistoryMessages)
                {
                    _history.RemoveAt(0);
                }

                SetBotState(BotState.Idle);

                if (_config.ShowSubtitles && !string.IsNullOrEmpty(parsed.RawText))
                {
                    ShowSubtitle(parsed.RawText, 0, true);
                }
            }
            catch (OperationCanceledException)
            {
                _state = BotState.Idle;
                BeginHideAnimation();
            }
            catch (Exception ex)
            {
                SetBotState(BotState.Idle);
                ShowSubtitle(ex.Message, 6);
            }
        }

        private void SetBotState(BotState next)
        {
            _state = next;

            if (next == BotState.Idle)
            {
                if (_surfaceMode != IslandSurfaceMode.Output)
                {
                    SetSurfaceMode(IslandSurfaceMode.Compact);
                }
                else
                {
                    _islandInnerRim.BorderBrush = UiTheme.IslandRimGradient;
                    _spectrumHost.Visibility = Visibility.Collapsed;
                    _statusLabel.Margin = new Thickness(0);
                    _statusLabel.Text = "Response";
                    _statusLabel.Foreground = UiTheme.TextMutedBrush;
                    _statusLabel.Visibility = Visibility.Visible;
                }
            }
            else if (next == BotState.Listening)
            {
                SetSurfaceMode(IslandSurfaceMode.Listening);
            }
            else if (next == BotState.Thinking)
            {
                SetSurfaceMode(IslandSurfaceMode.Thinking);
            }
            else if (next == BotState.Talking)
            {
                _islandInnerRim.BorderBrush = UiTheme.TalkingRimGradient;
                _spectrumHost.Visibility = Visibility.Visible;
                _statusLabel.Margin = new Thickness(8, 0, 0, 0);
                _statusLabel.Text = "Speaking";
                _statusLabel.Foreground = UiTheme.TalkingBrush;
                _statusLabel.Visibility = Visibility.Visible;
                if (_surfaceMode != IslandSurfaceMode.Output)
                {
                    _targetWidth = 160;
                    _targetHeight = 36;
                }
                StartRenderLoop();
            }
        }

        private void SetSurfaceMode(IslandSurfaceMode mode)
        {
            _surfaceMode = mode;

            bool isCompact = (mode == IslandSurfaceMode.Compact);
            bool isTap = (mode == IslandSurfaceMode.TapExpanded);
            bool isInput = (mode == IslandSurfaceMode.Input);
            bool isOutput = (mode == IslandSurfaceMode.Output);
            bool isAlert = (mode == IslandSurfaceMode.Alert);
            bool isLiveAudio = (_state == BotState.Listening || _state == BotState.Talking || _state == BotState.Thinking);

            _headerRow.Visibility = (isTap || isInput) ? Visibility.Collapsed : Visibility.Visible;
            _tapControlsPanel.Visibility = isTap ? Visibility.Visible : Visibility.Collapsed;
            _inputPanel.Visibility = isInput ? Visibility.Visible : Visibility.Collapsed;
            _outputPanel.Visibility = isOutput ? Visibility.Visible : Visibility.Collapsed;
            _alertPanel.Visibility = isAlert ? Visibility.Visible : Visibility.Collapsed;
            _headerDivider.Visibility = (isOutput || isAlert) ? Visibility.Visible : Visibility.Collapsed;

            _outputHeaderActions.Visibility = (isOutput || isAlert) ? Visibility.Visible : Visibility.Collapsed;
            _copyBtn.Visibility = (isOutput && !string.IsNullOrEmpty(_lastRawReply)) ? Visibility.Visible : Visibility.Collapsed;

            bool showBars = isCompact || mode == IslandSurfaceMode.Listening || mode == IslandSurfaceMode.Thinking || (isOutput && isLiveAudio);
            _spectrumHost.Visibility = showBars ? Visibility.Visible : Visibility.Collapsed;
            _alertPriorityDot.Visibility = isAlert ? Visibility.Visible : Visibility.Collapsed;
            _statusLabel.Margin = showBars ? new Thickness(8, 0, 0, 0) : new Thickness(0);

            StackPanel leftCluster = (StackPanel)_headerRow.Children[0];
            leftCluster.HorizontalAlignment = (isOutput || isAlert)
                ? HorizontalAlignment.Left
                : HorizontalAlignment.Center;

            Grid capsuleLayout = (Grid)_islandInnerRim.Child;
            capsuleLayout.RowDefinitions[0].Height = (isOutput || isAlert) ? GridLength.Auto : ((isTap || isInput) ? new GridLength(0) : new GridLength(1, GridUnitType.Star));
            capsuleLayout.RowDefinitions[2].Height = (isOutput || isAlert || isTap || isInput) ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

            _headerRow.Height = (isOutput || isAlert) ? 34.0 : double.NaN;
            _headerRow.Margin = (isOutput || isAlert)
                ? new Thickness(14, 0, 10, 0)
                : new Thickness(12, 0, 12, 0);

            if (isCompact)
            {
                _targetWidth = 104;
                _targetHeight = 32;
                _statusLabel.Visibility = Visibility.Collapsed;
                _islandInnerRim.BorderBrush = UiTheme.IslandRimGradient;
            }
            else if (isTap)
            {
                _targetWidth = 284;
                _targetHeight = 44;
                _islandInnerRim.BorderBrush = UiTheme.IslandRimGradient;
            }
            else if (mode == IslandSurfaceMode.Listening)
            {
                _targetWidth = 164;
                _targetHeight = 36;
                _statusLabel.Text = "Listening";
                _statusLabel.Foreground = UiTheme.ListeningBrush;
                _statusLabel.Visibility = Visibility.Visible;
                _islandInnerRim.BorderBrush = UiTheme.ListeningRimGradient;
            }
            else if (mode == IslandSurfaceMode.Thinking)
            {
                _targetWidth = 152;
                _targetHeight = 36;
                _statusLabel.Text = "Thinking";
                _statusLabel.Foreground = UiTheme.TextSecondaryBrush;
                _statusLabel.Visibility = Visibility.Visible;
                _islandInnerRim.BorderBrush = UiTheme.ThinkingRimGradient;
            }
            else if (isInput)
            {
                _targetWidth = 396;
                _targetHeight = 44;
                _islandInnerRim.BorderBrush = UiTheme.ThinkingRimGradient;
            }
            else if (isOutput)
            {
                _islandInnerRim.BorderBrush = (_state == BotState.Talking)
                    ? UiTheme.TalkingRimGradient
                    : UiTheme.IslandRimGradient;
            }
            else if (isAlert)
            {
                if (_currentAlert != null && _currentAlert.IsUrgent)
                {
                    _islandInnerRim.BorderBrush = UiTheme.UrgentRimGradient;
                }
                else if (_currentAlert != null && _currentAlert.IsHighPriority)
                {
                    _islandInnerRim.BorderBrush = UiTheme.ListeningRimGradient;
                }
                else
                {
                    _islandInnerRim.BorderBrush = UiTheme.IslandRimGradient;
                }
            }

            StartRenderLoop();
        }

        private void ShowSubtitle(string text, int autoHideSeconds)
        {
            ShowSubtitle(text, autoHideSeconds, false);
        }

        private void ShowSubtitle(string text, int autoHideSeconds, bool isReply)
        {
            _subtitleHideTimer.Stop();
            if (string.IsNullOrWhiteSpace(text))
            {
                if (_surfaceMode == IslandSurfaceMode.Output)
                {
                    BeginHideAnimation();
                }
                return;
            }

            _lastRawReply = isReply ? text : string.Empty;
            MarkdownRenderer.Render(_outputContent, text);
            _outputScroll.ScrollToTop();
            MeasureAndSetOutputTarget();

            _statusLabel.Text = (_state == BotState.Talking) ? "Speaking" : (isReply ? "Response" : "Status");
            _statusLabel.Foreground = (_state == BotState.Talking) ? UiTheme.TalkingBrush : UiTheme.TextMutedBrush;
            _statusLabel.Visibility = Visibility.Visible;

            SetSurfaceMode(IslandSurfaceMode.Output);
            EnsureVisibleForDock();

            if (autoHideSeconds > 0)
            {
                _subtitleHideTimer.Interval = TimeSpan.FromSeconds(autoHideSeconds);
                _subtitleHideTimer.Start();
            }
        }

        private void OnLiveAlertReceived(AlertRecord alert)
        {
            if (alert == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                // Avoid interrupting an active voice conversation; the OS notification still fires.
                if (_state == BotState.Listening || _state == BotState.Talking || _state == BotState.Thinking)
                {
                    return;
                }
                ShowAlertInIsland(alert, false);
            }));
        }

        private void OnAlertUpdatedFromClient(AlertRecord alert)
        {
            if (alert == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_surfaceMode == IslandSurfaceMode.Alert &&
                    _currentAlert != null &&
                    string.Equals(_currentAlert.AlertId, alert.AlertId, StringComparison.Ordinal))
                {
                    if (!alert.IsActive)
                    {
                        _currentAlert = alert;
                        BeginHideAnimation();
                    }
                    else
                    {
                        _currentAlert = alert;
                    }
                }
            }));
        }

        public void ShowAlertInIsland(AlertRecord alert, bool forceShow)
        {
            if (alert == null) return;
            if (!forceShow && _surfaceMode == IslandSurfaceMode.Input)
            {
                return;
            }

            _subtitleHideTimer.Stop();
            _currentAlert = alert;
            _alertActionInFlight = false;
            SetAlertButtonsEnabled(true);

            string kindLabel = alert.IsDigest ? "Digest" : (alert.IsUrgent ? "Urgent" : (alert.IsHighPriority ? "High Priority" : "Alert"));
            string headerText = !string.IsNullOrEmpty(alert.Source)
                ? (kindLabel + "  ·  " + alert.Source)
                : kindLabel;
            _statusLabel.Text = headerText;
            _statusLabel.Foreground = alert.IsUrgent
                ? UiTheme.DangerBrush
                : (alert.IsHighPriority ? UiTheme.ListeningBrush : UiTheme.TextSecondaryBrush);
            _statusLabel.Visibility = Visibility.Visible;

            _alertPriorityDot.Fill = alert.IsUrgent
                ? UiTheme.DangerBrush
                : (alert.IsHighPriority ? UiTheme.ListeningBrush : UiTheme.TextMutedBrush);

            _alertTitleText.Text = !string.IsNullOrEmpty(alert.Title) ? alert.Title : (alert.IsDigest ? "AURA Digest" : "AURA Alert");
            _alertBodyText.Text = !string.IsNullOrEmpty(alert.Body) ? alert.Body : string.Empty;
            _alertBodyText.Visibility = string.IsNullOrEmpty(_alertBodyText.Text) ? Visibility.Collapsed : Visibility.Visible;

            if (!string.IsNullOrEmpty(alert.Reason))
            {
                _alertReasonText.Text = alert.Reason;
                _alertReasonText.Visibility = Visibility.Visible;
            }
            else
            {
                _alertReasonText.Text = string.Empty;
                _alertReasonText.Visibility = Visibility.Collapsed;
            }

            _alertFeedbackText.Text = string.Empty;
            _alertFeedbackText.Visibility = Visibility.Collapsed;

            _alertSuggestedActionsPanel.Children.Clear();
            if (alert.SuggestedActions != null && alert.SuggestedActions.Count > 0)
            {
                for (int i = 0; i < alert.SuggestedActions.Count; i++)
                {
                    int actionIdx = i;
                    AlertSuggestedAction sa = alert.SuggestedActions[i];
                    string btnLabel = !string.IsNullOrEmpty(sa.Label) ? sa.Label : sa.Skill;
                    Button actionBtn = UiTheme.CreateSecondaryButton(btnLabel, delegate
                    {
                        ExecuteAlertActionAsync(actionIdx, btnLabel);
                    });
                    actionBtn.Padding = new Thickness(9, 4, 9, 4);
                    actionBtn.FontSize = 11.2;
                    actionBtn.Margin = new Thickness(0, 0, 6, 4);
                    actionBtn.Focusable = false;
                    actionBtn.ToolTip = sa.Skill;
                    _alertSuggestedActionsPanel.Children.Add(actionBtn);
                }
                _alertSuggestedActionsPanel.Visibility = Visibility.Visible;
            }
            else
            {
                _alertSuggestedActionsPanel.Visibility = Visibility.Collapsed;
            }

            _alertScroll.ScrollToTop();
            SetSurfaceMode(IslandSurfaceMode.Alert);
            MeasureAndSetAlertTarget();
            EnsureVisibleForDock();

            if (!alert.IsHighPriority && !forceShow)
            {
                _subtitleHideTimer.Interval = TimeSpan.FromSeconds(12);
                _subtitleHideTimer.Start();
            }
        }

        private void MeasureAndSetAlertTarget()
        {
            double maxPanelW = MaxContentWidth - 16.0;
            _alertRoot.Measure(new Size(maxPanelW, double.PositiveInfinity));
            double desiredW = Math.Min(maxPanelW, Math.Max(296.0, Math.Ceiling(_alertRoot.DesiredSize.Width)));
            double contentH = Math.Min(WindowHostHeight - 82.0, Math.Max(68.0, Math.Ceiling(_alertRoot.DesiredSize.Height)));

            _targetWidth = Math.Max(326.0, desiredW + 30.0);
            _targetHeight = Math.Min(WindowHostHeight - 20.0, 42.0 + contentH + 14.0);
        }

        private void SetAlertButtonsEnabled(bool enabled)
        {
            _alertAckBtn.IsEnabled = enabled;
            _alertSnoozeBtn.IsEnabled = enabled;
            _alertDismissBtn.IsEnabled = enabled;
            foreach (UIElement child in _alertSuggestedActionsPanel.Children)
            {
                child.IsEnabled = enabled;
            }
        }

        private void ShowAlertFeedback(string message, Brush color)
        {
            _alertFeedbackText.Text = message ?? string.Empty;
            _alertFeedbackText.Foreground = color ?? UiTheme.WarningBrush;
            _alertFeedbackText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
            MeasureAndSetAlertTarget();
            StartRenderLoop();
        }

        private async void OnAlertAckClicked(object sender, RoutedEventArgs e)
        {
            if (_alertClient == null || _currentAlert == null || _alertActionInFlight) return;
            _alertActionInFlight = true;
            SetAlertButtonsEnabled(false);
            string id = _currentAlert.AlertId;
            try
            {
                await _alertClient.AcknowledgeAlertAsync(id, CancellationToken.None);
                if (StateOrConfigChanged != null) StateOrConfigChanged();
                BeginHideAnimation();
            }
            catch (Exception ex)
            {
                _alertActionInFlight = false;
                SetAlertButtonsEnabled(true);
                ShowAlertFeedback(ex.Message, UiTheme.WarningBrush);
            }
        }

        private async void OnAlertSnoozeClicked(object sender, RoutedEventArgs e)
        {
            if (_alertClient == null || _currentAlert == null || _alertActionInFlight) return;
            _alertActionInFlight = true;
            SetAlertButtonsEnabled(false);
            string id = _currentAlert.AlertId;
            try
            {
                await _alertClient.SnoozeAlertAsync(id, 30, CancellationToken.None);
                if (StateOrConfigChanged != null) StateOrConfigChanged();
                BeginHideAnimation();
            }
            catch (Exception ex)
            {
                _alertActionInFlight = false;
                SetAlertButtonsEnabled(true);
                ShowAlertFeedback(ex.Message, UiTheme.WarningBrush);
            }
        }

        private async void OnAlertDismissClicked(object sender, RoutedEventArgs e)
        {
            if (_alertClient == null || _currentAlert == null || _alertActionInFlight) return;
            _alertActionInFlight = true;
            SetAlertButtonsEnabled(false);
            string id = _currentAlert.AlertId;
            try
            {
                await _alertClient.DismissAlertAsync(id, CancellationToken.None);
                if (StateOrConfigChanged != null) StateOrConfigChanged();
                BeginHideAnimation();
            }
            catch (Exception ex)
            {
                _alertActionInFlight = false;
                SetAlertButtonsEnabled(true);
                ShowAlertFeedback(ex.Message, UiTheme.WarningBrush);
            }
        }

        private async void ExecuteAlertActionAsync(int actionIndex, string label)
        {
            if (_alertClient == null || _currentAlert == null || _alertActionInFlight) return;
            _alertActionInFlight = true;
            SetAlertButtonsEnabled(false);
            ShowAlertFeedback("Running " + label + "…", UiTheme.TextSecondaryBrush);
            string id = _currentAlert.AlertId;
            try
            {
                AlertApproveResult result = await _alertClient.ApproveActionAsync(id, actionIndex, CancellationToken.None);
                if (StateOrConfigChanged != null) StateOrConfigChanged();
                if (result.Action != null && !result.Action.Success)
                {
                    _alertActionInFlight = false;
                    SetAlertButtonsEnabled(true);
                    string err = !string.IsNullOrEmpty(result.Action.Error) ? result.Action.Error : "Action failed.";
                    ShowAlertFeedback(err, UiTheme.DangerBrush);
                }
                else
                {
                    ShowAlertFeedback("Done: " + label, UiTheme.TalkingBrush);
                    _subtitleHideTimer.Stop();
                    _subtitleHideTimer.Interval = TimeSpan.FromSeconds(2);
                    _subtitleHideTimer.Start();
                }
            }
            catch (Exception ex)
            {
                _alertActionInFlight = false;
                SetAlertButtonsEnabled(true);
                ShowAlertFeedback(ex.Message, UiTheme.WarningBrush);
            }
        }

        public void PreviewAnimation(string animationName)
        {
            ShowSubtitle("Island mode active.", 2);
        }

        public void ShowFromTray()
        {
            SetSurfaceMode(IslandSurfaceMode.TapExpanded);
            EnsureVisibleForDock();
        }

        public void HideToTray()
        {
            StopVoiceSession();
            _subtitleHideTimer.Stop();
            _hideAfterShrink = false;
            StopRenderLoop();
            Hide();
            if (StateOrConfigChanged != null) StateOrConfigChanged();
        }

        public void OpenSettings()
        {
            if (_openSettingsWindow != null)
            {
                _openSettingsWindow.Activate();
                return;
            }

            _openSettingsWindow = new SettingsWindow(_config, _aiClient, _spriteEngine.AnimationNames);
            if (IsVisible)
            {
                _openSettingsWindow.Owner = this;
            }

            _openSettingsWindow.Saved += delegate(BotConfig updated)
            {
                _config = updated;
                ConfigStore.SaveConfig(_configPath, _config);
                ConfigStore.SetStartWithWindows(_config.StartWithWindows, System.Reflection.Assembly.GetExecutingAssembly().Location);

                Topmost = _config.AlwaysOnTop;
                ShowInTaskbar = _config.ShowInTaskbar;
                RegisterConfiguredHotkey();
                if (_alertClient != null)
                {
                    _alertClient.UpdateConfig(_config);
                }
                if (StateOrConfigChanged != null) StateOrConfigChanged();
                ShowSubtitle("Settings saved.", 2);
            };

            _openSettingsWindow.Closed += delegate { _openSettingsWindow = null; };
            _openSettingsWindow.Show();
        }
    }
}

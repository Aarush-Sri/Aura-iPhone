using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DesktopBot
{
    public sealed class SettingsWindow : Window
    {
        private static readonly ControlTemplate CachedCloseTemplate = BuildCloseTemplate();
        private static readonly ControlTemplate CachedTextBoxTemplate = BuildTextBoxTemplate();
        private static readonly ControlTemplate CachedToggleTemplate = BuildToggleTemplate();

        private readonly BotConfig _sourceConfig;

        private readonly TextBox _apiUrlBox;
        private readonly TextBox _modelBox;
        private readonly CheckBox _alwaysOnTopToggle;
        private readonly CheckBox _showInTaskbarToggle;
        private readonly CheckBox _alertsEnabledToggle;
        private readonly CheckBox _startWithWindowsToggle;

        public event Action<BotConfig> Saved;

        public SettingsWindow(
            BotConfig config,
            CloudAiClient aiClient,
            ICollection<string> animations)
        {
            _sourceConfig = config ?? new BotConfig();

            Title = "Settings";
            Width = 448;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent;
            Foreground = UiTheme.TextPrimaryBrush;
            FontFamily = UiTheme.SansFont;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    Close();
                }
            };

            // Subtle dark edge shadow (no bright halo on light wallpapers)
            Border shadowOuter = new Border
            {
                Margin = new Thickness(8),
                BorderBrush = UiTheme.ShadowOuterBrush,
                BorderThickness = new Thickness(0, 0, 0, 2),
                CornerRadius = new CornerRadius(14),
                Background = null
            };

            Border chassis = new Border
            {
                Background = UiTheme.SettingsBgGradient,
                BorderBrush = UiTheme.ShadowInnerBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(13),
                ClipToBounds = true
            };

            Border innerRim = new Border
            {
                BorderBrush = UiTheme.IslandRimGradient,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12)
            };

            StackPanel root = new StackPanel
            {
                Margin = new Thickness(18, 16, 18, 16)
            };
            innerRim.Child = root;
            chassis.Child = innerRim;
            shadowOuter.Child = chassis;
            Content = shadowOuter;

            // Minimal draggable header (no decorative badge or subtitle)
            Grid headerBar = new Grid
            {
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 0, 14)
            };
            headerBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            };
            headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock titleText = new TextBlock
            {
                Text = "Settings",
                FontFamily = UiTheme.DisplayFont,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(titleText, 0);
            headerBar.Children.Add(titleText);

            Button closeBtn = new Button
            {
                Content = UiTheme.CreateIcon("M 2 2 L 10 10 M 10 2 L 2 10", 9.5, 9.5, UiTheme.TextSecondaryBrush, 1.5),
                Width = 24,
                Height = 24,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Close (Esc)",
                Template = CachedCloseTemplate
            };
            closeBtn.Click += delegate { Close(); };
            Grid.SetColumn(closeBtn, 1);
            headerBar.Children.Add(closeBtn);
            root.Children.Add(headerBar);

            // Endpoint section
            Border endpointCard = new Border
            {
                Background = UiTheme.SurfaceBrush,
                BorderBrush = UiTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 11),
                Margin = new Thickness(0, 0, 0, 10)
            };

            StackPanel endpointStack = new StackPanel();
            endpointStack.Children.Add(MakeFieldLabel("API endpoint"));
            _apiUrlBox = MakeInputBox(_sourceConfig.ApiUrl);
            _apiUrlBox.Margin = new Thickness(0, 4, 0, 10);
            endpointStack.Children.Add(_apiUrlBox);

            endpointStack.Children.Add(MakeFieldLabel("Model (optional)"));
            _modelBox = MakeInputBox(_sourceConfig.Model);
            _modelBox.Margin = new Thickness(0, 4, 0, 0);
            endpointStack.Children.Add(_modelBox);

            endpointStack.Children.Add(new TextBlock
            {
                Text = "Auth uses AURA_API_KEY from .env.",
                FontFamily = UiTheme.SmallFont,
                FontSize = 11,
                Foreground = UiTheme.TextMutedBrush,
                Margin = new Thickness(0, 8, 0, 0)
            });

            endpointCard.Child = endpointStack;
            root.Children.Add(endpointCard);

            // Preference toggles section
            Border prefsCard = new Border
            {
                Background = UiTheme.SurfaceBrush,
                BorderBrush = UiTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 0, 16)
            };

            StackPanel prefsList = new StackPanel();
            _alwaysOnTopToggle = AddToggleRow(prefsList, "Always on top", _sourceConfig.AlwaysOnTop, true);
            _showInTaskbarToggle = AddToggleRow(prefsList, "Show in taskbar", _sourceConfig.ShowInTaskbar, true);
            _alertsEnabledToggle = AddToggleRow(prefsList, "Proactive alerts", _sourceConfig.AlertsEnabled, true);
            _startWithWindowsToggle = AddToggleRow(prefsList, "Start with Windows", _sourceConfig.StartWithWindows, false);
            prefsCard.Child = prefsList;
            root.Children.Add(prefsCard);

            Grid footerGrid = new Grid();
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button cancelBtn = UiTheme.CreateSecondaryButton("Cancel", delegate { Close(); });
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(cancelBtn, 1);
            footerGrid.Children.Add(cancelBtn);

            Button saveBtn = UiTheme.CreatePrimaryButton("Save", OnSaveClicked);
            Grid.SetColumn(saveBtn, 2);
            footerGrid.Children.Add(saveBtn);

            root.Children.Add(footerGrid);
        }

        private void OnSaveClicked(object sender, RoutedEventArgs e)
        {
            BotConfig updated = new BotConfig
            {
                Provider = _sourceConfig.Provider,
                ApiUrl = _apiUrlBox.Text != null ? _apiUrlBox.Text.Trim() : string.Empty,
                ApiKey = string.Empty,
                Model = _modelBox.Text != null ? _modelBox.Text.Trim() : string.Empty,
                SystemPrompt = _sourceConfig.SystemPrompt,
                AlwaysOnTop = (_alwaysOnTopToggle.IsChecked == true),
                ShowInTaskbar = (_showInTaskbarToggle.IsChecked == true),
                ShowSubtitles = _sourceConfig.ShowSubtitles,
                Scale = _sourceConfig.Scale,
                WindowLeft = _sourceConfig.WindowLeft,
                WindowTop = _sourceConfig.WindowTop,
                HotkeyModifiers = _sourceConfig.HotkeyModifiers,
                HotkeyVirtualKey = _sourceConfig.HotkeyVirtualKey,
                TypeHotkeyModifiers = _sourceConfig.TypeHotkeyModifiers,
                TypeHotkeyVirtualKey = _sourceConfig.TypeHotkeyVirtualKey,
                MaxHistoryMessages = _sourceConfig.MaxHistoryMessages,
                StartWithWindows = (_startWithWindowsToggle.IsChecked == true),
                IdleSleepSeconds = _sourceConfig.IdleSleepSeconds,
                AlertsEnabled = (_alertsEnabledToggle.IsChecked == true)
            };

            if (Saved != null)
            {
                Saved(updated);
            }
            Close();
        }

        private static TextBlock MakeFieldLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = UiTheme.SansFont,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = UiTheme.TextSecondaryBrush
            };
        }

        private static TextBox MakeInputBox(string initial)
        {
            return new TextBox
            {
                Text = initial ?? string.Empty,
                Background = UiTheme.Freeze(Color.FromRgb(10, 10, 12)),
                Foreground = UiTheme.TextPrimaryBrush,
                CaretBrush = UiTheme.TextPrimaryBrush,
                SelectionBrush = UiTheme.AccentSoftBrush,
                BorderBrush = UiTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                FontFamily = UiTheme.MonoFont,
                FontSize = 11.4,
                Padding = new Thickness(10, 7, 10, 7),
                Template = CachedTextBoxTemplate
            };
        }

        private static CheckBox AddToggleRow(StackPanel host, string title, bool initial, bool dividerBelow)
        {
            Grid row = new Grid { Margin = new Thickness(0, 10, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock label = new TextBlock
            {
                Text = title,
                FontFamily = UiTheme.SansFont,
                FontSize = 12.8,
                FontWeight = FontWeights.Medium,
                Foreground = UiTheme.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            CheckBox toggle = new CheckBox
            {
                IsChecked = initial,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Template = CachedToggleTemplate
            };
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);

            host.Children.Add(row);

            if (dividerBelow)
            {
                host.Children.Add(new Border
                {
                    Height = 1,
                    Background = UiTheme.DividerBrush
                });
            }

            return toggle;
        }

        private static ControlTemplate BuildCloseTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.IconHoverBgBrush, "bd"));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.IconPressedBgBrush, "bd"));
            tpl.Triggers.Add(pressed);

            tpl.Seal();
            return tpl;
        }

        private static ControlTemplate BuildTextBoxTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(TextBox));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border), "bd");
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(TextBox.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(TextBox.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(TextBox.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(TextBox.PaddingProperty));

            FrameworkElementFactory host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            border.AppendChild(host);
            tpl.VisualTree = border;

            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, UiTheme.BorderStrongBrush, "bd"));
            tpl.Triggers.Add(focus);

            tpl.Seal();
            return tpl;
        }

        private static ControlTemplate BuildToggleTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(CheckBox));
            FrameworkElementFactory pill = new FrameworkElementFactory(typeof(Border), "pill");
            pill.SetValue(Border.WidthProperty, 38.0);
            pill.SetValue(Border.HeightProperty, 22.0);
            pill.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            pill.SetValue(Border.BackgroundProperty, UiTheme.ToggleTrackOffBrush);
            pill.SetValue(Border.PaddingProperty, new Thickness(2.0));

            FrameworkElementFactory knob = new FrameworkElementFactory(typeof(Ellipse), "knob");
            knob.SetValue(Ellipse.WidthProperty, 18.0);
            knob.SetValue(Ellipse.HeightProperty, 18.0);
            knob.SetValue(Ellipse.FillProperty, UiTheme.TextPrimaryBrush);
            knob.SetValue(Ellipse.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            knob.SetValue(Ellipse.VerticalAlignmentProperty, VerticalAlignment.Center);
            pill.AppendChild(knob);

            tpl.VisualTree = pill;

            Trigger onTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            onTrigger.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.ToggleTrackOnBrush, "pill"));
            onTrigger.Setters.Add(new Setter(Ellipse.HorizontalAlignmentProperty, HorizontalAlignment.Right, "knob"));
            tpl.Triggers.Add(onTrigger);

            tpl.Seal();
            return tpl;
        }
    }
}

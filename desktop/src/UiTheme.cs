using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DesktopBot
{
    internal static class UiTheme
    {
        // Apple-inspired optical typography (Segoe UI Variable is native on Windows 11)
        public static readonly FontFamily DisplayFont = new FontFamily("SF Pro Display, Segoe UI Variable Display, Inter, Segoe UI");
        public static readonly FontFamily SansFont = new FontFamily("SF Pro Text, Segoe UI Variable Text, Inter, Segoe UI");
        public static readonly FontFamily SmallFont = new FontFamily("Segoe UI Variable Small, Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily MonoFont = new FontFamily("Cascadia Code, Cascadia Mono, Consolas");

        // Core obsidian Dynamic Island dark palette (matte black, zero garish glow)
        public static readonly Color CanvasColor = Color.FromRgb(10, 10, 12);              // #0A0A0C
        public static readonly Color IslandBgColor = Color.FromArgb(248, 8, 8, 10);        // Deep obsidian black
        public static readonly Color SurfaceColor = Color.FromRgb(20, 20, 23);             // #141417
        public static readonly Color SurfaceHoverColor = Color.FromRgb(30, 30, 34);        // #1E1E22
        public static readonly Color SurfacePressedColor = Color.FromRgb(39, 39, 44);      // #27272C
        public static readonly Color BorderColor = Color.FromArgb(26, 255, 255, 255);      // Subtle hairline #FFFFFF1A
        public static readonly Color BorderStrongColor = Color.FromArgb(52, 255, 255, 255);// #FFFFFF34
        public static readonly Color IslandBorderColor = Color.FromArgb(34, 255, 255, 255);// #FFFFFF22

        // Crisp high-contrast ink hierarchy on dark obsidian
        public static readonly Color TextPrimaryColor = Color.FromRgb(245, 245, 247);      // #F5F5F7 (Apple off-white)
        public static readonly Color TextSecondaryColor = Color.FromRgb(174, 174, 178);    // #AEAEB2
        public static readonly Color TextMutedColor = Color.FromRgb(142, 142, 147);        // #8E8E93 (Apple secondary gray)

        // Restrained Apple dark-mode semantic accents (no generic purple/blue gradients)
        public static readonly Color AccentColor = Color.FromRgb(245, 245, 247);           // #F5F5F7 crisp monochrome primary
        public static readonly Color AccentDeepColor = Color.FromRgb(212, 212, 216);       // #D4D4D8
        public static readonly Color IndigoColor = Color.FromRgb(161, 161, 170);           // Muted zinc (thinking base)
        public static readonly Color ListeningColor = Color.FromRgb(255, 159, 10);         // #FF9F0A (Apple system orange)
        public static readonly Color ListeningAltColor = Color.FromRgb(255, 105, 55);      // Warm coral shift
        public static readonly Color TalkingColor = Color.FromRgb(48, 209, 88);            // #30D158 (Apple system green)
        public static readonly Color TalkingAltColor = Color.FromRgb(100, 226, 132);       // Soft mint shift
        public static readonly Color WarningColor = Color.FromRgb(255, 214, 10);           // #FFD60A
        public static readonly Color DangerColor = Color.FromRgb(255, 69, 58);             // #FF453A (Apple system red)
        public static readonly Color IdleBarColor = Color.FromArgb(145, 212, 212, 216);    // Subtle silver bars

        // Frozen solid brushes (zero runtime allocations in WPF)
        public static readonly SolidColorBrush CanvasBrush = Freeze(CanvasColor);
        public static readonly SolidColorBrush IslandBgBrush = Freeze(IslandBgColor);
        public static readonly SolidColorBrush SurfaceBrush = Freeze(SurfaceColor);
        public static readonly SolidColorBrush SurfaceHoverBrush = Freeze(SurfaceHoverColor);
        public static readonly SolidColorBrush SurfacePressedBrush = Freeze(SurfacePressedColor);
        public static readonly SolidColorBrush BorderBrush = Freeze(BorderColor);
        public static readonly SolidColorBrush BorderStrongBrush = Freeze(BorderStrongColor);
        public static readonly SolidColorBrush IslandBorderBrush = Freeze(IslandBorderColor);

        public static readonly SolidColorBrush TextPrimaryBrush = Freeze(TextPrimaryColor);
        public static readonly SolidColorBrush TextSecondaryBrush = Freeze(TextSecondaryColor);
        public static readonly SolidColorBrush TextMutedBrush = Freeze(TextMutedColor);

        public static readonly SolidColorBrush AccentBrush = Freeze(AccentColor);
        public static readonly SolidColorBrush AccentDeepBrush = Freeze(AccentDeepColor);
        public static readonly SolidColorBrush AccentSoftBrush = Freeze(Color.FromArgb(20, 255, 255, 255));
        public static readonly SolidColorBrush AccentBorderBrush = Freeze(Color.FromArgb(88, 255, 255, 255));
        public static readonly SolidColorBrush AccentInkBrush = Freeze(Color.FromRgb(9, 9, 11));
        public static readonly SolidColorBrush AccentHoverBrush = Freeze(Color.FromRgb(228, 228, 231));
        public static readonly SolidColorBrush AccentPressedBrush = Freeze(Color.FromRgb(212, 212, 216));
        public static readonly SolidColorBrush CodeBgBrush = Freeze(Color.FromRgb(34, 34, 40));
        public static readonly SolidColorBrush CodeFgBrush = Freeze(Color.FromRgb(242, 242, 247));
        public static readonly SolidColorBrush CodeBlockBgBrush = Freeze(Color.FromRgb(18, 18, 22));
        public static readonly SolidColorBrush CodeBlockBorderBrush = Freeze(Color.FromArgb(24, 255, 255, 255));
        public static readonly SolidColorBrush BodyTextBrush = Freeze(Color.FromRgb(229, 229, 234));     // #E5E5EA (soft Apple dark body)
        public static readonly SolidColorBrush QuoteTextBrush = Freeze(Color.FromRgb(199, 199, 204));    // #C7C7CC
        public static readonly SolidColorBrush QuoteBarBrush = Freeze(Color.FromArgb(58, 255, 255, 255));
        public static readonly SolidColorBrush DividerBrush = Freeze(Color.FromArgb(22, 255, 255, 255));
        public static readonly SolidColorBrush SubtleItemHoverBrush = Freeze(Color.FromArgb(22, 255, 255, 255));
        public static readonly SolidColorBrush SubtleItemPressedBrush = Freeze(Color.FromArgb(36, 255, 255, 255));
        public static readonly SolidColorBrush IconHoverBgBrush = Freeze(Color.FromArgb(24, 255, 255, 255));
        public static readonly SolidColorBrush IconPressedBgBrush = Freeze(Color.FromArgb(40, 255, 255, 255));
        public static readonly SolidColorBrush DangerSoftHoverBrush = Freeze(Color.FromArgb(30, 255, 69, 58));
        public static readonly SolidColorBrush DangerBrush = Freeze(DangerColor);
        public static readonly SolidColorBrush WarningBrush = Freeze(WarningColor);
        public static readonly SolidColorBrush TalkingBrush = Freeze(TalkingColor);
        public static readonly SolidColorBrush ListeningBrush = Freeze(ListeningColor);
        public static readonly SolidColorBrush ToggleTrackOffBrush = Freeze(Color.FromRgb(44, 44, 46)); // #2C2C2E
        public static readonly SolidColorBrush ToggleTrackOnBrush = Freeze(TalkingColor);

        public static readonly SolidColorBrush SendDisabledBgBrush = Freeze(Color.FromRgb(34, 34, 38));
        public static readonly SolidColorBrush SendDisabledInkBrush = Freeze(Color.FromRgb(120, 120, 126));

        // Subtle dark drop shadow (zero double-ring halo on light wallpapers)
        public static readonly SolidColorBrush ShadowOuterBrush = Freeze(Color.FromArgb(26, 0, 0, 0));
        public static readonly SolidColorBrush ShadowInnerBrush = Freeze(Color.FromArgb(52, 0, 0, 0));

        // Signature matte obsidian surfaces & understated single-pixel rim
        public static readonly LinearGradientBrush IslandBgGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(252, 16, 16, 19), 0.0),
            new GradientStop(Color.FromArgb(252, 8, 8, 10), 0.55),
            new GradientStop(Color.FromArgb(254, 5, 5, 7), 1.0));

        public static readonly LinearGradientBrush SettingsBgGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(253, 18, 18, 21), 0.0),
            new GradientStop(Color.FromArgb(253, 12, 12, 14), 1.0));

        public static readonly LinearGradientBrush IslandRimGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(36, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(14, 255, 255, 255), 0.55),
            new GradientStop(Color.FromArgb(18, 255, 255, 255), 1.0));

        public static readonly LinearGradientBrush ListeningRimGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(85, 255, 159, 10), 0.0),
            new GradientStop(Color.FromArgb(28, 255, 159, 10), 1.0));

        public static readonly LinearGradientBrush ThinkingRimGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(48, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(18, 255, 255, 255), 1.0));

        public static readonly LinearGradientBrush TalkingRimGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(80, 48, 209, 88), 0.0),
            new GradientStop(Color.FromArgb(28, 48, 209, 88), 1.0));

        public static readonly LinearGradientBrush UrgentRimGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(95, 255, 69, 58), 0.0),
            new GradientStop(Color.FromArgb(30, 255, 69, 58), 1.0));

        // Crisp monochrome primary button fill (kept named AccentGradient for test compatibility)
        public static readonly LinearGradientBrush AccentGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromRgb(248, 248, 250), 0.0),
            new GradientStop(Color.FromRgb(232, 232, 236), 1.0));

        public static readonly LinearGradientBrush ContextMenuBgGradient = FreezeLinear(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(252, 22, 22, 25), 0.0),
            new GradientStop(Color.FromArgb(252, 14, 14, 16), 1.0));

        // Pre-built control templates
        private static readonly ControlTemplate CachedIconButtonTemplate = BuildIconButtonTemplate();
        private static readonly ControlTemplate CachedScrollViewerTemplate = BuildMinimalScrollViewerTemplate();

        public static SolidColorBrush Freeze(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public static LinearGradientBrush FreezeLinear(Point start, Point end, params GradientStop[] stops)
        {
            LinearGradientBrush brush = new LinearGradientBrush
            {
                StartPoint = start,
                EndPoint = end
            };
            if (stops != null)
            {
                for (int i = 0; i < stops.Length; i++)
                {
                    brush.GradientStops.Add(stops[i]);
                }
            }
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Frame-rate independent exponential smoothing toward target.
        /// </summary>
        public static double Damp(double current, double target, double lambda, double dtSeconds)
        {
            if (dtSeconds <= 0) return current;
            if (dtSeconds > 0.05) dtSeconds = 0.05;
            double factor = 1.0 - Math.Exp(-lambda * dtSeconds);
            double next = current + (target - current) * factor;
            return Math.Abs(target - next) < 0.15 ? target : next;
        }

        /// <summary>
        /// Smooth spring integration for crisp Dynamic Island morphing.
        /// Returns true once both position and velocity have settled.
        /// </summary>
        public static bool SpringStep(
            ref double value,
            ref double velocity,
            double target,
            double stiffness,
            double damping,
            double dtSeconds)
        {
            if (dtSeconds <= 0) return false;
            if (dtSeconds > 0.04) dtSeconds = 0.04;

            int steps = dtSeconds > 0.02 ? 2 : 1;
            double h = dtSeconds / steps;
            for (int i = 0; i < steps; i++)
            {
                double force = (target - value) * stiffness;
                velocity += (force - velocity * damping) * h;
                value += velocity * h;
            }

            if (Math.Abs(target - value) < 0.22 && Math.Abs(velocity) < 1.2)
            {
                value = target;
                velocity = 0.0;
                return true;
            }
            return false;
        }

        public static Color LerpColor(Color a, Color b, double t)
        {
            if (t <= 0.0) return a;
            if (t >= 1.0) return b;
            return Color.FromArgb(
                (byte)(a.A + (b.A - a.A) * t),
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        public static Path CreateIcon(string pathData, double width, double height, Brush stroke, double thickness)
        {
            Geometry geo = Geometry.Parse(pathData);
            geo.Freeze();
            return new Path
            {
                Data = geo,
                Width = width,
                Height = height,
                Stretch = Stretch.Uniform,
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = false
            };
        }

        public static Button CreateIconActionButton(
            string pathData,
            double iconW,
            double iconH,
            string tooltip,
            RoutedEventHandler onClick,
            out Path iconPath)
        {
            iconPath = CreateIcon(pathData, iconW, iconH, TextSecondaryBrush, 1.5);
            Button btn = new Button
            {
                Content = iconPath,
                ToolTip = tooltip,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Focusable = false,
                Template = CachedIconButtonTemplate
            };
            btn.Click += onClick;
            return btn;
        }

        private static ControlTemplate BuildIconButtonTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, IconHoverBgBrush, "bd"));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, IconPressedBgBrush, "bd"));
            tpl.Triggers.Add(pressed);

            tpl.Seal();
            return tpl;
        }

        public static Button CreatePrimaryButton(string text, RoutedEventHandler onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Padding = new Thickness(16, 7, 16, 7),
                Background = AccentGradient,
                Foreground = AccentInkBrush,
                BorderThickness = new Thickness(0),
                FontFamily = SansFont,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, AccentHoverBrush, "bd"));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, AccentPressedBrush, "bd"));
            tpl.Triggers.Add(pressed);

            tpl.Seal();
            btn.Template = tpl;
            if (onClick != null) btn.Click += onClick;
            return btn;
        }

        public static Button CreateSecondaryButton(string text, RoutedEventHandler onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Padding = new Thickness(14, 7, 14, 7),
                Background = SurfaceBrush,
                Foreground = TextPrimaryBrush,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                FontFamily = SansFont,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, SurfaceHoverBrush, "bd"));
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, BorderStrongBrush, "bd"));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, SurfacePressedBrush, "bd"));
            tpl.Triggers.Add(pressed);

            tpl.Seal();
            btn.Template = tpl;
            if (onClick != null) btn.Click += onClick;
            return btn;
        }

        public static void ApplyMinimalScrollViewer(ScrollViewer viewer)
        {
            if (viewer != null)
            {
                viewer.Template = CachedScrollViewerTemplate;
            }
        }

        private static ControlTemplate BuildMinimalScrollViewerTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollViewer'>" +
                "<Grid>" +
                "<Grid.ColumnDefinitions>" +
                "<ColumnDefinition Width='*'/>" +
                "<ColumnDefinition Width='Auto'/>" +
                "</Grid.ColumnDefinitions>" +
                "<ScrollContentPresenter x:Name='PART_ScrollContentPresenter' Grid.Column='0' Margin='{TemplateBinding Padding}' " +
                "Content='{TemplateBinding Content}' CanContentScroll='{TemplateBinding CanContentScroll}'/>" +
                "<ScrollBar x:Name='PART_VerticalScrollBar' Grid.Column='1' Width='4' MinWidth='0' Margin='6,2,0,2' Orientation='Vertical' " +
                "Maximum='{TemplateBinding ScrollableHeight}' ViewportSize='{TemplateBinding ViewportHeight}' " +
                "Value='{TemplateBinding VerticalOffset}' Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}'>" +
                "<ScrollBar.Template>" +
                "<ControlTemplate TargetType='ScrollBar'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True' Width='4'>" +
                "<Track.Thumb>" +
                "<Thumb Width='4' MinWidth='0'>" +
                "<Thumb.Template>" +
                "<ControlTemplate TargetType='Thumb'>" +
                "<Border x:Name='thumb' Background='#40FFFFFF' CornerRadius='2'/>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='thumb' Property='Background' Value='#78FFFFFF'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</ControlTemplate>" +
                "</ScrollBar.Template>" +
                "</ScrollBar>" +
                "</Grid>" +
                "</ControlTemplate>";

            ControlTemplate tpl = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
            tpl.Seal();
            return tpl;
        }

        public static ContextMenu CreateGlassContextMenu()
        {
            ContextMenu menu = new ContextMenu
            {
                Background = ContextMenuBgGradient,
                BorderBrush = IslandRimGradient,
                BorderThickness = new Thickness(1),
                Foreground = TextPrimaryBrush,
                FontFamily = SansFont,
                FontSize = 12.5,
                HasDropShadow = false
            };

            ControlTemplate tpl = new ControlTemplate(typeof(ContextMenu));
            FrameworkElementFactory outer = new FrameworkElementFactory(typeof(Border));
            outer.SetValue(Border.MarginProperty, new Thickness(2));
            outer.SetValue(Border.BorderBrushProperty, ShadowInnerBrush);
            outer.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            outer.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            outer.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(ContextMenu.BackgroundProperty));

            FrameworkElementFactory inner = new FrameworkElementFactory(typeof(Border));
            inner.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(ContextMenu.BorderBrushProperty));
            inner.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(ContextMenu.BorderThicknessProperty));
            inner.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            inner.SetValue(Border.PaddingProperty, new Thickness(4));

            FrameworkElementFactory host = new FrameworkElementFactory(typeof(StackPanel));
            host.SetValue(StackPanel.IsItemsHostProperty, true);
            host.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            inner.AppendChild(host);
            outer.AppendChild(inner);
            tpl.VisualTree = outer;
            tpl.Seal();

            menu.Template = tpl;
            return menu;
        }

        public static MenuItem CreateGlassMenuItem(string header, RoutedEventHandler onClick, bool isDestructive)
        {
            MenuItem item = new MenuItem
            {
                Header = header,
                Foreground = isDestructive ? DangerBrush : TextPrimaryBrush,
                FontFamily = SansFont,
                FontSize = 12.2,
                Padding = new Thickness(10, 6, 14, 6),
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(MenuItem));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(MenuItem.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, isDestructive ? DangerSoftHoverBrush : IconHoverBgBrush, "bd"));
            tpl.Triggers.Add(hover);

            tpl.Seal();
            item.Template = tpl;
            if (onClick != null) item.Click += onClick;
            return item;
        }

        public static Separator CreateGlassSeparator()
        {
            Separator sep = new Separator();
            ControlTemplate tpl = new ControlTemplate(typeof(Separator));
            FrameworkElementFactory line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(Border.HeightProperty, 1.0);
            line.SetValue(Border.BackgroundProperty, DividerBrush);
            line.SetValue(Border.MarginProperty, new Thickness(8, 4, 8, 4));
            tpl.VisualTree = line;
            tpl.Seal();
            sep.Template = tpl;
            return sep;
        }
    }

    internal static class MarkdownRenderer
    {
        private static readonly Regex HeadingRegex = new Regex(@"^(#{1,6})\s+(.+?)\s*$", RegexOptions.Compiled);
        private static readonly Regex BulletRegex = new Regex(@"^(\s*)[-*•]\s+(.+)$", RegexOptions.Compiled);
        private static readonly Regex NumberedRegex = new Regex(@"^(\s*)(\d+)[.)]\s+(.+)$", RegexOptions.Compiled);
        private static readonly Regex QuoteRegex = new Regex(@"^>\s?(.*)$", RegexOptions.Compiled);
        private static readonly Regex RuleRegex = new Regex(@"^\s*(?:[-*_]\s*){3,}$", RegexOptions.Compiled);
        private static readonly Regex FenceRegex = new Regex(@"^\s*```([a-zA-Z0-9_\-+#.]*)\s*$", RegexOptions.Compiled);

        // Order matters: code, links, bold, italic (avoiding intra-word underscores)
        private static readonly Regex InlineTokenRegex = new Regex(
            @"(`[^`\r\n]+`|\[[^\]]+\]\([^)]+\)|\*\*[^*\r\n]+\*\*|__[^_\r\n]+__|(?<!\*)\*[^*\r\n]+\*(?!\*)|(?<![\w_])_[^_\r\n]+_(?![\w_]))",
            RegexOptions.Compiled);

        private static readonly Regex LinkPartsRegex = new Regex(@"^\[([^\]]+)\]\([^)]+\)$", RegexOptions.Compiled);

        public static void Render(StackPanel host, string rawText)
        {
            if (host == null) return;
            host.Children.Clear();

            string source = DirectiveParser.StripControlTags(rawText);
            if (string.IsNullOrWhiteSpace(source)) return;

            string[] lines = source.Trim('\n').Split('\n');
            List<string> paragraphLines = new List<string>();
            List<string> quoteLines = new List<string>();
            List<string> codeLines = new List<string>();
            bool inCodeBlock = false;
            string codeLang = string.Empty;

            Action flushParagraph = delegate
            {
                if (paragraphLines.Count == 0) return;
                TextBlock tb = CreateBodyTextBlock();
                tb.Margin = new Thickness(0, 0, 0, 6);
                for (int j = 0; j < paragraphLines.Count; j++)
                {
                    if (j > 0) tb.Inlines.Add(new LineBreak());
                    AppendInlines(tb.Inlines, paragraphLines[j], UiTheme.BodyTextBrush);
                }
                host.Children.Add(tb);
                paragraphLines.Clear();
            };

            Action flushQuote = delegate
            {
                if (quoteLines.Count == 0) return;
                TextBlock tb = CreateBodyTextBlock();
                tb.Foreground = UiTheme.QuoteTextBrush;
                for (int j = 0; j < quoteLines.Count; j++)
                {
                    if (j > 0) tb.Inlines.Add(new LineBreak());
                    AppendInlines(tb.Inlines, quoteLines[j], UiTheme.QuoteTextBrush);
                }
                Border quoteBox = new Border
                {
                    BorderBrush = UiTheme.QuoteBarBrush,
                    BorderThickness = new Thickness(2, 0, 0, 0),
                    Padding = new Thickness(10, 1, 0, 1),
                    Margin = new Thickness(0, 4, 0, 6),
                    Child = tb
                };
                host.Children.Add(quoteBox);
                quoteLines.Clear();
            };

            Action flushCodeBlock = delegate
            {
                StackPanel codeStack = new StackPanel();
                if (!string.IsNullOrWhiteSpace(codeLang))
                {
                    codeStack.Children.Add(new TextBlock
                    {
                        Text = codeLang,
                        FontFamily = UiTheme.SmallFont,
                        FontSize = 10,
                        FontWeight = FontWeights.Medium,
                        Foreground = UiTheme.TextMutedBrush,
                        Margin = new Thickness(0, 0, 0, 4)
                    });
                }

                string codeContent = string.Join("\n", codeLines);
                TextBlock codeTb = new TextBlock
                {
                    Text = codeContent,
                    FontFamily = UiTheme.MonoFont,
                    FontSize = 11.4,
                    LineHeight = 16.5,
                    Foreground = UiTheme.CodeFgBrush,
                    TextWrapping = TextWrapping.NoWrap
                };

                ScrollViewer scroller = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false,
                    Content = codeTb
                };
                codeStack.Children.Add(scroller);

                Border codeBox = new Border
                {
                    Background = UiTheme.CodeBlockBgBrush,
                    BorderBrush = UiTheme.CodeBlockBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 4, 0, 6),
                    Child = codeStack
                };
                host.Children.Add(codeBox);
                codeLines.Clear();
                codeLang = string.Empty;
            };

            for (int i = 0; i < lines.Length; i++)
            {
                string rawLine = lines[i];

                Match fenceMatch = FenceRegex.Match(rawLine);
                if (fenceMatch.Success)
                {
                    flushParagraph();
                    flushQuote();
                    if (!inCodeBlock)
                    {
                        inCodeBlock = true;
                        codeLang = fenceMatch.Groups[1].Value.Trim();
                        codeLines.Clear();
                    }
                    else
                    {
                        inCodeBlock = false;
                        flushCodeBlock();
                    }
                    continue;
                }

                if (inCodeBlock)
                {
                    codeLines.Add(rawLine);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(rawLine))
                {
                    flushParagraph();
                    flushQuote();
                    continue;
                }

                if (RuleRegex.IsMatch(rawLine))
                {
                    flushParagraph();
                    flushQuote();
                    host.Children.Add(new Border
                    {
                        Height = 1,
                        Background = UiTheme.DividerBrush,
                        Margin = new Thickness(0, 4, 0, 8)
                    });
                    continue;
                }

                Match headingMatch = HeadingRegex.Match(rawLine.TrimStart());
                if (headingMatch.Success)
                {
                    flushParagraph();
                    flushQuote();
                    int level = headingMatch.Groups[1].Value.Length;
                    double fontSize = level == 1 ? 14.0 : (level == 2 ? 13.4 : 12.9);
                    TextBlock htb = new TextBlock
                    {
                        FontFamily = UiTheme.DisplayFont,
                        FontSize = fontSize,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = UiTheme.TextPrimaryBrush,
                        LineHeight = fontSize + 5.5,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, host.Children.Count == 0 ? 0 : 7, 0, 3)
                    };
                    AppendInlines(htb.Inlines, headingMatch.Groups[2].Value, UiTheme.TextPrimaryBrush);
                    host.Children.Add(htb);
                    continue;
                }

                Match quoteMatch = QuoteRegex.Match(rawLine.TrimStart());
                if (quoteMatch.Success)
                {
                    flushParagraph();
                    quoteLines.Add(quoteMatch.Groups[1].Value);
                    continue;
                }

                flushQuote();

                Match bulletMatch = BulletRegex.Match(rawLine);
                if (bulletMatch.Success)
                {
                    flushParagraph();
                    int nest = Math.Min(3, bulletMatch.Groups[1].Value.Replace("\t", "  ").Length / 2);
                    host.Children.Add(CreateListRow("•", 13.0, nest * 12.0, bulletMatch.Groups[2].Value));
                    continue;
                }

                Match numMatch = NumberedRegex.Match(rawLine);
                if (numMatch.Success)
                {
                    flushParagraph();
                    int nest = Math.Min(3, numMatch.Groups[1].Value.Replace("\t", "  ").Length / 2);
                    string marker = numMatch.Groups[2].Value + ".";
                    double markerW = marker.Length >= 3 ? 24.0 : 17.0;
                    host.Children.Add(CreateListRow(marker, markerW, nest * 12.0, numMatch.Groups[3].Value));
                    continue;
                }

                paragraphLines.Add(rawLine.Trim());
            }

            if (inCodeBlock && codeLines.Count > 0)
            {
                flushCodeBlock();
            }
            flushQuote();
            flushParagraph();

            // Remove trailing margin from the final block for tight balanced bottom padding
            if (host.Children.Count > 0)
            {
                FrameworkElement last = host.Children[host.Children.Count - 1] as FrameworkElement;
                if (last != null)
                {
                    last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);
                }
            }
        }

        private static FrameworkElement CreateListRow(string marker, double markerWidth, double indentLeft, string itemText)
        {
            Grid row = new Grid
            {
                Margin = new Thickness(indentLeft, 0, 0, 3.5)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(markerWidth) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock markerBlock = new TextBlock
            {
                Text = marker,
                FontFamily = UiTheme.SansFont,
                FontSize = 12.4,
                LineHeight = 19.2,
                Foreground = UiTheme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetColumn(markerBlock, 0);
            row.Children.Add(markerBlock);

            TextBlock bodyBlock = CreateBodyTextBlock();
            AppendInlines(bodyBlock.Inlines, itemText, UiTheme.BodyTextBrush);
            Grid.SetColumn(bodyBlock, 1);
            row.Children.Add(bodyBlock);

            return row;
        }

        private static TextBlock CreateBodyTextBlock()
        {
            return new TextBlock
            {
                FontFamily = UiTheme.SansFont,
                FontSize = 12.8,
                LineHeight = 19.2,
                Foreground = UiTheme.BodyTextBrush,
                TextWrapping = TextWrapping.Wrap
            };
        }

        public static void AppendInlines(InlineCollection inlines, string text, Brush baseForeground)
        {
            if (string.IsNullOrEmpty(text)) return;

            int pos = 0;
            MatchCollection matches = InlineTokenRegex.Matches(text);
            foreach (Match m in matches)
            {
                if (m.Index > pos)
                {
                    inlines.Add(new Run(text.Substring(pos, m.Index - pos)) { Foreground = baseForeground });
                }

                string token = m.Value;
                if (token.StartsWith("`") && token.EndsWith("`") && token.Length > 2)
                {
                    inlines.Add(new Run("\u2009" + token.Substring(1, token.Length - 2) + "\u2009")
                    {
                        FontFamily = UiTheme.MonoFont,
                        FontSize = 11.4,
                        Background = UiTheme.CodeBgBrush,
                        Foreground = UiTheme.CodeFgBrush
                    });
                }
                else if (token.StartsWith("["))
                {
                    Match linkMatch = LinkPartsRegex.Match(token);
                    string label = linkMatch.Success ? linkMatch.Groups[1].Value : token;
                    Run linkRun = new Run(label)
                    {
                        Foreground = UiTheme.TextPrimaryBrush,
                        TextDecorations = TextDecorations.Underline
                    };
                    inlines.Add(linkRun);
                }
                else if (((token.StartsWith("**") && token.EndsWith("**")) ||
                          (token.StartsWith("__") && token.EndsWith("__"))) && token.Length > 4)
                {
                    inlines.Add(new Run(token.Substring(2, token.Length - 4))
                    {
                        FontWeight = FontWeights.SemiBold,
                        Foreground = UiTheme.TextPrimaryBrush
                    });
                }
                else if (((token.StartsWith("*") && token.EndsWith("*")) ||
                          (token.StartsWith("_") && token.EndsWith("_"))) && token.Length > 2)
                {
                    inlines.Add(new Run(token.Substring(1, token.Length - 2))
                    {
                        FontStyle = FontStyles.Italic,
                        Foreground = baseForeground
                    });
                }
                else
                {
                    inlines.Add(new Run(token) { Foreground = baseForeground });
                }

                pos = m.Index + m.Length;
            }

            if (pos < text.Length)
            {
                inlines.Add(new Run(text.Substring(pos)) { Foreground = baseForeground });
            }
        }
    }
}

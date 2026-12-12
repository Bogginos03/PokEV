using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using PokEV.Engine.Theming;

namespace PokEV.Desktop.Infrastructure;

/// <summary>
/// Applies a <see cref="ThemeDefinition"/> to the live UI. The XAML is written for the light theme; every brush met
/// in the visual tree is replaced (SetCurrentValue, so bindings survive) by its themed counterpart, and text gets
/// at least the theme's contrast against the nearest background. Mapped brushes remember their source color, so
/// switching themes always starts from the original design.
/// </summary>
public static class ThemeApplier
{
    private sealed record Origin(Color Color);
    private sealed record GradientOrigin(Color[] Colors);
    private sealed record RadiusOrigin(CornerRadius Radius);
    private sealed record FontOrigin(FontFamily Family);

    private static readonly ConditionalWeakTable<Brush, Origin> SolidOrigins = new();
    private static readonly ConditionalWeakTable<Brush, GradientOrigin> GradientOrigins = new();
    private static readonly ConditionalWeakTable<Border, RadiusOrigin> RadiusOrigins = new();
    private static readonly ConditionalWeakTable<Window, FontOrigin> FontOrigins = new();
    private static readonly Dictionary<(Color, ColorRole, Color?), SolidColorBrush> Cache = [];
    private static readonly ConditionalWeakTable<FrameworkElement, object> Hooked = new();

    private static ThemeDefinition _theme = ThemeCatalog.Get(ThemeCatalog.DefaultThemeId);
    private static DispatcherTimer? _timer;
    private static bool _hooked;

    public static ThemeDefinition Current => _theme;

    private static bool IsIdentity => _theme.Id == ThemeCatalog.DefaultThemeId;

    public static void Apply(string? themeId)
    {
        _theme = ThemeCatalog.Get(themeId);
        Cache.Clear();

        if (!_hooked)
        {
            _hooked = true;
            // Popups, tooltips and newly generated items have their own trees: theme them as they load.
            EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((s, _) => { if (!IsIdentity || s is Window) Walk((DependencyObject)s, null); }));
        }

        // shortcut: brushes changed by bindings or style triggers are re-themed on a 250 ms sweep; a theme-aware
        // brush resource system would avoid the sweep but means rewriting ~500 hard-coded XAML colors.
        _timer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => SweepAll(), Dispatcher.CurrentDispatcher);
        if (IsIdentity) _timer.Stop(); else _timer.Start();

        SweepAll(); // also restores the originals when going back to the default theme
    }

    private static void SweepAll()
    {
        foreach (Window w in Application.Current.Windows)
        {
            Walk(w, null);
        }
    }

    private static void Walk(DependencyObject node, Color? background)
    {
        if (node is Window window)
        {
            ThemeWindow(window);
        }

        if (!IsIdentity && node is FrameworkElement fe) Hook(fe);

        switch (node)
        {
            case Control c:
                background = Remap(c, Control.BackgroundProperty, ColorRole.Background, background) ?? background;
                Remap(c, Control.BorderBrushProperty, ColorRole.Border, background);
                Remap(c, Control.ForegroundProperty, ColorRole.Foreground, background);
                break;
            case Border b:
                background = Remap(b, Border.BackgroundProperty, ColorRole.Background, background) ?? background;
                Remap(b, Border.BorderBrushProperty, ColorRole.Border, background);
                ThemeRadius(b);
                break;
            case Panel p:
                background = Remap(p, Panel.BackgroundProperty, ColorRole.Background, background) ?? background;
                break;
            case TextBlock t:
                background = Remap(t, TextBlock.BackgroundProperty, ColorRole.Background, background) ?? background;
                Remap(t, TextBlock.ForegroundProperty, ColorRole.Foreground, background);
                break;
            case Shape s:
                background = Remap(s, Shape.FillProperty, ColorRole.Background, background) ?? background;
                Remap(s, Shape.StrokeProperty, ColorRole.Border, background);
                break;
        }

        int count = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(node) : 0;
        for (int i = 0; i < count; i++)
        {
            Walk(VisualTreeHelper.GetChild(node, i), background);
        }

        // Popup content is not a visual child of the popup.
        if (node is Popup { Child: { } child })
        {
            Walk(child, background);
        }
    }

    /// <summary>
    /// Re-themes a brush the moment a binding or style trigger replaces it, so the raw light-design color
    /// (often a grey) never reaches the screen between two sweeps.
    /// </summary>
    private static void Hook(FrameworkElement e)
    {
        if (Hooked.TryGetValue(e, out _)) return;
        (DependencyProperty Prop, ColorRole Role)[] props = e switch
        {
            Control => [(Control.BackgroundProperty, ColorRole.Background), (Control.BorderBrushProperty, ColorRole.Border), (Control.ForegroundProperty, ColorRole.Foreground)],
            Border => [(Border.BackgroundProperty, ColorRole.Background), (Border.BorderBrushProperty, ColorRole.Border)],
            Panel => [(Panel.BackgroundProperty, ColorRole.Background)],
            TextBlock => [(TextBlock.BackgroundProperty, ColorRole.Background), (TextBlock.ForegroundProperty, ColorRole.Foreground)],
            Shape => [(Shape.FillProperty, ColorRole.Background), (Shape.StrokeProperty, ColorRole.Border)],
            _ => []
        };
        if (props.Length == 0) return;

        Hooked.Add(e, e);
        var subscriptions = new List<(DependencyPropertyDescriptor, EventHandler)>(props.Length);
        foreach (var (prop, role) in props)
        {
            var dpd = DependencyPropertyDescriptor.FromProperty(prop, e.GetType());
            if (dpd is null) continue;
            EventHandler handler = (_, _) => Remap(e, prop, role, role == ColorRole.Foreground ? BackgroundBehind(e) : null);
            dpd.AddValueChanged(e, handler);
            subscriptions.Add((dpd, handler));
        }

        // AddValueChanged holds the element strongly: release it when it leaves the tree (Loaded walks re-hook it).
        RoutedEventHandler? unloaded = null;
        unloaded = (_, _) =>
        {
            foreach (var (dpd, handler) in subscriptions) dpd.RemoveValueChanged(e, handler);
            e.Unloaded -= unloaded;
            Hooked.Remove(e);
        };
        e.Unloaded += unloaded;
    }

    private static Color? BackgroundBehind(DependencyObject? node)
    {
        for (; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : null)
        {
            var brush = node switch
            {
                Control c => c.Background,
                Border b => b.Background,
                Panel p => p.Background,
                TextBlock t => t.Background,
                _ => null
            };
            if (brush is SolidColorBrush { Color.A: 255 } s) return s.Color;
        }

        return null;
    }

    /// <summary>Re-themes one brush property; returns the resulting opaque color (for children's contrast), if any.</summary>
    private static Color? Remap(DependencyObject d, DependencyProperty prop, ColorRole role, Color? background)
    {
        if (d.GetValue(prop) is not Brush brush) return null;

        if (brush is SolidColorBrush solid)
        {
            bool known = SolidOrigins.TryGetValue(solid, out var o);
            Color original = known ? o!.Color : solid.Color;
            if (original.A == 0) return null;
            if (IsIdentity && !known) return original.A == 255 ? original : null;

            var target = Themed(original, role, background);
            if (!ReferenceEquals(target, solid)) d.SetCurrentValue(prop, target);
            return original.A == 255 ? target.Color : null;
        }

        if (brush is GradientBrush gradient)
        {
            if (!GradientOrigins.TryGetValue(gradient, out var go))
            {
                if (IsIdentity) return null;
                go = new GradientOrigin(gradient.GradientStops.Select(s => s.Color).ToArray());
                gradient = gradient.IsFrozen ? (GradientBrush)gradient.Clone() : gradient;
                GradientOrigins.AddOrUpdate(gradient, go);
                d.SetCurrentValue(prop, gradient);
            }

            for (int i = 0; i < gradient.GradientStops.Count && i < go.Colors.Length; i++)
            {
                gradient.GradientStops[i].Color = IsIdentity ? go.Colors[i] : MapColor(go.Colors[i], role);
            }

            return null;
        }

        return null;
    }

    private static SolidColorBrush Themed(Color original, ColorRole role, Color? background)
    {
        var key = (original, role, role == ColorRole.Foreground ? background : null);
        if (Cache.TryGetValue(key, out var cached)) return cached;

        SolidColorBrush brush;
        if (IsIdentity)
        {
            brush = new SolidColorBrush(original);
        }
        else
        {
            var mapped = MapColor(original, role);
            // Text keeps the theme's contrast against what is actually behind it (matrix cells, badges, tints).
            if (role == ColorRole.Foreground && background is Color bg)
            {
                var fixedRgb = ThemeCatalog.EnsureContrast(ToRgb(mapped), ToRgb(bg), _theme.MinTextContrast);
                mapped = Color.FromArgb(original.A, fixedRgb.R, fixedRgb.G, fixedRgb.B);
            }

            brush = new SolidColorBrush(mapped);
        }

        Cache[key] = brush;

        SolidOrigins.AddOrUpdate(brush, new Origin(original));
        return brush;
    }

    private static Color MapColor(Color c, ColorRole role)
    {
        var m = ThemeCatalog.Map(_theme, ToRgb(c), role);
        return Color.FromArgb(c.A, m.R, m.G, m.B);
    }

    private static Rgb ToRgb(Color c) => new(c.R, c.G, c.B);

    private static void ThemeRadius(Border b)
    {
        if (!RadiusOrigins.TryGetValue(b, out var origin))
        {
            if (b.CornerRadius == default) return;
            origin = new RadiusOrigin(b.CornerRadius);
            RadiusOrigins.AddOrUpdate(b, origin);
        }

        // The design uses 6–10 px corners; a theme with smaller corners caps them (Rétro: square, Futuriste: 2 px).
        double max = _theme.CardCornerRadius;
        var r = origin.Radius;
        var target = max >= 10 ? r : new CornerRadius(Math.Min(r.TopLeft, max), Math.Min(r.TopRight, max), Math.Min(r.BottomRight, max), Math.Min(r.BottomLeft, max));
        if (b.CornerRadius != target) b.SetCurrentValue(Border.CornerRadiusProperty, target);
    }

    private static void ThemeWindow(Window w)
    {
        if (!FontOrigins.TryGetValue(w, out var origin))
        {
            origin = new FontOrigin(w.FontFamily);
            FontOrigins.AddOrUpdate(w, origin);
        }

        var family = IsIdentity ? origin.Family : new FontFamily(_theme.FontFamily);
        if (!Equals(w.FontFamily, family)) w.SetCurrentValue(Control.FontFamilyProperty, family);

        // Window.Background is often set on the window itself (not a Control in the walk above when it's the root).
        if (w.Background is null) w.SetCurrentValue(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA)));
    }
}

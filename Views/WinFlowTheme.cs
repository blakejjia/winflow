using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using SystemColors = System.Windows.SystemColors;

namespace WinFlow.Views;

/// <summary>
/// Keeps the design tokens in Views/Theme.xaml in step with the app theme.
/// WPF has no native ThemeDictionaries, so — exactly like the tray menu —
/// the theme-aware brushes are overwritten in Application.Resources whenever
/// ApplicationThemeManager reports a change. All lookups are DynamicResource,
/// so every surface updates in place.
/// </summary>
internal static class WinFlowTheme
{
    private static bool _hooked;

    /// <summary>Call once at startup, before the first window is shown.</summary>
    public static void Initialize()
    {
        if (_hooked) return;
        _hooked = true;
        ApplicationThemeManager.Changed += (_, _) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(Apply);
        Apply();
    }

    public static void Apply()
    {
        var res = System.Windows.Application.Current?.Resources;
        if (res == null) return;

        bool dark = ApplicationThemeManager.GetAppTheme() != ApplicationTheme.Light;
        bool highContrast = SystemParameters.HighContrast;

        void Set(string key, string hex) =>
            res[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        Set("WorkspaceBrush", highContrast ? SystemColors.WindowColor.ToString() : dark ? "#181A1D" : "#F5F6F8");
        Set("FlowAccentBrush", highContrast ? SystemColors.WindowTextColor.ToString() : dark ? "#55E4BF" : "#007755");
        Set("FlowTintBrush", highContrast ? SystemColors.WindowColor.ToString() : dark ? "#173B35" : "#E8F5EF");
        Set("CanvasBrush", highContrast ? SystemColors.WindowColor.ToString() : dark ? "#1E2024" : "#FFFFFF");
        Set("RuleBrush", highContrast ? SystemColors.WindowTextColor.ToString() : dark ? "#383B42" : "#E6E7EB");
        Set("TextFillColorPrimaryBrush", highContrast ? SystemColors.WindowTextColor.ToString() : dark ? "#F4F4F5" : "#18181B");
        Set("TextFillColorSecondaryBrush", highContrast ? SystemColors.WindowTextColor.ToString() : dark ? "#D4D4D8" : "#52525B");
        Set("TextFillColorTertiaryBrush", highContrast ? SystemColors.WindowTextColor.ToString() : dark ? "#B4B4BD" : "#686872");
        if (highContrast)
        {
            // System colors only: the user's contrast palette must win everywhere.
            res["HeroBackgroundBrush"] = SystemColors.WindowBrush;
            res["HeroBorderBrush"] = SystemColors.WindowTextBrush;
            res["HeroTextBrush"] = SystemColors.WindowTextBrush;
            res["HeroSecondaryTextBrush"] = SystemColors.WindowTextBrush;
            res["KeycapBackgroundBrush"] = SystemColors.WindowBrush;
            res["KeycapBorderBrush"] = SystemColors.WindowTextBrush;
            res["KeycapTextBrush"] = SystemColors.WindowTextBrush;
            res["HeroIconBadgeBackgroundBrush"] = SystemColors.WindowBrush;
            res["SummaryCardBackgroundBrush"] = SystemColors.WindowBrush;
            res["SummaryCardBorderBrush"] = SystemColors.WindowTextBrush;
            return;
        }

        if (dark)
        {
            Set("HeroBackgroundBrush", "#272B30");
            Set("HeroBorderBrush", "#18FFFFFF");
            Set("HeroTextBrush", "#F5FFFFFF");
            Set("HeroSecondaryTextBrush", "#B3FFFFFF");
            Set("KeycapBackgroundBrush", "#1AFFFFFF");
            Set("KeycapBorderBrush", "#2AFFFFFF");
            Set("KeycapTextBrush", "#E6FFFFFF");
        }
        else
        {
            Set("HeroBackgroundBrush", "#F7F9F8");
            Set("HeroBorderBrush", "#E6E7EB");
            Set("HeroTextBrush", "#E4000000");
            Set("HeroSecondaryTextBrush", "#52525B");
            Set("KeycapBackgroundBrush", "#FFFFFF");
            Set("KeycapBorderBrush", "#24000000");
            Set("KeycapTextBrush", "#C8000000");
        }

        // Accent-derived tints track the current Windows accent.
        if (res["SystemAccentColorSecondary"] is Color accent)
        {
            Set("HeroIconBadgeBackgroundBrush", dark ? "#29504A" : "#DCF2E9");
            res["SummaryCardBackgroundBrush"] = Tint(accent, 0.07);
            res["SummaryCardBorderBrush"] = Tint(accent, 0.22);
        }
    }

    private static SolidColorBrush Tint(Color color, double opacity) =>
        new(color) { Opacity = opacity };
}
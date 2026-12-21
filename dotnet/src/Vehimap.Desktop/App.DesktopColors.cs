// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Vehimap.Desktop;

public partial class App
{
    private void InitializeDesktopColors()
    {
        var settings = PlatformSettings;
        void Refresh() => ApplyDesktopColors(settings?.GetColorValues().ContrastPreference == ColorContrastPreference.High);

        ActualThemeVariantChanged += (_, _) => Refresh();
        if (settings is not null)
        {
            settings.ColorValuesChanged += (_, _) => Refresh();
        }

        Refresh();
    }

    internal void ApplyDesktopColors(bool highContrast)
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var paper = dark ? Brushes.Black : Brushes.White;
        var ink = dark ? Brushes.White : Brushes.Black;
        ISolidColorBrush Color(string lightColor, string darkColor) =>
            SolidColorBrush.Parse(dark ? darkColor : lightColor);

        // Keep list item backgrounds translucent so Fluent selection remains visible.
        Resources["PanelTint"] = highContrast ? Brushes.Transparent : Color("#10203040", "#10FFFFFF");
        Resources["SecondaryTextOpacity"] = highContrast ? 1d : 0.88d;
        Resources["PanelOutline"] = highContrast ? ink : Color("#526270", "#A9BDCD");
        Resources["ErrorText"] = highContrast ? ink : Color("#980F24", "#FFB4B4");
        Resources["MessageSurface"] = highContrast ? paper : Color("#F3F6F9", "#1C2B38");
        Resources["MessageText"] = ink;
        Resources["TabSurface"] = highContrast ? paper : Color("#EFF3F6", "#27303B");
        Resources["TabSelectedSurface"] = highContrast ? paper : Color("#DCEBFB", "#183854");
        Resources["TabFocusOutline"] = highContrast ? ink : Color("#003D78", "#FFDF72");
    }
}

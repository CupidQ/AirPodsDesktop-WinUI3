using System.Xml.Linq;
using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class ThemeTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Normal, pressed and hover button text meets 4.5 to 1 in both themes", () =>
        {
            foreach (var colors in Palettes())
            {
                Contrast(colors, "ActionBackgroundBrush", "OnBrandBrush", 4.5);
                foreach (string state in new[] { "Fill", "Hover", "Press" })
                    Contrast(colors, "Action" + state + "Color", "ActionInkColor", 4.5);
                foreach (var phase in new[] { "", "Pressed", "PointerOver" })
                    Contrast(colors, "AccentButtonBackground" + phase, "AccentButtonForeground" + phase, 4.5);
            }
        });
        check("Battery and link ink stays clear on card, page and badge surfaces", () =>
        {
            foreach (var colors in Palettes())
            {
                foreach (var background in new[] { "PageBackgroundBrush", "SurfaceBrush", "HeroBrush" })
                    Contrast(colors, background, "BrandBrush", 4.5);
                foreach (var role in new[] { "PowerOkBrush", "PowerLowBrush", "BrandBrush" })
                    Contrast(colors, "SurfaceBrush", role, 3);
            }
        });
        check("High contrast preserves all relevant semantic brushes and uses Windows colors", () =>
        {
            var dict = Document().Descendants().Single(e => (string?)e.Attribute(X + "Key") == "HighContrast");
            var set = dict.Elements().ToDictionary(e => e.Attribute(X + "Key")!.Value, e =>
                e.Attribute("Color")?.Value ?? e.Attribute("ResourceKey")!.Value);
            foreach (var phase in new[] { "Fill", "Hover", "Press" })
                Equal("SystemColorHighlightColor", set["Action" + phase + "Color"]);
            Equal("SystemColorHighlightTextColor", set["ActionInkColor"]);
            foreach (var key in new[] { "PageBackgroundBrush", "SurfaceBrush", "BrandBrush", "PowerOkBrush", "PowerLowBrush", "DeviceStageBrush", "SoftStrokeBrush" })
                Equal(true, set[key].StartsWith("{ThemeResource SystemColor", StringComparison.Ordinal));
            Equal("{ThemeResource SystemColorHighlightTextColor}", set["OnBrandBrush"]);
            Equal("{ThemeResource SystemColorHighlightColor}", set["ActionBackgroundBrush"]);
        });
    }

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument Document()
    {
        using var stream = typeof(ThemeTests).Assembly.GetManifestResourceStream("Theme.xaml");
        return XDocument.Load(stream!);
    }

    private static IEnumerable<Dictionary<string, double>> Palettes()
    {
        var document = Document();
        foreach (var theme in new[] { "Light", "Default" })
        {
            var palette = document.Descendants().Single(e => (string?)e.Attribute(X + "Key") == theme);
            var solid = palette.Elements().Where(e => e.Attribute("Color")?.Value.StartsWith('#') == true)
                .ToDictionary(e => e.Attribute(X + "Key")!.Value, e => Luminance(e.Attribute("Color")!.Value));
            foreach (var color in palette.Elements().Where(x => x.Name.LocalName == "Color"))
                solid.Add(color.Attribute(X + "Key")!.Value, Luminance(color.Value));
            yield return solid;
        }
    }

    private static double Luminance(string hex)
    {
        double Linear(int start)
        {
            var c = Convert.ToByte(hex.Substring(start, 2), 16) / 255d;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        return .2126 * Linear(1) + .7152 * Linear(3) + .0722 * Linear(5);
    }

    private static void Contrast(Dictionary<string, double> colors, string background, string foreground, double minimum)
    {
        var a = colors[background];
        var b = colors[foreground];
        double ratio = (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
        if (ratio < minimum) throw new InvalidOperationException($"{background}/{foreground} = {ratio:F2}");
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>The bundled fonts must really be the ones drawn: WPF falls back silently otherwise.</summary>
[TestClass]
public sealed class ThemeTypographyTests
{
    [TestMethod]
    public void BundledFonts_ResolveEveryUsedWeight() => RunWithTheme(theme =>
    {
        (string Key, FontWeight Weight, FontStretch Stretch)[] used =
        [
            ("FrameHubFontFamily", FontWeights.Normal, FontStretches.Normal),
            ("FrameHubFontFamily", FontWeights.Medium, FontStretches.Normal),
            ("FrameHubFontFamily", FontWeights.SemiBold, FontStretches.Normal),
            ("FrameHubFontFamily", FontWeights.Bold, FontStretches.Normal),
            ("FrameHubDisplayFontFamily", FontWeights.SemiBold, FontStretches.Condensed),
            ("FrameHubDisplayFontFamily", FontWeights.Bold, FontStretches.Condensed),
            ("FrameHubMetricFontFamily", FontWeights.Bold, FontStretches.Condensed)
        ];

        foreach ((string key, FontWeight weight, FontStretch stretch) in used)
        {
            var typeface = new Typeface((FontFamily)theme[key]!, FontStyles.Normal, weight, stretch);

            Assert.IsTrue(typeface.TryGetGlyphTypeface(out GlyphTypeface glyphs), $"{key} {weight} has no face.");
            Assert.IsTrue(glyphs.FontUri.OriginalString.Contains("assets/fonts/", StringComparison.OrdinalIgnoreCase),
                $"{key} {weight} fell back to {glyphs.FontUri}.");
            Assert.AreEqual(weight, glyphs.Weight, $"{key} {weight} is not a real face of that weight.");
            Assert.AreEqual(stretch, glyphs.Stretch, $"{key} {weight} is not drawn at its intended width.");
            foreach (char character in "ąćęłńóśźżĄĆĘŁŃÓŚŹŻ0123456789")
            {
                Assert.IsTrue(glyphs.CharacterToGlyphMap.ContainsKey(character), $"{key} lacks '{character}'.");
            }
        }
    });

    [TestMethod]
    public void DisplayAndMetricStyles_AskForTheCondensedFace() => RunWithTheme(theme =>
    {
        foreach (string key in new[] { "PageTitleText", "ChapterTitleText", "MetricText", "SecondaryMetricText" })
        {
            var text = new TextBlock { Style = (Style)theme[key]! };

            Assert.AreEqual(FontStretches.Condensed, text.FontStretch, $"{key} would draw with the normal width.");
        }
    });

    [TestMethod]
    public void NumericStyles_UseEqualWidthDigits() => RunWithTheme(theme =>
    {
        foreach (string key in new[] { "TableNumericText", "MetricText", "SecondaryMetricText" })
        {
            double Width(string digits)
            {
                var text = new TextBlock { Style = (Style)theme[key]!, Text = digits, HorizontalAlignment = HorizontalAlignment.Left };
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return text.DesiredSize.Width;
            }

            Assert.AreEqual(Width("00000000"), Width("11111111"), 0.5, $"{key} must use tabular figures.");
        }
    });

    [TestMethod]
    public void ButtonCaptions_DrawWithTheBundledFont() => RunWithTheme(theme =>
    {
        foreach (string key in new[] { "PrimaryButton", "SecondaryButton", "ToolbarButton" })
        {
            var button = new Button { Style = (Style)theme[key]!, Content = "Caption" };
            button.Measure(new Size(400, 100));
            button.Arrange(new Rect(button.DesiredSize));
            button.UpdateLayout();

            TextBlock caption = Descendants(button).OfType<TextBlock>().Single();

            StringAssert.Contains(caption.FontFamily.Source, "#Barlow", $"{key} draws with {caption.FontFamily.Source}.");
        }
    });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void RunWithTheme(Action<ResourceDictionary> assert)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null) new FrameHub.App.App().InitializeComponent();
                var theme = new ResourceDictionary();
                foreach (string name in new[] { "Colors", "Typography", "Controls" })
                {
                    theme.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri($"/FrameHub.App;component/Themes/{name}.xaml", UriKind.Relative)
                    });
                }

                assert(theme);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "Theme check timed out.");
        if (failure is not null) Assert.Fail(failure.ToString());
    }
}

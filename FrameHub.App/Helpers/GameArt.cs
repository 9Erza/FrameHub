using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Logging;
using FrameworkElement = System.Windows.FrameworkElement;
using Image = System.Windows.Controls.Image;

namespace FrameHub.App.Helpers;

/// <summary>
/// Loads a game's art into an Image once the element exists. The element holds the only reference,
/// so art of tiles that scrolled away is bounded by <see cref="GameIconCache"/> alone.
/// </summary>
public static class GameArt
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.RegisterAttached(
        "Item", typeof(LibraryItem), typeof(GameArt), new PropertyMetadata(null, OnItemChanged));

    /// <summary>Margin around an icon shown where a portrait cover would fill the whole frame.</summary>
    public static readonly DependencyProperty IconInsetProperty = DependencyProperty.RegisterAttached(
        "IconInset", typeof(Thickness), typeof(GameArt), new PropertyMetadata(default(Thickness)));

    /// <summary>Washes the panel around an icon with the icon's own colour, where no cover fills it.</summary>
    public static readonly DependencyProperty TintsFrameProperty = DependencyProperty.RegisterAttached(
        "TintsFrame", typeof(bool), typeof(GameArt), new PropertyMetadata(false));

    public static bool GetTintsFrame(DependencyObject element) => (bool)element.GetValue(TintsFrameProperty);
    public static void SetTintsFrame(DependencyObject element, bool value) => element.SetValue(TintsFrameProperty, value);

    // Keyed weakly, so a tint lives exactly as long as the cached icon it was read from.
    private static readonly ConditionalWeakTable<BitmapSource, System.Windows.Media.Brush> Tints = new();

    /// <summary>Clips an element to rounded corners at whatever size it is laid out.</summary>
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.RegisterAttached(
        "CornerRadius", typeof(double), typeof(GameArt), new PropertyMetadata(0d, OnCornerRadiusChanged));

    public static double GetCornerRadius(DependencyObject element) => (double)element.GetValue(CornerRadiusProperty);
    public static void SetCornerRadius(DependencyObject element, double value) => element.SetValue(CornerRadiusProperty, value);

    public static LibraryItem? GetItem(DependencyObject element) => (LibraryItem?)element.GetValue(ItemProperty);
    public static void SetItem(DependencyObject element, LibraryItem? value) => element.SetValue(ItemProperty, value);
    public static Thickness GetIconInset(DependencyObject element) => (Thickness)element.GetValue(IconInsetProperty);
    public static void SetIconInset(DependencyObject element, Thickness value) => element.SetValue(IconInsetProperty, value);

    /// <summary>Up to two initials, for a game without any local picture.</summary>
    public static string Initials(string? name)
    {
        var letters = (name ?? string.Empty)
            .Split([' ', '-', ':', '_', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(word => char.IsLetterOrDigit(word[0]))
            .Take(2)
            .Select(word => char.ToUpperInvariant(word[0]));
        return string.Concat(letters);
    }

    private static void OnCornerRadiusChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not FrameworkElement target) return;
        target.SizeChanged -= Clip;
        target.SizeChanged += Clip;
    }

    private static void Clip(object sender, SizeChangedEventArgs e)
    {
        var target = (FrameworkElement)sender;
        double radius = GetCornerRadius(target);
        target.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
    }

    private static async void OnItemChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Image image) return;
        Show(image, null);
        if (e.NewValue is not LibraryItem item) return;

        try
        {
            ImageSource? art = await GameIconCache.LoadArtAsync(item);
            // The tile may show another game by the time the decode finishes.
            if (ReferenceEquals(GetItem(image), item)) Show(image, art);
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Debug($"Game art could not be loaded: {ex.Message}");
        }
    }

    private static void Show(Image image, ImageSource? art)
    {
        bool portrait = art is BitmapSource bitmap && bitmap.PixelHeight > bitmap.PixelWidth;
        image.Stretch = portrait ? Stretch.UniformToFill : Stretch.Uniform;
        image.Margin = portrait ? default : GetIconInset(image);
        image.Source = art;
        TintFrame(image, portrait ? null : art as BitmapSource);
    }

    private static void TintFrame(Image image, BitmapSource? icon)
    {
        if (!GetTintsFrame(image) || image.Parent is not System.Windows.Controls.Panel frame) return;
        frame.Background = icon is null || SystemParameters.HighContrast ? null : Tints.GetValue(icon, CreateTint);
    }

    /// <summary>A dim top-to-bottom wash of the icon's dominant colour.</summary>
    internal static System.Windows.Media.Brush CreateTint(BitmapSource icon)
    {
        var colour = DominantColour(icon);
        var wash = new LinearGradientBrush(
            System.Windows.Media.Color.FromArgb(0x5C, colour.R, colour.G, colour.B),
            System.Windows.Media.Color.FromArgb(0x1F, colour.R, colour.G, colour.B), 90);
        wash.Freeze();
        return wash;
    }

    private static System.Windows.Media.Color DominantColour(BitmapSource icon)
    {
        int stride = icon.PixelWidth * 4;
        var pixels = new byte[stride * icon.PixelHeight];
        new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, stride, 0);

        double red = 0, green = 0, blue = 0, total = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            // Saturated pixels carry an icon's identity; white and black plates should not decide.
            int chroma = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]))
                - Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
            double weight = pixels[i + 3] * (chroma + 1.0);
            blue += pixels[i] * weight;
            green += pixels[i + 1] * weight;
            red += pixels[i + 2] * weight;
            total += weight;
        }

        return total == 0 ? Colors.Transparent
            : System.Windows.Media.Color.FromRgb((byte)(red / total), (byte)(green / total), (byte)(blue / total));
    }
}

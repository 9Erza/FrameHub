using System.Windows;
using System.Windows.Controls;

namespace FrameHub.App.Controls;

public enum NoticeSeverity { Error, Warning, Success }

/// <summary>
/// A problem shown above the view it concerns: what happened, what to do next, and the actions as
/// content. An empty title hides it. The template lives in Themes/Controls.xaml.
/// </summary>
public sealed class NoticeBanner : ContentControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(NoticeBanner), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DetailProperty =
        DependencyProperty.Register(nameof(Detail), typeof(string), typeof(NoticeBanner), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SeverityProperty =
        DependencyProperty.Register(nameof(Severity), typeof(NoticeSeverity), typeof(NoticeBanner), new PropertyMetadata(NoticeSeverity.Error));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string Detail { get => (string)GetValue(DetailProperty); set => SetValue(DetailProperty, value); }

    public NoticeSeverity Severity { get => (NoticeSeverity)GetValue(SeverityProperty); set => SetValue(SeverityProperty, value); }
}

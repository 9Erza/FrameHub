using FrameHub.App.Helpers;

namespace FrameHub.App.ViewModels.Library;

/// <summary>One library filter with the number of games it matches.</summary>
public sealed class LibraryFilterChip : ViewModelBase
{
    private string _label = string.Empty;
    private int _count;

    public string Label
    {
        get => _label;
        set { if (SetProperty(ref _label, value)) OnPropertyChanged(nameof(Text)); }
    }

    public int Count
    {
        get => _count;
        set { if (SetProperty(ref _count, value)) OnPropertyChanged(nameof(Text)); }
    }

    public string Text => $"{Label} · {Count}";

    public override string ToString() => Text;
}

namespace FrameHub.App.Helpers;

/// <summary>
/// Picks the localization key suffix for a counted noun. Polish needs three forms; English uses the
/// "Few" and "Many" keys for the same plural text.
/// </summary>
public static class PluralForm
{
    public static string Of(int count) => count == 1 ? "One"
        : count % 10 is >= 2 and <= 4 && count % 100 is < 12 or > 14 ? "Few"
        : "Many";
}

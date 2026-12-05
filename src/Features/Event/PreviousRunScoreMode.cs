namespace BetterRewards.Features.Event;

/// <summary>
/// Compares game-mode names from <c>GameMode.ToString()</c>.
/// <para>
/// Integer values cannot be used: 0.111 stored Custom as 3, and later builds reuse 3 for Dread.
/// Names are stable across those builds. A missing or <c>None</c> current mode keeps the old
/// unfiltered lookup; a missing history mode never matches a known current mode, so Standard
/// scores cannot leak into Blitz or Dread.
/// </para>
/// </summary>
internal static class PreviousRunScoreMode
{
    public static bool IsSameMode(string? currentModeName, string? historyModeName)
    {
        var current = Normalize(currentModeName);
        if (current == null)
        {
            return true;
        }

        var history = Normalize(historyModeName);
        if (history == null)
        {
            return false;
        }

        return string.Equals(current, history, StringComparison.Ordinal);
    }

    public static string? Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || string.Equals(name, "None", StringComparison.Ordinal))
        {
            return null;
        }

        return name;
    }
}

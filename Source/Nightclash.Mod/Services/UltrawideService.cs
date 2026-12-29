namespace Nightclash.Mod.Services;

/// <summary>
/// The ultrawide fix: no black bars on a screen wider (or narrower) than 16:9 (DisplayRepository). On at startup, and the
/// console's `ultrawide on | off`; each answer is one line for the log or the console.
/// </summary>
public static class UltrawideService
{
    /// <summary>
    /// Turns the fix on or off; the line says what happened.
    /// </summary>
    public static string Set(bool on)
    {
        bool? now = DisplayRepository.IsFullWindowPictureOn();
        if (now is null)
            return "[ULTRAWIDE] the 16:9 check is not the one of game 1.03.3 (another game version?): left alone";
        if (now == on)
            return $"[ULTRAWIDE] already {(on ? "on (another mod?)" : "off")}";
        if (!DisplayRepository.UpdateFullWindowPicture(on))
            return "[ULTRAWIDE] the 16:9 check could not be changed (the log says why)";
        return $"[ULTRAWIDE] {(on ? "on" : "off")}: takes effect the next time the display settings are applied";
    }

    /// <summary>
    /// The fix now, for the console.
    /// </summary>
    public static string Describe() => DisplayRepository.IsFullWindowPictureOn() switch
    {
        true => "[ULTRAWIDE] on",
        false => "[ULTRAWIDE] off",
        null => "[ULTRAWIDE] unknown: the 16:9 check is not the one of game 1.03.3",
    };
}

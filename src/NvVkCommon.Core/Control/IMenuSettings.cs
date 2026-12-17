using NvVkCommon.Core.Settings;

namespace NvVkCommon.Core.Control;

/// <summary>
/// What a layer's menu asks of the settings of the game it is open in, apart from their values: to keep them, to take
/// changes back, and to make a key the hotkey. Called by the thread that presents, in the middle of a frame of the menu:
/// none may block or throw. One that cannot be done is answered with <see cref="ControlResult.Error"/>.
/// </summary>
public interface IMenuSettings
{
    /// <summary>Something has been changed while the game runs and not been saved.</summary>
    bool HasChanges { get; }

    /// <summary>Writes the changes to the settings: this game's, or every game's.</summary>
    ControlResult Save(bool game);

    /// <summary>Takes back the change made to one setting, or every change when <paramref name="key"/> is null.</summary>
    ControlResult Unset(string? key);

    /// <summary>Makes a key one of the two hotkeys, and keeps it.</summary>
    ControlResult SetHotkey(Hotkey which, KeyChord chord);

    /// <summary>Brings back the default hotkeys, and keeps them.</summary>
    ControlResult DefaultHotkeys();
}

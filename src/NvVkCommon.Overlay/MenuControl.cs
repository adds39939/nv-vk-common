using NvVkCommon.Core.Settings;

namespace NvVkCommon.Overlay;

/// <summary>How a value is changed.</summary>
public enum MenuControlKind
{
    /// <summary>On or off: 1 or 0.</summary>
    Toggle = 0,

    /// <summary>One of a few names: its place among <see cref="MenuControl.Choice(int)"/>.</summary>
    Choice,

    /// <summary>A number between two limits, in steps.</summary>
    Slider,

    /// <summary>
    /// A hotkey, shown by its name (<see cref="MenuModel.KeyName"/>). Pressed, it listens for the next key pressed,
    /// which the host hears and makes the hotkey: 1 while it listens, 0 otherwise.
    /// </summary>
    Key,
}

/// <summary>
/// One control of the menu: a value, how it is changed, and between what limits. Made once, with the two functions that
/// read and write the value (<see cref="Toggle"/>, <see cref="Choice(string, string[], Func{int}, Action{int}, Func{bool})"/>,
/// <see cref="Slider"/>), and from then on held to its limits and steps whoever sets it. The text is UTF-8 with a zero
/// after it, ready for a toolkit that takes C strings, so that drawing the menu makes no string.
/// </summary>
public sealed class MenuControl
{
    private static readonly string[] NoChoices = [];

    private readonly byte[] _label;
    private readonly byte[] _unit;
    private readonly byte[][] _choices;
    private readonly Func<float> _get;
    private readonly Action<float> _set;
    private readonly Func<bool>? _shown;

    private MenuControl(MenuControlKind kind, string label, float minimum, float maximum, float step, int decimals, string unit, string[] choices, Func<float> get, Action<float> set, Func<bool>? shown)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        Kind = kind;
        Name = label;
        _label = MenuText.Terminated(label);
        Minimum = minimum;
        Maximum = maximum;
        Step = step;
        Decimals = decimals;
        _unit = MenuText.Terminated(unit);
        _choices = Array.ConvertAll(choices, MenuText.Terminated);
        _get = get;
        _set = set;
        _shown = shown;

        // printf's form, which is what the toolkit takes: "%.0f nits", and "%.0f%%" for a percentage, whose sign
        // follows the number without a space.
        var after = unit.Length == 0 ? "" : unit == "%" ? "%%" : " " + unit.Replace("%", "%%", StringComparison.Ordinal);
        Format = MenuText.Terminated($"%.{decimals}f{after}");
    }

    public MenuControlKind Kind { get; }

    /// <summary>The label as a string, for logs and tests.</summary>
    public string Name { get; }

    /// <summary>The label: UTF-8, followed in memory by a zero that the span does not count.</summary>
    public ReadOnlySpan<byte> Label => _label.AsSpan(0, _label.Length - 1);

    /// <summary>The least value: 0 for a toggle and a choice.</summary>
    public float Minimum { get; }

    /// <summary>The greatest value: 1 for a toggle, the last place for a choice.</summary>
    public float Maximum { get; }

    /// <summary>What one press of a key changes the value by. A value is always the minimum and a whole number of steps.</summary>
    public float Step { get; }

    /// <summary>How many digits after the point a slider's value is shown with.</summary>
    public int Decimals { get; }

    /// <summary>What a slider's value is a number of ("nits"), or nothing: UTF-8, followed in memory by a zero that the span does not count.</summary>
    public ReadOnlySpan<byte> Unit => _unit.AsSpan(0, _unit.Length - 1);

    /// <summary>How many names a choice has.</summary>
    public int ChoiceCount => _choices.Length;

    /// <summary>Which hotkey a key control is for.</summary>
    public Hotkey Hotkey { get; private init; }

    /// <summary>The value as a number: 0 or 1 for a toggle, the place of the name for a choice.</summary>
    public float Value => _get();

    /// <summary>The control is shown now. One that is not has its value all the same.</summary>
    public bool IsShown => _shown is null || _shown();

    /// <summary>How the toolkit writes a slider's value.</summary>
    internal byte[] Format { get; }

    /// <summary>A tick box.</summary>
    /// <param name="label">What it is called.</param>
    /// <param name="get">Whether it is ticked.</param>
    /// <param name="set">Ticks or unticks it.</param>
    /// <param name="shown">Whether it is shown now; null for one that always is.</param>
    public static MenuControl Toggle(string label, Func<bool> get, Action<bool> set, Func<bool>? shown = null)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        return new(MenuControlKind.Toggle, label, 0, 1, 1, 0, "", NoChoices, () => get() ? 1f : 0f, value => set(value != 0f), shown);
    }

    /// <summary>A list one of whose names is chosen.</summary>
    /// <param name="label">What it is called.</param>
    /// <param name="choices">The names: an enum's values, say, in their order.</param>
    /// <param name="get">The place of the name that is chosen, from 0.</param>
    /// <param name="set">Chooses a name by its place.</param>
    /// <param name="shown">Whether it is shown now; null for one that always is.</param>
    public static MenuControl Choice(string label, string[] choices, Func<int> get, Action<int> set, Func<bool>? shown = null)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentOutOfRangeException.ThrowIfZero(choices.Length);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        return new(MenuControlKind.Choice, label, 0, choices.Length - 1, 1, 0, "", choices, () => get(), value => set((int)value), shown);
    }

    /// <summary>A slider.</summary>
    /// <param name="label">What it is called.</param>
    /// <param name="minimum">The least value.</param>
    /// <param name="maximum">The greatest.</param>
    /// <param name="step">What one press of a key changes it by.</param>
    /// <param name="get">The value.</param>
    /// <param name="set">Changes it, to a value inside the limits and a whole number of steps from the least.</param>
    /// <param name="decimals">How many digits after the point it is shown with.</param>
    /// <param name="unit">What it is a number of ("nits", "%"), or nothing.</param>
    /// <param name="shown">Whether it is shown now; null for one that always is.</param>
    public static MenuControl Slider(string label, float minimum, float maximum, float step, Func<float> get, Action<float> set, int decimals = 0, string unit = "", Func<bool>? shown = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximum, minimum);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
        ArgumentOutOfRangeException.ThrowIfNegative(decimals);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(unit);
        return new(MenuControlKind.Slider, label, minimum, maximum, step, decimals, unit, NoChoices, get, set, shown);
    }

    /// <summary>The name of a choice: UTF-8, followed in memory by a zero that the span does not count.</summary>
    public ReadOnlySpan<byte> Choice(int index) => _choices[index].AsSpan(0, _choices[index].Length - 1);

    /// <summary>
    /// Changes the value to the one nearest <paramref name="value"/> that the control allows: inside its limits and a
    /// whole number of steps from the least. Anything that is not a number changes nothing.
    /// </summary>
    /// <returns>True when the value is now different.</returns>
    public bool Set(float value)
    {
        if (!float.IsFinite(value))
        {
            return false;
        }

        var steps = MathF.Round((Math.Clamp(value, Minimum, Maximum) - Minimum) / Step);
        var before = Value;
        _set(Math.Clamp(Minimum + (steps * Step), Minimum, Maximum));
        return Value != before;
    }

    /// <summary>The control of a hotkey of <paramref name="model"/>'s: one at a time listens for a key.</summary>
    internal static MenuControl Key(string label, Hotkey which, MenuModel model) =>
        new(MenuControlKind.Key, label, 0, 1, 1, 0, "", NoChoices, () => model.Recording == which ? 1f : 0f, value =>
        {
            // Listening starts here and stops here; stopping a control that does not listen stops nothing.
            model.Recording = value != 0f ? which : model.Recording == which ? null : model.Recording;
        }, null)
        {
            Hotkey = which,
        };
}

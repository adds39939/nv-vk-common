using System.Numerics;
using Hexa.NET.ImGui;
using NvVkCommon.Core.Settings;

namespace NvVkCommon.Overlay;

/// <summary>
/// What a page of the menu is drawn with: each call puts something under what was drawn before it. It is good for the
/// <see cref="MenuPage.Draw"/> it is given to and no longer. Nothing here allocates.
/// <para>
/// Text is UTF-8 with a zero after it, which is what a <c>u8</c> literal, a <see cref="MenuLine"/> and a
/// <see cref="LineWriter"/> that has been terminated are. It is never taken for a format.
/// </para>
/// </summary>
#pragma warning disable CA1822 // What only speaks to the toolkit is still the pen's: a page is drawn with nothing else.
public readonly ref struct MenuPen
{
    /// <summary>A warning's colour: amber, which reads as one on the dark menu, over a game, in SDR and HDR.</summary>
    private static readonly Vector4 WarningColour = new(1f, 0.72f, 0.18f, 1f);

    /// <summary>The mark cut out of the warning sign.</summary>
    private static readonly Vector4 WarningMarkColour = new(0.08f, 0.08f, 0.08f, 1f);

    private readonly MenuModel _model;
    private readonly bool _shift;

    internal MenuPen(MenuModel model, in MenuInput input)
    {
        _model = model;
        _shift = (input.Held & MenuKeys.Shift) != 0;
    }

    /// <summary>The controls among <paramref name="controls"/> that are shown now, one under the other.</summary>
    public void Controls(ReadOnlySpan<MenuControl> controls)
    {
        foreach (var control in controls)
        {
            Control(control);
        }
    }

    /// <summary>One control, where it is one that is shown now.</summary>
    public void Control(MenuControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!control.IsShown)
        {
            return;
        }

        var value = control.Value;
        switch (control.Kind)
        {
            case MenuControlKind.Toggle:
                var on = value != 0f;
                if (ImGui.Checkbox(control.Label, ref on))
                {
                    control.Set(on ? 1f : 0f);
                }

                break;

            case MenuControlKind.Choice:
                var chosen = Math.Clamp((int)value, 0, control.ChoiceCount - 1);
                if (ImGui.BeginCombo(control.Label, control.Choice(chosen)))
                {
                    for (var c = 0; c < control.ChoiceCount; c++)
                    {
                        if (ImGui.Selectable(control.Choice(c), c == chosen))
                        {
                            control.Set(c);
                        }

                        if (c == chosen)
                        {
                            ImGui.SetItemDefaultFocus();
                        }
                    }

                    ImGui.EndCombo();
                }
                else if (Steps() is not 0 and var turn)
                {
                    // Without opening the list: the next name, or the one before.
                    control.Set(Math.Clamp(chosen + Math.Sign(turn), 0, control.ChoiceCount - 1));
                }

                break;

            case MenuControlKind.Key:
                // The control's name in the toolkit is its own and not its text, which changes while it listens: the
                // highlight stays on it.
                Span<byte> text = stackalloc byte[MenuLine.Capacity + 16];
                var line = new LineWriter(text);
                var name = _model.KeyName(control.Hotkey);
                line.Add(value != 0f ? "Press a key (Escape: cancel)"u8 : name.IsEmpty ? "None"u8 : name.Text);
                line.Add("###key"u8);
                line.Terminate();
                ImGui.PushID((int)control.Hotkey);
                if (ImGui.Button(line.Written, new Vector2(ImGui.CalcItemWidth(), 0f)))
                {
                    control.Set(value != 0f ? 0f : 1f);
                }

                ImGui.PopID();
                ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
                ImGui.TextUnformatted(control.Label);
                break;

            default:
                var dragged = value;
                var changed = ImGui.SliderFloat(control.Label, ref dragged, control.Minimum, control.Maximum, control.Format, ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput);
                if (Steps() is not 0 and var steps)
                {
                    // The toolkit wants a slider pressed before the keys move it, and then moves it by a
                    // hundredth of its range, which for some of these is less than a step and so nothing. Here
                    // the keys move it as soon as it is highlighted, pressed or not, by the control's own step.
                    control.Set(value + (steps * control.Step));
                }
                else if (changed)
                {
                    control.Set(dragged);
                }

                break;
        }
    }

    /// <summary>A sentence, on as many lines as it needs.</summary>
    public void Sentence(ReadOnlySpan<byte> text)
    {
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28f);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    /// <summary>What was written into <paramref name="line"/>, as a sentence.</summary>
    public void Sentence(LineWriter line)
    {
        line.Terminate();
        Sentence(line.Written);
    }

    /// <summary>A few words on one line, however long that makes it.</summary>
    public void Words(ReadOnlySpan<byte> text) => ImGui.TextUnformatted(text);

    /// <summary>What was written into <paramref name="line"/>, on one line.</summary>
    public void Words(LineWriter line)
    {
        line.Terminate();
        Words(line.Written);
    }

    /// <summary>A warning in a few words: a warning sign and the words, in a warning's colour.</summary>
    public void Warning(ReadOnlySpan<byte> text)
    {
        WarningSign();
        ImGui.PushStyleColor(ImGuiCol.Text, WarningColour);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    /// <summary>A sentence that goes with a warning, in its colour.</summary>
    public void WarningSentence(ReadOnlySpan<byte> text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, WarningColour);
        Sentence(text);
        ImGui.PopStyleColor();
    }

    /// <summary>A line across the menu.</summary>
    public void Separator() => ImGui.Separator();

    /// <summary>What is drawn next goes beside what was drawn last, not under it.</summary>
    public void Beside() => ImGui.SameLine();

    /// <summary>A button. True in the frame it is pressed.</summary>
    /// <param name="label">What it says. Different from every other button's on the page.</param>
    public bool Button(ReadOnlySpan<byte> label) => ImGui.Button(label);

    /// <summary>A button that asks the host for <paramref name="request"/>.</summary>
    public void Request(ReadOnlySpan<byte> label, MenuRequests request)
    {
        if (ImGui.Button(label))
        {
            _model.Requests |= request;
        }
    }

    /// <summary>
    /// The row of buttons at the foot of a page of settings: save the changes for this game, save them for every game,
    /// take them back. Under it goes <see cref="Message"/>.
    /// </summary>
    public void SaveRow()
    {
        Save("Save for this game"u8, "Save for this game###game"u8, "Saved###game"u8, MenuRequests.SaveForGame);
        ImGui.SameLine();
        Save("Save for all games"u8, "Save for all games###all"u8, "Saved###all"u8, MenuRequests.SaveForAll);
        ImGui.SameLine();
        Request("Reset"u8, MenuRequests.Reset);
    }

    /// <summary>What the last thing asked for did, or why it could not be done (<see cref="MenuModel.Message"/>): nothing when there is nothing to say.</summary>
    public void Message()
    {
        if (!_model.Message.IsEmpty)
        {
            Sentence(_model.Message.Text);
        }
    }

    /// <summary>Where the values of a page of <see cref="Line(ReadOnlySpan{byte}, ReadOnlySpan{byte}, float)"/>s go: clear of the longest label.</summary>
    /// <param name="longest">The longest label of the page.</param>
    public float Column(ReadOnlySpan<byte> longest) => ImGui.CalcTextSize(longest).X + ImGui.GetFontSize();

    /// <summary>A label and its value, the values of all lines in one column.</summary>
    public void Line(ReadOnlySpan<byte> label, ReadOnlySpan<byte> value, float column)
    {
        ImGui.TextUnformatted(label);
        ImGui.SameLine(column);
        ImGui.TextUnformatted(value);
    }

    /// <summary>A label, and the value that was written into <paramref name="value"/>.</summary>
    public void Line(ReadOnlySpan<byte> label, LineWriter value, float column)
    {
        value.Terminate();
        Line(label, value.Written, column);
    }

    /// <summary>
    /// A warning sign the height of a line of text, before what is drawn next on the same line: an amber triangle with
    /// an exclamation mark cut out of it. Drawn, not written: the menu's font has no such character.
    /// </summary>
    private static void WarningSign()
    {
        var size = ImGui.GetTextLineHeight();
        var at = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var x = at.X + (size * 0.5f);
        list.AddTriangleFilled(new Vector2(x, at.Y + (size * 0.06f)), new Vector2(at.X + size, at.Y + (size * 0.94f)), new Vector2(at.X, at.Y + (size * 0.94f)), ImGui.GetColorU32(WarningColour));
        var mark = ImGui.GetColorU32(WarningMarkColour);
        list.AddLine(new Vector2(x, at.Y + (size * 0.36f)), new Vector2(x, at.Y + (size * 0.66f)), mark, size * 0.11f);
        list.AddCircleFilled(new Vector2(x, at.Y + (size * 0.80f)), size * 0.065f, mark);
        ImGui.Dummy(new Vector2(size, size));
        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
    }

    /// <summary>
    /// A save button: "Saved" for a moment after it saved, <paramref name="label"/> otherwise, with the one identity
    /// (after ###), so the highlight stays on it, and the width of what it says otherwise, so the row does not move.
    /// <paramref name="text"/> is the label as it is shown.
    /// </summary>
    private void Save(ReadOnlySpan<byte> text, ReadOnlySpan<byte> label, ReadOnlySpan<byte> savedLabel, MenuRequests request)
    {
        var width = ImGui.CalcTextSize(text).X + (2f * ImGui.GetStyle().FramePadding.X);
        if (ImGui.Button((_model.Saved & request) != 0 ? savedLabel : label, new Vector2(width, 0f)))
        {
            _model.Requests |= request;
        }
    }

    /// <summary>
    /// Left and right on the control the keys have brought the highlight to: how many steps to move it, which is none
    /// when it is not highlighted, when the pointer has hold of it, or when neither key went down. A key that is
    /// held repeats; with Shift a step is ten.
    /// </summary>
    private int Steps()
    {
        if (!ImGui.IsItemFocused() || ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            return 0;
        }

        var steps = (ImGui.IsKeyPressed(ImGuiKey.RightArrow, true) ? 1 : 0) - (ImGui.IsKeyPressed(ImGuiKey.LeftArrow, true) ? 1 : 0);
        return _shift ? steps * 10 : steps;
    }
}

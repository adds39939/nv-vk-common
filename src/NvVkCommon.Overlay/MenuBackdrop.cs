using System.Numerics;
using Hexa.NET.ImGui;

namespace NvVkCommon.Overlay;

/// <summary>
/// What is drawn over the game's picture and behind the menu (<see cref="MenuModel.DrawBehind"/>): patches of a stated
/// luminance, for what is judged by eye. Nothing here allocates.
/// </summary>
public readonly ref struct MenuBackdrop
{
    private const uint WhiteColour = 0xFFFFFFFF;
    private const uint BlackColour = 0xFF000000;

    private readonly ref bool _lit;

    /// <param name="picture">The picture's size in pixels.</param>
    /// <param name="menuLeft">Where the menu's window begins, in pixels from the picture's left.</param>
    /// <param name="menuRight">Where it ends.</param>
    /// <param name="lit">Set once a luminance has been stated, which <see cref="End"/> then takes back.</param>
    internal MenuBackdrop(Vector2 picture, float menuLeft, float menuRight, ref bool lit)
    {
        Picture = picture;
        menuLeft = Math.Clamp(menuLeft, 0f, picture.X);
        menuRight = Math.Clamp(menuRight, menuLeft, picture.X);
        (Left, Right) = picture.X - menuRight >= menuLeft ? (menuRight, picture.X) : (0f, menuLeft);
        _lit = ref lit;
    }

    /// <summary>The picture's size in pixels.</summary>
    public Vector2 Picture { get; }

    /// <summary>
    /// Where the wider of the two parts of the picture beside the menu begins, in pixels from the picture's left. What is
    /// drawn behind the menu shows through it a little; what is drawn here does not.
    /// </summary>
    public float Left { get; }

    /// <summary>Where that part ends.</summary>
    public float Right { get; }

    /// <summary>Blacks out the whole picture.</summary>
    public void Black() => ImGui.GetBackgroundDrawList().AddRectFilled(Vector2.Zero, Picture, BlackColour);

    /// <summary>A white rectangle. On an SDR picture it is white, whatever <paramref name="nits"/> says.</summary>
    /// <param name="from">Its top left corner, in pixels from the picture's.</param>
    /// <param name="to">Its bottom right corner.</param>
    /// <param name="nits">Its luminance on an HDR picture.</param>
    public void Patch(Vector2 from, Vector2 to, float nits)
    {
        var list = ImGui.GetBackgroundDrawList();
        MenuRenderer.Luminance(list, nits);
        _lit = true;
        list.AddRectFilled(from, to, WhiteColour);
    }

    /// <summary>After everything has been drawn: what follows has the menu's white again.</summary>
    internal void End()
    {
        if (_lit)
        {
            MenuRenderer.Luminance(ImGui.GetBackgroundDrawList(), 0f);
        }
    }
}

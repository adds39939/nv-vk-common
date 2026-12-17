namespace NvVkCommon.Core.Control;

/// <summary>
/// How a request ended: done, with something to tell (<c>ok off</c>) or nothing (<c>ok</c>), or refused with the
/// sentence that says why (<c>error ...</c>).
/// </summary>
public readonly record struct ControlResult(bool Succeeded, string? Text)
{
    public static ControlResult Ok(string? text = null) => new(true, text);

    public static ControlResult Error(string text) => new(false, text);
}

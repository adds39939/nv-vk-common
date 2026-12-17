namespace NvVkCommon.Core.Color;

/// <summary>
/// What a desktop says of the display a picture is shown on: the brightest it shows, and the luminance it shows a
/// picture's reference white at (KDE's "SDR brightness"). Zero where it was not said.
/// <para>
/// A compositor that follows the colour-management protocol shows what an HDR10 picture takes as its reference white
/// at the display's reference luminance, and scales the rest of the picture with it. A picture that states no
/// reference is taken to have BT.2408's, 203 nits, which is what NVIDIA's driver leaves it at; KWin gives a Proton
/// game's the one in <c>kwinrc</c> instead. So the nits a picture is written in are not the display's, and the
/// display's peak is reached at <see cref="PeakInPictureNits"/> of them.
/// </para>
/// </summary>
/// <param name="MaxNits">The brightest the display shows, in its own nits.</param>
/// <param name="ReferenceNits">What the display shows a picture's reference white at, in its own nits.</param>
/// <param name="PictureReferenceNits">
/// The picture's reference white as the desktop takes it, in the picture's nits: <see cref="PqReferenceNits"/> where
/// nothing says otherwise (0 is taken as <see cref="PqReferenceNits"/>).
/// </param>
/// <param name="PictureMaxNits">
/// The peak the desktop takes the picture to have whatever it says (KWin, for a Windows application: kwinrc's); 0
/// where the picture's own metadata is heeded.
/// </param>
public readonly record struct DisplayLuminance(float MaxNits, float ReferenceNits, float PictureReferenceNits = DisplayLuminance.PqReferenceNits, float PictureMaxNits = 0f)
{
    /// <summary>The reference white of a PQ picture that states none (ITU-R BT.2408).</summary>
    public const float PqReferenceNits = 203f;

    /// <summary>Both numbers were said, and are numbers a display can have.</summary>
    public bool IsKnown => MaxNits > 0f && ReferenceNits > 0f && float.IsFinite(MaxNits) && float.IsFinite(ReferenceNits);

    /// <summary><see cref="PictureReferenceNits"/>, or <see cref="PqReferenceNits"/> where it is not a usable number.</summary>
    public float PictureReference => PictureReferenceNits > 0f && float.IsFinite(PictureReferenceNits) ? PictureReferenceNits : PqReferenceNits;

    /// <summary>How many times as bright as written the display shows a PQ picture; 1 when nothing is known.</summary>
    public float Scale => IsKnown ? ReferenceNits / PictureReference : 1f;

    /// <summary>The display's peak in the nits a PQ picture is written in; 0 when nothing is known.</summary>
    public float PeakInPictureNits => IsKnown ? MaxNits * PictureReference / ReferenceNits : 0f;

    /// <summary>
    /// The desktop compresses the whole picture into the display: the peak it takes the picture to have
    /// (<see cref="PictureMaxNits"/>), shown as it scales the picture, is beyond the display's, so it fits that peak
    /// to the display's and the mid-tones come down with the highlights.
    /// </summary>
    public bool Compressed => IsKnown && PictureMaxNits > 0f && float.IsFinite(PictureMaxNits) && PictureMaxNits > PeakInPictureNits * 1.001f;
}

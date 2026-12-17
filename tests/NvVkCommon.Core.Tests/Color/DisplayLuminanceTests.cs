using NvVkCommon.Core.Color;

namespace NvVkCommon.Core.Tests.Color;

/// <summary>What a desktop says of a display, and what that makes of a picture's nits.</summary>
public class DisplayLuminanceTests
{
    [Fact]
    public void Nothing_said_is_nothing_known()
    {
        var nothing = default(DisplayLuminance);
        Assert.False(nothing.IsKnown);
        Assert.Equal(1f, nothing.Scale);
        Assert.Equal(0f, nothing.PeakInPictureNits);

        Assert.False(new DisplayLuminance(800, 0).IsKnown);
        Assert.False(new DisplayLuminance(0, 500).IsKnown);
        Assert.False(new DisplayLuminance(-1, 500).IsKnown);
        Assert.False(new DisplayLuminance(float.NaN, 500).IsKnown);
        Assert.False(new DisplayLuminance(800, float.PositiveInfinity).IsKnown);
        Assert.False(new DisplayLuminance(float.PositiveInfinity, 500).IsKnown);
    }

    /// <summary>
    /// 203 nits of the picture are shown at the display's reference, and the rest in proportion: the display's peak
    /// is reached at its most times 203 over its reference.
    /// </summary>
    [Theory]
    [InlineData(800, 500, 324.8)]      // a television
    [InlineData(1000, 440, 461.4)]     // and monitor
    [InlineData(1000, 203, 1000)]      // a desktop that shows the picture's nits as they are
    [InlineData(1600, 300, 1082.7)]
    [InlineData(4000, 100, 8120)]
    [InlineData(250, 250, 203)]        // an SDR-like display: its peak is its reference
    public void The_displays_peak_in_the_pictures_nits(float max, float reference, float peak)
    {
        var display = new DisplayLuminance(max, reference);
        Assert.True(display.IsKnown);
        Assert.Equal(reference / 203f, display.Scale, 4);
        Assert.Equal(peak, display.PeakInPictureNits, 1);
    }

    /// <summary>
    /// KWin's numbers for a Proton game (kwinrc's Windows_HDR, which KDE's HDR calibration sets to the display's): its
    /// reference white is shown at the display's reference, so with the two equal the picture's nits are the display's.
    /// </summary>
    [Theory]
    [InlineData(800, 500, 500, 800)]
    [InlineData(1000, 440, 500, 1136.4)]
    [InlineData(800, 500, 203, 324.8)]
    [InlineData(800, 500, 0, 324.8)]          // 0 is the standard's 203
    public void A_picture_reference_other_than_bt2408s_moves_the_displays_peak(float max, float reference, float pictureReference, float peak)
    {
        var display = new DisplayLuminance(max, reference, pictureReference);
        Assert.Equal(pictureReference > 0 ? pictureReference : 203f, display.PictureReference);
        Assert.Equal(reference / display.PictureReference, display.Scale, 4);
        Assert.Equal(peak, display.PeakInPictureNits, 1);
        Assert.Equal(203f, default(DisplayLuminance).PictureReference);
        Assert.Equal(203f, new DisplayLuminance(800, 500).PictureReferenceNits);
    }

    /// <summary>
    /// Where the desktop takes the picture's peak to be more than the display shows, as it scales the picture, it fits
    /// that peak to the display's.
    /// </summary>
    [Theory]
    [InlineData(1000, 440, 203, 1000, true)]   // kwinrc unset, a desktop brighter than 203: KWin's 1000 is beyond
    [InlineData(800, 500, 203, 1000, true)]
    [InlineData(800, 500, 500, 800, false)]    // calibrated: nothing to fit
    [InlineData(1000, 440, 500, 800, false)]   // the same numbers on a display with room above them
    [InlineData(800, 500, 500, 2400, true)]
    [InlineData(800, 500, 203, 0, false)]      // a picture whose own metadata is heeded
    public void A_picture_peak_beyond_the_display_is_one_the_desktop_compresses(float max, float reference, float pictureReference, float pictureMax, bool compressed)
    {
        var display = new DisplayLuminance(max, reference, pictureReference, pictureMax);
        Assert.Equal(compressed, display.Compressed);
        Assert.False(new DisplayLuminance(0, 0, 500, 2400).Compressed);
    }
}

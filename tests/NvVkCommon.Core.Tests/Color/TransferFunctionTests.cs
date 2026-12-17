using NvVkCommon.Core.Color;

namespace NvVkCommon.Core.Tests.Color;

public class TransferFunctionTests
{
    /// <summary>
    /// SMPTE ST 2084 signal values for round luminances, as tabulated in BT.2100 / BT.2408 material and recomputed
    /// independently of this code. 203 nits (0.58) is HDR reference white; 1,000 nits is 10-bit code 769.
    /// </summary>
    [Theory]
    [InlineData(0, 0.0000007310)]
    [InlineData(0.005, 0.0150764)]
    [InlineData(100, 0.5080784)]
    [InlineData(203, 0.5806889)]
    [InlineData(400, 0.6525786)]
    [InlineData(1000, 0.7518271)]
    [InlineData(2000, 0.8274246)]
    [InlineData(4000, 0.9025724)]
    [InlineData(10000, 1.0)]
    public void Pq_encode_matches_published_values(double nits, double signal) =>
        Assert.Equal(signal, TransferFunctions.PqEncode(nits), 6);

    [Fact]
    public void Pq_round_trips_across_its_range()
    {
        for (var nits = 0.001; nits <= 10000; nits *= 1.07)
        {
            Assert.Equal(nits, TransferFunctions.PqDecode(TransferFunctions.PqEncode(nits)), nits * 1e-9);
        }

        Assert.Equal(0, TransferFunctions.PqDecode(0), 9);
        Assert.Equal(10000, TransferFunctions.PqDecode(1), 6);
    }

    [Fact]
    public void Pq_is_monotonic_and_clamps_out_of_range_input()
    {
        var previous = -1.0;
        for (var nits = 0.0; nits <= 10000; nits += 12.5)
        {
            var signal = TransferFunctions.PqEncode(nits);
            Assert.True(signal > previous, $"PQ not increasing at {nits} nits");
            previous = signal;
        }

        Assert.Equal(TransferFunctions.PqEncode(0), TransferFunctions.PqEncode(-5));
        Assert.Equal(1.0, TransferFunctions.PqEncode(20000));
        Assert.Equal(0.0, TransferFunctions.PqDecode(-0.5), 9);
        Assert.Equal(10000, TransferFunctions.PqDecode(1.5), 6);
    }

    /// <summary>IEC 61966-2-1: the linear segment below 0.04045, the 2.4 power above, and the well-known mid values.</summary>
    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.04045, 0.0031308)]
    [InlineData(0.02, 0.00154799)]
    [InlineData(0.5, 0.21404114)]
    [InlineData(0.73536, 0.5)]
    [InlineData(1.0, 1.0)]
    public void Srgb_decode_matches_the_standard(double encoded, double linear) =>
        Assert.Equal(linear, TransferFunctions.SrgbDecode(encoded), 5);

    [Fact]
    public void Srgb_round_trips_every_eight_bit_code_exactly()
    {
        for (var code = 0; code <= 255; code++)
        {
            var back = TransferFunctions.SrgbEncode(TransferFunctions.SrgbDecode(code / 255.0));
            Assert.Equal(code, (int)Math.Round(back * 255.0));
            Assert.Equal(code / 255.0, back, 12);
        }
    }

    [Fact]
    public void Srgb_is_continuous_where_its_two_segments_meet()
    {
        var below = TransferFunctions.SrgbDecode(0.04045 - 1e-9);
        var above = TransferFunctions.SrgbDecode(0.04045 + 1e-9);
        Assert.Equal(below, above, 7);
    }

    [Fact]
    public void A_gamma_is_a_pure_power_and_22_differs_from_srgb_in_the_shadows()
    {
        Assert.Equal(Math.Pow(0.5, 2.2), TransferFunctions.GammaDecode(0.5, 2.2), 12);
        Assert.Equal(0.5, TransferFunctions.GammaEncode(Math.Pow(0.5, 2.2), 2.2), 12);
        Assert.True(TransferFunctions.GammaDecode(0.05, 2.2) < TransferFunctions.SrgbDecode(0.05));
        Assert.Equal((0.0, 1.0), (TransferFunctions.GammaDecode(-1, 2.2), TransferFunctions.GammaDecode(2, 2.2)));
    }
}

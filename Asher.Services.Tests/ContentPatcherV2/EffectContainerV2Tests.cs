using Asher.Patching.ContentPatcher.V2;

namespace Asher.Services.Tests;

internal static class EffectTestData
{
    /// <summary>Synthetic raw FXO: signature plus arbitrary 4-byte-aligned payload.</summary>
    public static byte[] Raw(int payloadLength = 8)
    {
        if (payloadLength < 4 || (payloadLength & 3) != 0)
            throw new ArgumentOutOfRangeException(nameof(payloadLength));

        var raw = new byte[4 + payloadLength];
        raw[0] = 0x01;
        raw[1] = 0x09;
        raw[2] = 0xFF;
        raw[3] = 0xFE;
        for (var i = 0; i < payloadLength; i++)
            raw[4 + i] = (byte)(i + 1);
        return raw;
    }

    public static byte[] Container(int payloadLength = 8)
    {
        Assert.True(XnaEffectContainer.TryWrap(Raw(payloadLength), out var container, out var error), error);
        return container;
    }

    public static string WriteContainer(TempDirectory temp, string name = "filter.fxo", int payloadLength = 8)
    {
        var path = Path.Combine(temp.Root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Container(payloadLength));
        return path;
    }

    public static string WriteRaw(TempDirectory temp, string name = "filter.fxo", int payloadLength = 8)
    {
        var path = Path.Combine(temp.Root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Raw(payloadLength));
        return path;
    }
}

public sealed class ContentPatcherV2EffectContainerTests
{
    [Fact]
    public void Wrap_writes_the_16_byte_header_and_preserves_the_payload()
    {
        var raw = EffectTestData.Raw(12);

        Assert.True(XnaEffectContainer.TryWrap(raw, out var container, out var error), error);

        Assert.Equal(32, container.Length);
        Assert.Equal(new byte[] { 0xCF, 0x0B, 0xF0, 0xBC }, container[0..4]);
        Assert.Equal(new byte[] { 0x10, 0x00, 0x00, 0x00 }, container[4..8]);
        Assert.All(container[8..16], b => Assert.Equal(0, b));
        Assert.Equal(raw, container[16..]);
        Assert.True(XnaEffectContainer.TryUnwrap(container, out var payload, out error), error);
        Assert.Equal(raw, payload);
    }

    [Fact]
    public void Empty_raw_fxo_is_rejected()
    {
        Assert.False(XnaEffectContainer.TryWrap(Array.Empty<byte>(), out _, out var error));
        Assert.Contains("empty", error);
    }

    [Fact]
    public void Invalid_signature_is_rejected()
    {
        var dxbc = new byte[] { 0x44, 0x58, 0x42, 0x43, 1, 2, 3, 4, 5, 6, 7, 8 };
        Assert.False(XnaEffectContainer.TryWrap(dxbc, out _, out var error));
        Assert.Contains("signature", error);

        var xnb = new byte[] { 0x58, 0x4E, 0x42, 0x77, 1, 2, 3, 4 };
        Assert.False(XnaEffectContainer.TryWrap(xnb, out _, out error));
        Assert.Contains("signature", error);
    }

    [Fact]
    public void Truncated_and_unaligned_raw_fxo_are_rejected()
    {
        var truncated = new byte[] { 0x01, 0x09, 0xFF, 0xFE };
        Assert.False(XnaEffectContainer.TryWrap(truncated, out _, out var error));
        Assert.Contains("truncated", error);

        var unaligned = new byte[] { 0x01, 0x09, 0xFF, 0xFE, 1, 2, 3, 4, 5 };
        Assert.False(XnaEffectContainer.TryWrap(unaligned, out _, out error));
        Assert.Contains("aligned", error);
    }

    [Fact]
    public void Already_packaged_input_is_rejected()
    {
        var container = EffectTestData.Container();

        Assert.False(XnaEffectContainer.TryWrap(container, out _, out var error));
        Assert.Contains("already", error);
    }

    [Fact]
    public void Valid_container_reports_payload_facts()
    {
        var raw = EffectTestData.Raw(16);
        Assert.True(XnaEffectContainer.TryWrap(raw, out var container, out var error), error);

        Assert.True(XnaEffectContainer.TryValidate(container, out error), error);
        Assert.True(XnaEffectContainer.TryUnwrap(container, out var payload, out error), error);
        Assert.Equal(raw.Length, payload.Length);
        Assert.Equal(raw[0], payload[0]);
        Assert.Equal(raw[^1], payload[^1]);
    }

    [Fact]
    public void Invalid_magic_header_size_or_reserved_bytes_are_rejected()
    {
        var container = EffectTestData.Container();

        var badMagic = (byte[])container.Clone();
        badMagic[0] = 0;
        Assert.False(XnaEffectContainer.TryValidate(badMagic, out var error));
        Assert.Contains("magic", error);

        var badHeader = (byte[])container.Clone();
        badHeader[4] = 12;
        Assert.False(XnaEffectContainer.TryValidate(badHeader, out error));
        Assert.Contains("headerSize", error);

        var badReserved = (byte[])container.Clone();
        badReserved[8] = 1;
        Assert.False(XnaEffectContainer.TryValidate(badReserved, out error));
        Assert.Contains("reserved", error);
    }

    [Fact]
    public void Missing_or_invalid_payload_is_rejected()
    {
        var headerOnly = EffectTestData.Container()[..16];
        Assert.False(XnaEffectContainer.TryValidate(headerOnly, out var error));
        Assert.Contains("payload", error);

        var badSignature = (byte[])EffectTestData.Container().Clone();
        badSignature[16] = 0;
        Assert.False(XnaEffectContainer.TryValidate(badSignature, out error));
        Assert.Contains("payload", error);
    }
}

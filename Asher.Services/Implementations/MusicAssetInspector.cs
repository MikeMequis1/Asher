using System.Globalization;
using System.Text;

namespace Asher.Services.Implementations
{
    /// <summary>Metadata and format validation for MusicReplacer assets (managed, cross-platform).</summary>
    public sealed class MusicAssetInfo
    {
        public bool Success { get; init; }
        public string? Error { get; init; }
        public double? DurationSeconds { get; init; }
        public int? SampleRate { get; init; }
        public int? Channels { get; init; }
        public string? Format { get; init; }
    }

    public static class MusicAssetInspector
    {
        public static readonly string[] SupportedExtensions = { ".wav", ".mp3", ".m4a", ".aac" };

        public static bool IsSupportedExtension(string path)
        {
            string extension = Path.GetExtension(path);
            return SupportedExtensions.Any(item =>
                string.Equals(item, extension, StringComparison.OrdinalIgnoreCase));
        }

        public static MusicAssetInfo Inspect(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return Fail("File not found.");
            try
            {
                if (!IsSupportedExtension(path))
                    return Fail("Unsupported audio format. Supported: WAV, MP3, M4A, AAC.");
                string extension = Path.GetExtension(path).ToLowerInvariant();
                return extension switch
                {
                    ".wav" => InspectWav(path),
                    ".mp3" => InspectMp3(path),
                    ".m4a" => InspectM4a(path),
                    ".aac" => InspectAdts(path),
                    _ => Fail("Unsupported audio format. Supported: WAV, MP3, M4A, AAC.")
                };
            }
            catch (Exception ex)
            {
                return Fail(ex.Message);
            }
        }

        private static MusicAssetInfo InspectWav(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 44)
                return Fail("WAV file is too small.");
            string riff = new string(reader.ReadChars(4));
            reader.ReadInt32();
            string wave = new string(reader.ReadChars(4));
            if (riff != "RIFF" || wave != "WAVE")
                return Fail("Not a RIFF/WAVE file.");

            ushort format = 0, channels = 0, blockAlign = 0, bits = 0;
            int sampleRate = 0, avgBytesPerSec = 0;
            bool hasFmt = false;
            long dataOffset = -1, dataBytes = 0;
            while (stream.Position + 8 <= stream.Length)
            {
                string id = new string(reader.ReadChars(4));
                uint size = reader.ReadUInt32();
                long body = stream.Position;
                if (id == "fmt ")
                {
                    if (size < 16 || body + size > stream.Length)
                        return Fail("Invalid WAV fmt chunk.");
                    format = reader.ReadUInt16();
                    channels = reader.ReadUInt16();
                    sampleRate = reader.ReadInt32();
                    avgBytesPerSec = reader.ReadInt32();
                    blockAlign = reader.ReadUInt16();
                    bits = reader.ReadUInt16();
                    if (format == 0xFFFE)
                    {
                        if (size < 40)
                            return Fail("Invalid WAV extensible fmt chunk.");
                        stream.Position = body + 24;
                        format = reader.ReadUInt16();
                    }
                    hasFmt = true;
                }
                else if (id == "data")
                {
                    if (size == 0 || body + size > stream.Length)
                        return Fail("Invalid WAV data chunk.");
                    dataOffset = body;
                    dataBytes = size;
                    break;
                }
                long next = body + size + (size & 1);
                if (next <= body) break;
                stream.Position = next;
            }

            if (!hasFmt || dataOffset < 0)
                return Fail("WAV is missing fmt/data.");
            if (channels != 1 && channels != 2)
                return Fail("Only mono/stereo audio is supported.");
            if (sampleRate < 8000 || sampleRate > 192000)
                return Fail("Invalid WAV sample rate.");
            if (blockAlign == 0 || avgBytesPerSec <= 0)
                return Fail("Invalid WAV format parameters.");

            string label;
            switch (format)
            {
                case 1:
                    if (bits != 8 && bits != 16 && bits != 24 && bits != 32)
                        return Fail("Unsupported WAV PCM bit depth: " + bits + ".");
                    if (blockAlign != channels * (bits / 8))
                        return Fail("Invalid WAV block alignment.");
                    label = "PCM" + bits;
                    break;
                case 3:
                    if (bits != 32 && bits != 64)
                        return Fail("Unsupported WAV float bit depth: " + bits + ".");
                    if (blockAlign != channels * (bits / 8))
                        return Fail("Invalid WAV block alignment.");
                    label = "float" + bits;
                    break;
                case 2:
                    label = "MS ADPCM";
                    break;
                case 17:
                    label = "IMA ADPCM";
                    break;
                case 6:
                    label = "A-law";
                    break;
                case 7:
                    label = "mu-law";
                    break;
                case 0x31:
                    label = "GSM 6.10";
                    break;
                default:
                    return Fail("Unsupported WAV format tag: " + format + ".");
            }

            double seconds;
            if (format == 1 || format == 3)
                seconds = (dataBytes / (double)blockAlign) / sampleRate;
            else
                seconds = dataBytes / (double)avgBytesPerSec;
            if (seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds))
                return Fail("WAV has no playable duration.");

            return Ok(seconds, sampleRate, channels,
                "WAV " + label + " " + sampleRate + " Hz " + ChannelLabel(channels));
        }

        private static MusicAssetInfo InspectMp3(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream);
            long firstFrame = SkipId3v2(stream, 0);
            long scanEnd = Math.Min(stream.Length - 4, firstFrame + 65536);
            Mp3Frame? frame = null;
            long frameOffset = -1;
            for (long pos = firstFrame; pos <= scanEnd; pos++)
            {
                stream.Position = pos;
                var header = reader.ReadBytes(4);
                if (header.Length < 4) break;
                Mp3Frame? candidate;
                if (TryParseMp3Frame(header, out candidate))
                {
                    frame = candidate;
                    frameOffset = pos;
                    break;
                }
            }
            if (frame == null)
                return Fail("No valid MP3 frame found.");

            double seconds;
            stream.Position = frameOffset;
            byte[] firstFrameBytes = reader.ReadBytes((int)Math.Min(frame.FrameLength, 64));
            int xingOffset = XingOffset(frame);
            if (xingOffset > 0 && xingOffset + 12 <= firstFrameBytes.Length)
            {
                string marker = Encoding.ASCII.GetString(firstFrameBytes, xingOffset, 4);
                if (marker == "Xing" || marker == "Info")
                {
                    uint flags = ReadUInt32BigEndian(firstFrameBytes, xingOffset + 4);
                    if ((flags & 1) != 0)
                    {
                        uint frames = ReadUInt32BigEndian(firstFrameBytes, xingOffset + 8);
                        seconds = (double)frames * frame.SamplesPerFrame / frame.SampleRate;
                        seconds = ValidateMp3Duration(seconds);
                        if (seconds > 0)
                            return Ok(seconds, frame.SampleRate, frame.Channels,
                                "MP3 " + frame.BitrateKbps + " kbps " + frame.SampleRate + " Hz " +
                                ChannelLabel(frame.Channels));
                    }
                }
            }

            long audioEnd = stream.Length;
            if (audioEnd - 128 >= frameOffset)
            {
                stream.Position = audioEnd - 128;
                var tag = reader.ReadBytes(3);
                if (tag.Length == 3 && tag[0] == 'T' && tag[1] == 'A' && tag[2] == 'G')
                    audioEnd -= 128;
            }
            long audioBytes = Math.Max(0, audioEnd - frameOffset);
            seconds = audioBytes * 8.0 / (frame.BitrateKbps * 1000.0);
            if (seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds))
                return Fail("MP3 has no playable duration.");
            return Ok(seconds, frame.SampleRate, frame.Channels,
                "MP3 " + frame.BitrateKbps + " kbps " + frame.SampleRate + " Hz " +
                ChannelLabel(frame.Channels));
        }

        private static double ValidateMp3Duration(double seconds)
        {
            return seconds > 0 && !double.IsNaN(seconds) && !double.IsInfinity(seconds) ? seconds : 0;
        }

        private static int XingOffset(Mp3Frame frame)
        {
            if (frame.IsMpeg1)
                return 4 + (frame.Channels == 1 ? 17 : 32);
            return 4 + (frame.Channels == 1 ? 9 : 17);
        }

        private static bool TryParseMp3Frame(byte[] h, out Mp3Frame? frame)
        {
            frame = null;
            if (h.Length < 4 || h[0] != 0xFF || (h[1] & 0xE0) != 0xE0) return false;
            int versionBits = (h[1] >> 3) & 3;
            int layerBits = (h[1] >> 1) & 3;
            if (versionBits == 1 || layerBits != 1) return false; // MPEG-1/2/2.5 Layer III only
            int bitrateIndex = (h[2] >> 4) & 0xF;
            int sampleRateIndex = (h[2] >> 2) & 3;
            if (bitrateIndex == 0 || bitrateIndex == 15 || sampleRateIndex == 3) return false;
            bool isMpeg1 = versionBits == 3;
            int[] bitrates = isMpeg1
                ? new[] { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 }
                : new[] { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 };
            int bitrate = bitrates[bitrateIndex];
            if (bitrate == 0) return false;
            int[] rates = { 44100, 48000, 32000 };
            int sampleRate = rates[sampleRateIndex];
            if (versionBits == 2) sampleRate /= 2;
            else if (versionBits == 0) sampleRate /= 4;
            int padding = (h[2] >> 1) & 1;
            int channelMode = (h[3] >> 6) & 3;
            int channels = channelMode == 3 ? 1 : 2;
            int samplesPerFrame = isMpeg1 ? 1152 : 576;
            int frameLength = ((isMpeg1 ? 144 : 72) * bitrate * 1000 / sampleRate) + padding;
            if (frameLength < 4 || sampleRate < 8000 || sampleRate > 192000) return false;
            frame = new Mp3Frame
            {
                IsMpeg1 = isMpeg1,
                BitrateKbps = bitrate,
                SampleRate = sampleRate,
                Channels = channels,
                SamplesPerFrame = samplesPerFrame,
                FrameLength = frameLength
            };
            return true;
        }

        private static MusicAssetInfo InspectM4a(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream);
            long length = stream.Length;
            if (length < 16) return Fail("M4A file is too small.");
            bool hasFtyp = false;
            long mdatBytes = 0;
            long moovStart = -1, moovEnd = -1;
            long pos = 0;
            while (pos + 8 <= length)
            {
                Box box;
                if (!TryReadBox(reader, pos, length, out box))
                    return Fail("Invalid M4A box structure.");
                if (box.Type == "ftyp") hasFtyp = true;
                else if (box.Type == "mdat") mdatBytes += box.End - box.BodyStart;
                else if (box.Type == "moov" && moovStart < 0)
                {
                    moovStart = box.BodyStart;
                    moovEnd = box.End;
                }
                pos = box.End;
            }
            if (!hasFtyp) return Fail("M4A is missing the ftyp box.");
            if (mdatBytes <= 0) return Fail("M4A has no media data.");
            if (moovStart < 0) return Fail("M4A is missing the moov box.");

            var track = FindAudioTrack(reader, moovStart, moovEnd);
            if (track == null) return Fail("M4A has no audio track.");
            if (!string.Equals(track.Codec, "mp4a", StringComparison.Ordinal))
                return Fail("Only AAC audio (mp4a) is supported in M4A.");
            if (track.Channels != 1 && track.Channels != 2)
                return Fail("Only mono/stereo audio is supported.");
            if (track.SampleRate < 8000 || track.SampleRate > 192000)
                return Fail("Invalid M4A sample rate.");
            if (track.Timescale <= 0 || track.Duration <= 0)
                return Fail("M4A has no playable duration.");

            double seconds = track.Duration / (double)track.Timescale;
            return Ok(seconds, track.SampleRate, track.Channels,
                "AAC (M4A) " + track.SampleRate + " Hz " + ChannelLabel(track.Channels));
        }

        private sealed class TrackInfo
        {
            public string Handler = "";
            public string Codec = "";
            public int Channels;
            public int SampleRate;
            public uint Timescale;
            public ulong Duration;
        }

        private static TrackInfo? FindAudioTrack(BinaryReader reader, long moovStart, long moovEnd)
        {
            long pos = moovStart;
            while (pos + 8 <= moovEnd)
            {
                Box box;
                if (!TryReadBox(reader, pos, moovEnd, out box)) return null;
                if (box.Type == "trak")
                {
                    var track = new TrackInfo();
                    ParseTrack(reader, box.BodyStart, box.End, track);
                    if (string.Equals(track.Handler, "soun", StringComparison.Ordinal) &&
                        !string.IsNullOrEmpty(track.Codec))
                        return track;
                }
                pos = box.End;
            }
            return null;
        }

        private static void ParseTrack(BinaryReader reader, long start, long end, TrackInfo track)
        {
            long pos = start;
            while (pos + 8 <= end)
            {
                Box box;
                if (!TryReadBox(reader, pos, end, out box)) return;
                if (box.Type == "mdia")
                    ParseMdia(reader, box.BodyStart, box.End, track);
                pos = box.End;
            }
        }

        private static void ParseMdia(BinaryReader reader, long start, long end, TrackInfo track)
        {
            long pos = start;
            while (pos + 8 <= end)
            {
                Box box;
                if (!TryReadBox(reader, pos, end, out box)) return;
                if (box.Type == "mdhd")
                    ParseMdhd(reader, box, track);
                else if (box.Type == "hdlr")
                    ParseHdlr(reader, box, track);
                else if (box.Type == "minf")
                    ParseMinf(reader, box.BodyStart, box.End, track);
                pos = box.End;
            }
        }

        private static void ParseMdhd(BinaryReader reader, Box box, TrackInfo track)
        {
            if (box.End - box.BodyStart < 20) return;
            reader.BaseStream.Position = box.BodyStart;
            byte version = reader.ReadByte();
            reader.ReadBytes(3);
            if (version == 1)
            {
                if (box.End - box.BodyStart < 32) return;
                reader.ReadBytes(16);
                track.Timescale = reader.ReadUInt32();
                track.Duration = reader.ReadUInt64();
            }
            else
            {
                reader.ReadBytes(8);
                track.Timescale = reader.ReadUInt32();
                track.Duration = reader.ReadUInt32();
            }
        }

        private static void ParseHdlr(BinaryReader reader, Box box, TrackInfo track)
        {
            if (box.End - box.BodyStart < 12) return;
            reader.BaseStream.Position = box.BodyStart + 8;
            track.Handler = Encoding.ASCII.GetString(reader.ReadBytes(4));
        }

        private static void ParseMinf(BinaryReader reader, long start, long end, TrackInfo track)
        {
            long pos = start;
            while (pos + 8 <= end)
            {
                Box box;
                if (!TryReadBox(reader, pos, end, out box)) return;
                if (box.Type == "stbl")
                    ParseStbl(reader, box.BodyStart, box.End, track);
                pos = box.End;
            }
        }

        private static void ParseStbl(BinaryReader reader, long start, long end, TrackInfo track)
        {
            long pos = start;
            while (pos + 8 <= end)
            {
                Box box;
                if (!TryReadBox(reader, pos, end, out box)) return;
                if (box.Type == "stsd")
                    ParseStsd(reader, box, track);
                pos = box.End;
            }
        }

        private static void ParseStsd(BinaryReader reader, Box box, TrackInfo track)
        {
            if (box.End - box.BodyStart < 16) return;
            reader.BaseStream.Position = box.BodyStart + 4;
            uint entryCount = ReadUInt32BigEndian(reader.ReadBytes(4), 0);
            long pos = box.BodyStart + 8;
            if (entryCount == 0 || pos + 8 > box.End) return;
            uint size = ReadUInt32BigEndian(reader.ReadBytes(4), 0);
            if (size < 36 || pos + size > box.End) return;
            string type = Encoding.ASCII.GetString(reader.ReadBytes(4));
            reader.BaseStream.Position = pos + 8 + 16;
            track.Channels = (int)ReadUInt16BigEndian(reader.ReadBytes(2), 0);
            reader.ReadBytes(6); // sample size, pre_defined, reserved
            uint sampleRateFixed = ReadUInt32BigEndian(reader.ReadBytes(4), 0);
            track.SampleRate = (int)(sampleRateFixed >> 16);
            track.Codec = type;
        }

        private static MusicAssetInfo InspectAdts(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream);
            long pos = SkipId3v2(stream, 0);
            int[] rates = { 96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000, 7350 };
            long totalSamples = 0;
            int frameCount = 0;
            int channels = 0, sampleRate = 0;
            while (pos + 7 <= stream.Length)
            {
                stream.Position = pos;
                var h = reader.ReadBytes(7);
                if (h.Length < 7 || h[0] != 0xFF || (h[1] & 0xF0) != 0xF0 || ((h[1] >> 1) & 3) != 0)
                    break;
                int frequencyIndex = (h[2] >> 2) & 0xF;
                if (frequencyIndex >= rates.Length) return Fail("Invalid ADTS sample rate index.");
                int channelConfig = ((h[2] & 1) << 2) | ((h[3] >> 6) & 3);
                int frameLength = ((h[3] & 3) << 11) | (h[4] << 3) | ((h[5] >> 5) & 7);
                int headerLength = (h[1] & 1) != 0 ? 7 : 9;
                int blocks = (h[6] & 3) + 1;
                if (frameLength < headerLength || pos + frameLength > stream.Length)
                    return Fail("Invalid ADTS frame length.");
                if (channelConfig != 1 && channelConfig != 2)
                    return Fail("Only mono/stereo audio is supported.");
                int currentChannels = channelConfig == 1 ? 1 : 2;
                int currentRate = rates[frequencyIndex];
                if (frameCount == 0)
                {
                    channels = currentChannels;
                    sampleRate = currentRate;
                }
                else if (currentChannels != channels || currentRate != sampleRate)
                    return Fail("ADTS stream changes format.");
                totalSamples += blocks * 1024L;
                frameCount++;
                pos += frameLength;
            }
            if (frameCount == 0 || sampleRate <= 0)
                return Fail("No valid ADTS frame found.");
            double seconds = totalSamples / (double)sampleRate;
            return Ok(seconds, sampleRate, channels,
                "AAC (ADTS) " + sampleRate + " Hz " + ChannelLabel(channels));
        }

        private static long SkipId3v2(FileStream stream, long start)
        {
            if (start + 10 > stream.Length) return start;
            stream.Position = start;
            var header = new byte[10];
            if (stream.Read(header, 0, 10) != 10) return start;
            if (header[0] != 'I' || header[1] != 'D' || header[2] != '3') return start;
            long size = ((long)(header[6] & 0x7F) << 21) | ((long)(header[7] & 0x7F) << 14) |
                        ((long)(header[8] & 0x7F) << 7) | (long)(header[9] & 0x7F);
            long total = 10 + size + ((header[5] & 0x10) != 0 ? 10 : 0);
            return Math.Min(stream.Length, start + total);
        }

        private sealed class Mp3Frame
        {
            public bool IsMpeg1;
            public int BitrateKbps;
            public int SampleRate;
            public int Channels;
            public int SamplesPerFrame;
            public int FrameLength;
        }

        private sealed class Box
        {
            public string Type = "";
            public long BodyStart;
            public long End;
        }

        private static bool TryReadBox(BinaryReader reader, long pos, long limit, out Box box)
        {
            box = null!;
            if (pos + 8 > limit) return false;
            reader.BaseStream.Position = pos;
            uint size32 = ReadUInt32BigEndian(reader.ReadBytes(4), 0);
            string type = Encoding.ASCII.GetString(reader.ReadBytes(4));
            long size = size32;
            long header = 8;
            if (size32 == 1)
            {
                if (pos + 16 > limit) return false;
                size = (long)ReadUInt64BigEndian(reader.ReadBytes(8), 0);
                header = 16;
            }
            else if (size32 == 0)
            {
                size = limit - pos;
            }
            if (size < header || pos + size > limit) return false;
            box = new Box { Type = type, BodyStart = pos + header, End = pos + size };
            return true;
        }

        private static ushort ReadUInt16BigEndian(byte[] bytes, int offset)
        {
            return (ushort)((bytes[offset] << 8) | bytes[offset + 1]);
        }

        private static uint ReadUInt32BigEndian(byte[] bytes, int offset)
        {
            return ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
                   ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
        }

        private static ulong ReadUInt64BigEndian(byte[] bytes, int offset)
        {
            ulong value = 0;
            for (int i = 0; i < 8; i++) value = (value << 8) | bytes[offset + i];
            return value;
        }

        private static string ChannelLabel(int channels)
        {
            return channels == 1 ? "mono" : "stereo";
        }

        private static MusicAssetInfo Ok(double seconds, int sampleRate, int channels, string format)
        {
            return new MusicAssetInfo
            {
                Success = true,
                DurationSeconds = Math.Round(seconds, 3),
                SampleRate = sampleRate,
                Channels = channels,
                Format = format
            };
        }

        private static MusicAssetInfo Fail(string error)
        {
            return new MusicAssetInfo { Success = false, Error = error };
        }
    }
}

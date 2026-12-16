using System;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// XNA 4 Effect container packaging. XNA does not accept a raw D3D9 FXO from fxc: the runtime
    /// expects a 16-byte envelope before the FXO. The envelope was reconstructed from the shipped
    /// XNA runtime and confirmed against the game's original Effect asset. This type has no XNA or
    /// toolchain dependency; it only manipulates bytes.
    /// </summary>
    public static class XnaEffectContainer
    {
        public const uint Magic = 0xBCF00BCF;
        public const int HeaderSize = 16;
        public const int MinimumRawLength = 8;

        private static readonly byte[] RawSignature = { 0x01, 0x09, 0xFF, 0xFE };

        public static bool IsContainer(byte[] bytes)
        {
            return bytes != null && bytes.Length >= 4 && ReadUInt32(bytes, 0) == Magic;
        }

        public static bool HasRawSignature(byte[] bytes)
        {
            return bytes != null && HasRawSignature(bytes, 0);
        }

        /// <summary>
        /// Prepends the 16-byte XNA envelope to a raw D3D9 FXO. The raw bytes are copied verbatim
        /// and are never compiled, interpreted or modified. Already-packaged input is rejected so a
        /// second wrapper can never be added.
        /// </summary>
        public static bool TryWrap(byte[] raw, out byte[] container, out string error)
        {
            container = null;
            error = string.Empty;

            if (raw == null || raw.Length == 0)
            {
                error = "raw FXO is empty";
                return false;
            }

            if (IsContainer(raw))
            {
                error = "input is already an XNA Effect container";
                return false;
            }

            if (!HasRawSignature(raw, 0))
            {
                error = "input is not a D3D9 FXO (expected signature 01 09 FF FE)";
                return false;
            }

            if (raw.Length < MinimumRawLength)
            {
                error = "raw FXO is truncated";
                return false;
            }

            if ((raw.Length & 3) != 0)
            {
                error = "raw FXO length is not 4-byte aligned";
                return false;
            }

            var result = new byte[HeaderSize + raw.Length];
            WriteUInt32(result, 0, Magic);
            WriteUInt32(result, 4, HeaderSize);
            // bytes 8..15 stay zero: reserved envelope bytes.
            Buffer.BlockCopy(raw, 0, result, HeaderSize, raw.Length);

            container = result;
            return true;
        }

        public static bool TryValidate(byte[] container, out string error)
        {
            byte[] payload;
            return TryUnwrap(container, out payload, out error);
        }

        /// <summary>Validates an XNA container and exposes its FXO payload for inspection.</summary>
        public static bool TryUnwrap(byte[] container, out byte[] payload, out string error)
        {
            payload = null;
            error = string.Empty;

            if (container == null || container.Length == 0)
            {
                error = "XNA Effect container is empty";
                return false;
            }

            if ((container.Length & 3) != 0)
            {
                error = "XNA Effect container length is not 4-byte aligned";
                return false;
            }

            if (!IsContainer(container))
            {
                error = "XNA Effect container magic is invalid (expected 0xBCF00BCF)";
                return false;
            }

            var headerSize = ReadUInt32(container, 4);
            if (headerSize != HeaderSize)
            {
                error = "XNA Effect container headerSize must be 16";
                return false;
            }

            for (var i = 8; i < HeaderSize; i++)
            {
                if (container[i] != 0)
                {
                    error = "XNA Effect container reserved bytes must be zero";
                    return false;
                }
            }

            if (container.Length < HeaderSize + MinimumRawLength)
            {
                error = "XNA Effect container payload is missing or truncated";
                return false;
            }

            if (!HasRawSignature(container, HeaderSize))
            {
                error = "XNA Effect container payload is not a D3D9 FXO";
                return false;
            }

            payload = new byte[container.Length - HeaderSize];
            Buffer.BlockCopy(container, HeaderSize, payload, 0, payload.Length);
            return true;
        }

        private static bool HasRawSignature(byte[] bytes, int offset)
        {
            if (bytes.Length < offset + RawSignature.Length)
                return false;

            for (var i = 0; i < RawSignature.Length; i++)
            {
                if (bytes[offset + i] != RawSignature[i])
                    return false;
            }

            return true;
        }

        private static uint ReadUInt32(byte[] bytes, int offset)
        {
            return (uint)(
                bytes[offset] |
                (bytes[offset + 1] << 8) |
                (bytes[offset + 2] << 16) |
                (bytes[offset + 3] << 24));
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)(value & 0xFF);
            bytes[offset + 1] = (byte)((value >> 8) & 0xFF);
            bytes[offset + 2] = (byte)((value >> 16) & 0xFF);
            bytes[offset + 3] = (byte)((value >> 24) & 0xFF);
        }
    }
}

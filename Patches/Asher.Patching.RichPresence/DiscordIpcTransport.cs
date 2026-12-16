using System;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Web.Script.Serialization;

namespace Asher.Patching.RichPresence
{
    /// <summary>
    /// Minimal Discord local IPC transport (Windows named pipe). It sends SET_ACTIVITY with the
    /// current game process id and Dust's public Discord application id. No OAuth token is used.
    /// </summary>
    public sealed class DiscordIpcTransport : IPresenceTransport
    {
        public const string DustApplicationId = "496580906916511764";

        private const int MaxResponseFrames = 4;
        private static readonly TimeSpan ErrorLogInterval = TimeSpan.FromSeconds(30);

        private readonly string _applicationId;
        private readonly int _processId;
        private readonly string _pipeNamePrefix;
        private readonly Action<string>? _log;
        private readonly object _writeSync = new object();

        private NamedPipeClientStream? _pipe;
        private DateTime _lastUnavailableLogUtc = DateTime.MinValue;
        private string? _lastHandshakeError;
        private DateTime _lastHandshakeErrorAt = DateTime.MinValue;

        public DiscordIpcTransport(
            string? applicationId = null,
            int? processId = null,
            Action<string>? log = null,
            string? pipeNamePrefix = null)
        {
            _applicationId = string.IsNullOrWhiteSpace(applicationId)
                ? DustApplicationId
                : applicationId!;
            _processId = processId ?? Process.GetCurrentProcess().Id;
            _pipeNamePrefix = string.IsNullOrWhiteSpace(pipeNamePrefix)
                ? "discord-ipc-"
                : pipeNamePrefix!;
            _log = log;
        }

        public bool IsConnected
        {
            get
            {
                try
                {
                    return _pipe != null && _pipe.IsConnected;
                }
                catch
                {
                    return false;
                }
            }
        }

        public bool Connect()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                Log("Discord IPC is only implemented on Windows");
                return false;
            }

            if (IsConnected)
                return true;

            Disconnect();

            for (var index = 0; index < 10; index++)
            {
                NamedPipeClientStream? pipe = null;
                try
                {
                    pipe = new NamedPipeClientStream(
                        ".",
                        _pipeNamePrefix + index,
                        PipeDirection.InOut,
                        PipeOptions.None);

                    pipe.Connect(200);
                    if (pipe.CanTimeout)
                        pipe.ReadTimeout = 1500;
                    _pipe = pipe;

                    WriteFrame(0, "{\"v\":1,\"client_id\":\"" + Escape(_applicationId) + "\"}");
                    var response = ReadResponse(stopOnReady: true);

                    if (response == null)
                    {
                        LogHandshakeError("handshake failed: no response");
                        Disconnect();
                        continue;
                    }

                    if (response.IsError)
                    {
                        LogHandshakeError("handshake rejected: " + response.ErrorText);
                        Disconnect();
                        continue;
                    }

                    if (!string.Equals(response.Evt, "READY", StringComparison.OrdinalIgnoreCase))
                    {
                        LogHandshakeError(
                            "handshake failed: " + (response.Evt ?? response.Cmd ?? "unexpected response"));
                        Disconnect();
                        continue;
                    }

                    Log("connected to " + _pipeNamePrefix + index);
                    return true;
                }
                catch
                {
                    try { pipe?.Dispose(); } catch { }
                    _pipe = null;
                }
            }

            if (DateTime.UtcNow - _lastUnavailableLogUtc >= ErrorLogInterval)
            {
                _lastUnavailableLogUtc = DateTime.UtcNow;
                Log("Discord client not available");
            }
            return false;
        }

        public void Disconnect()
        {
            var pipe = _pipe;
            _pipe = null;

            try { pipe?.Dispose(); } catch { }
        }

        public PresenceSendResult Send(PresenceActivity activity)
        {
            if (activity == null || !IsConnected)
                return PresenceSendResult.NotConnected();

            try
            {
                WriteFrame(1, BuildActivityJson(activity));
                var response = ReadResponse(stopOnReady: false);

                if (response == null)
                {
                    Disconnect();
                    return PresenceSendResult.TransportFailure("no response from Discord");
                }

                if (response.IsError)
                    return PresenceSendResult.Rejected(response.ErrorText);

                return PresenceSendResult.Sent();
            }
            catch (Exception ex)
            {
                Disconnect();
                return PresenceSendResult.TransportFailure(ex.Message);
            }
        }

        /// <summary>
        /// Reads frames until the command response or an explicit Discord error. Unrelated
        /// dispatch events are skipped so they cannot mask a rejection.
        /// </summary>
        private RpcResponse? ReadResponse(bool stopOnReady)
        {
            for (var i = 0; i < MaxResponseFrames; i++)
            {
                if (!ReadFrame(out var opcode, out var json))
                    return null;

                if (opcode != 1 || string.IsNullOrEmpty(json))
                    continue;

                RpcResponse? response;
                try
                {
                    response = new JavaScriptSerializer().Deserialize<RpcResponse>(json);
                }
                catch (Exception ex)
                {
                    Log("response parse failed: " + ex.Message);
                    return null;
                }

                if (response == null)
                    continue;

                if (response.IsError)
                    return response;

                if (string.Equals(response.Cmd, "SET_ACTIVITY", StringComparison.OrdinalIgnoreCase))
                    return response;

                if (stopOnReady
                    && string.Equals(response.Evt, "READY", StringComparison.OrdinalIgnoreCase))
                {
                    return response;
                }
            }

            return null;
        }

        private string BuildActivityJson(PresenceActivity activity)
        {
            var builder = new StringBuilder(512);
            builder.Append("{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":");
            builder.Append(_processId);
            builder.Append(",\"activity\":{\"details\":\"");
            builder.Append(Escape(activity.Details));
            builder.Append('"');

            if (!string.IsNullOrWhiteSpace(activity.State))
            {
                builder.Append(",\"state\":\"");
                builder.Append(Escape(activity.State));
                builder.Append('"');
            }

            if (activity.StartTimestamp.HasValue)
            {
                builder.Append(",\"timestamps\":{\"start\":");
                builder.Append(activity.StartTimestamp.Value.ToUnixTimeSeconds());
                builder.Append('}');
            }

            builder.Append(",\"instance\":false}},\"nonce\":\"");
            builder.Append(Guid.NewGuid().ToString("D"));
            builder.Append("\"}");
            return builder.ToString();
        }

        private void WriteFrame(int opcode, string json)
        {
            var payload = Encoding.UTF8.GetBytes(json);
            var header = new byte[8];
            WriteLittleEndian(header, 0, opcode);
            WriteLittleEndian(header, 4, payload.Length);

            lock (_writeSync)
            {
                var pipe = _pipe;
                if (pipe == null || !pipe.IsConnected)
                    throw new InvalidOperationException("Discord IPC is not connected.");

                pipe.Write(header, 0, header.Length);
                pipe.Write(payload, 0, payload.Length);
                pipe.Flush();
            }
        }

        private bool ReadFrame(out int opcode, out string json)
        {
            opcode = 0;
            json = string.Empty;

            var header = new byte[8];
            if (!ReadExactly(header, 0, header.Length))
                return false;

            opcode = ReadLittleEndian(header, 0);
            var length = ReadLittleEndian(header, 4);
            if (length < 0 || length > 1024 * 1024)
                return false;

            var payload = new byte[length];
            if (!ReadExactly(payload, 0, length))
                return false;

            json = Encoding.UTF8.GetString(payload);
            return true;
        }

        private bool ReadExactly(byte[] buffer, int offset, int count)
        {
            var total = 0;
            while (total < count)
            {
                var pipe = _pipe;
                if (pipe == null)
                    return false;

                var read = pipe.Read(buffer, offset + total, count - total);
                if (read <= 0)
                    return false;
                total += read;
            }

            return true;
        }

        private static void WriteLittleEndian(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        private static int ReadLittleEndian(byte[] buffer, int offset) =>
            buffer[offset]
            | (buffer[offset + 1] << 8)
            | (buffer[offset + 2] << 16)
            | (buffer[offset + 3] << 24);

        private static string Escape(string value) =>
            (value ?? string.Empty)
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\t", "\\t");

        private void LogHandshakeError(string message)
        {
            if (string.Equals(message, _lastHandshakeError, StringComparison.Ordinal)
                && DateTime.UtcNow - _lastHandshakeErrorAt < ErrorLogInterval)
            {
                return;
            }

            _lastHandshakeError = message;
            _lastHandshakeErrorAt = DateTime.UtcNow;
            Log(message);
        }

        private void Log(string message) => _log?.Invoke("[RichPresence] " + message);

        /// <summary>Discord RPC response envelope; unknown fields are ignored by both serializers.</summary>
        public sealed class RpcResponse
        {
            public string? Cmd { get; set; }
            public string? Evt { get; set; }
            public string? Nonce { get; set; }
            public RpcError? Data { get; set; }

            public bool IsError =>
                string.Equals(Evt, "ERROR", StringComparison.OrdinalIgnoreCase);

            public string ErrorText =>
                Data?.Message
                ?? Data?.Code?.ToString()
                ?? "Discord rejected the activity";
        }

        public sealed class RpcError
        {
            public int? Code { get; set; }
            public string? Message { get; set; }
        }
    }
}

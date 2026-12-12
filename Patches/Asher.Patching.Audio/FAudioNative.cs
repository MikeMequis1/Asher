using System;
using System.Runtime.InteropServices;

namespace Asher.Patching.Audio
{
    /// <summary>P/Invoke surface for FAudio 26.12 (native Win32 build, x86).</summary>
    public static class FAudioNative
    {
        public const string Dll = "FAudio.dll";
        public const uint DefaultProcessor = 0xFFFFFFFF;
        public const uint EndOfStream = 0x0040;
        public const uint LoopInfinite = 255;
        public const uint CommitNow = 0;
        public const uint DefaultChannels = 0;
        public const uint DefaultSampleRate = 0;
        public const uint VoiceNoSamplesPlayed = 0x0100;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct WaveFormatEx
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Buffer
        {
            public uint Flags;
            public uint AudioBytes;
            public IntPtr pAudioData;
            public uint PlayBegin;
            public uint PlayLength;
            public uint LoopBegin;
            public uint LoopLength;
            public uint LoopCount;
            public IntPtr pContext;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct VoiceState
        {
            public IntPtr pCurrentBufferContext;
            public uint BuffersQueued;
            public ulong SamplesPlayed;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct VoiceCallback
        {
            public IntPtr OnBufferEnd;
            public IntPtr OnBufferStart;
            public IntPtr OnLoopEnd;
            public IntPtr OnStreamEnd;
            public IntPtr OnVoiceError;
            public IntPtr OnVoiceProcessingPassEnd;
            public IntPtr OnVoiceProcessingPassStart;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void OnBufferEndDelegate(IntPtr callback, IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void OnVoiceErrorDelegate(IntPtr callback, IntPtr context, uint error);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudioCreate(out IntPtr audio, uint flags, uint processor);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudio_GetDeviceCount(IntPtr audio, out uint count);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudio_CreateMasteringVoice(
            IntPtr audio, out IntPtr voice, uint channels, uint sampleRate, uint flags,
            uint deviceIndex, IntPtr effectChain);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudio_CreateSourceVoice(
            IntPtr audio, out IntPtr voice, ref WaveFormatEx format, uint flags,
            float maxFrequencyRatio, IntPtr callback, IntPtr sends, IntPtr effectChain);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudioSourceVoice_SubmitSourceBuffer(
            IntPtr voice, ref Buffer buffer, IntPtr bufferWma);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudioSourceVoice_Start(IntPtr voice, uint flags, uint operationSet);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudioSourceVoice_Stop(IntPtr voice, uint flags, uint operationSet);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudioSourceVoice_FlushSourceBuffers(IntPtr voice);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void FAudioSourceVoice_GetState(
            IntPtr voice, out VoiceState state, uint flags);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudioVoice_SetVolume(IntPtr voice, float volume, uint operationSet);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void FAudioVoice_DestroyVoice(IntPtr voice);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FAudio_Release(IntPtr audio);

        public static string Error(uint code)
        {
            return "0x" + code.ToString("X8");
        }
    }

    public sealed class FAudioException : Exception
    {
        public FAudioException(string message) : base(message) { }
    }
}



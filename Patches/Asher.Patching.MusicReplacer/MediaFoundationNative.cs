using System;
using System.Runtime.InteropServices;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>
    /// Minimal Media Foundation source-reader surface used to decode non-PCM16 WAV, MP3, M4A/AAC
    /// and ADTS AAC. The OS supplies the codecs; nothing extra is redistributed.
    /// </summary>
    internal static class MediaFoundationNative
    {
        public const uint FirstAudioStream = 0xFFFFFFFD;
        public const uint ErrorFlag = 0x1;
        public const uint EndOfStreamFlag = 0x2;
        private const uint MfVersion = 0x00020070;
        private const uint MfStartupFull = 0;

        private static readonly object InitSync = new object();
        private static bool _initialized;

        public static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
        public static readonly Guid MFAudioFormat_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");
        public static readonly Guid MFAudioFormat_Float = new Guid("00000003-0000-0010-8000-00aa00389b71");
        public static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        public static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");

        public static void EnsureInitialized()
        {
            lock (InitSync)
            {
                if (_initialized) return;
                try
                {
                    int hr = MFStartup(MfVersion, MfStartupFull);
                    if (hr < 0)
                        throw new MusicAssetException("Media Foundation startup failed: " + HResult(hr));
                    _initialized = true;
                    AppDomain.CurrentDomain.ProcessExit += delegate { try { MFShutdown(); } catch { } };
                }
                catch (MusicAssetException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new MusicAssetException("Media Foundation is unavailable: " + ex.Message);
                }
            }
        }

        public static IMFSourceReader CreateSourceReader(string path)
        {
            IMFSourceReader reader;
            int hr = MFCreateSourceReaderFromURL(path, IntPtr.Zero, out reader);
            if (hr < 0)
                throw new MusicAssetException("Media Foundation could not open audio file: " + HResult(hr));
            return reader;
        }

        public static void ConfigureFloatOutput(IMFSourceReader reader, out int channels, out int sampleRate)
        {
            IMFMediaType requested = null;
            IMFMediaType current = null;
            try
            {
                int hr = MFCreateMediaType(out requested);
                Check(hr, "MFCreateMediaType");

                Guid majorKey = MF_MT_MAJOR_TYPE;
                Guid audioMajor = MFMediaType_Audio;
                hr = requested.SetGUID(ref majorKey, ref audioMajor);
                Check(hr, "set audio major type");

                Guid subtypeKey = MF_MT_SUBTYPE;
                Guid floatSubtype = MFAudioFormat_Float;
                hr = requested.SetGUID(ref subtypeKey, ref floatSubtype);
                Check(hr, "set float subtype");

                hr = reader.SetCurrentMediaType(FirstAudioStream, IntPtr.Zero, requested);
                Check(hr, "select float output");

                hr = reader.SetStreamSelection(FirstAudioStream, true);
                Check(hr, "select audio stream");

                hr = reader.GetCurrentMediaType(FirstAudioStream, out current);
                Check(hr, "read current media type");

                Guid actualSubtype;
                hr = current.GetGUID(ref subtypeKey, out actualSubtype);
                Check(hr, "read output subtype");
                if (actualSubtype != MFAudioFormat_Float && actualSubtype != MFAudioFormat_PCM)
                    throw new MusicAssetException("unsupported Media Foundation output format");

                Guid channelsKey = MF_MT_AUDIO_NUM_CHANNELS;
                uint channelCount;
                hr = current.GetUINT32(ref channelsKey, out channelCount);
                Check(hr, "read channel count");
                if (channelCount != 1 && channelCount != 2)
                    throw new MusicAssetException("only mono/stereo audio is supported");

                Guid rateKey = MF_MT_AUDIO_SAMPLES_PER_SECOND;
                uint rate;
                hr = current.GetUINT32(ref rateKey, out rate);
                Check(hr, "read sample rate");
                if (rate < 8000 || rate > 192000)
                    throw new MusicAssetException("implausible sample rate: " + rate);

                channels = (int)channelCount;
                sampleRate = (int)rate;
                if (actualSubtype == MFAudioFormat_PCM)
                    throw new MusicAssetException("Media Foundation did not return float PCM output");
            }
            finally
            {
                Release(requested);
                Release(current);
            }
        }

        public static void Release(object comObject)
        {
            if (comObject == null) return;
            try
            {
                if (Marshal.IsComObject(comObject))
                    Marshal.ReleaseComObject(comObject);
            }
            catch
            {
                // Best-effort COM cleanup.
            }
        }

        public static string HResult(int hr)
        {
            return "0x" + ((uint)hr).ToString("X8");
        }

        private static void Check(int hr, string operation)
        {
            if (hr < 0)
                throw new MusicAssetException("Media Foundation " + operation + " failed: " + HResult(hr));
        }

        [DllImport("mfplat.dll")]
        private static extern int MFStartup(uint version, uint flags);

        [DllImport("mfplat.dll")]
        private static extern int MFShutdown();

        [DllImport("mfplat.dll")]
        private static extern int MFCreateMediaType(out IMFMediaType mediaType);

        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
        private static extern int MFCreateSourceReaderFromURL(
            [MarshalAs(UnmanagedType.LPWStr)] string url,
            IntPtr attributes,
            [MarshalAs(UnmanagedType.Interface)] out IMFSourceReader sourceReader);

        [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMFAttributes
        {
            [PreserveSig] int GetItem(ref Guid guidKey, IntPtr pValue);
            [PreserveSig] int GetItemType(ref Guid guidKey, out int pType);
            [PreserveSig] int CompareItem(ref Guid guidKey, IntPtr value, out int pbResult);
            [PreserveSig] int Compare(IntPtr pTheirs, int matchType, out int pbResult);
            [PreserveSig] int GetUINT32(ref Guid guidKey, out uint punValue);
            [PreserveSig] int GetUINT64(ref Guid guidKey, out ulong punValue);
            [PreserveSig] int GetDouble(ref Guid guidKey, out double pfValue);
            [PreserveSig] int GetGUID(ref Guid guidKey, out Guid pguidValue);
            [PreserveSig] int GetStringLength(ref Guid guidKey, out uint pcchLength);
            [PreserveSig] int GetString(ref Guid guidKey, IntPtr pwszValue, uint cchBufSize, out uint pcchLength);
            [PreserveSig] int GetAllocatedString(ref Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);
            [PreserveSig] int GetBlobSize(ref Guid guidKey, out uint pcbBlobSize);
            [PreserveSig] int GetBlob(ref Guid guidKey, IntPtr pBuf, uint cbBufSize, out uint pcbBlobSize);
            [PreserveSig] int GetAllocatedBlob(ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
            [PreserveSig] int GetUnknown(ref Guid guidKey, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int SetItem(ref Guid guidKey, IntPtr value);
            [PreserveSig] int DeleteItem(ref Guid guidKey);
            [PreserveSig] int DeleteAllItems();
            [PreserveSig] int SetUINT32(ref Guid guidKey, uint unValue);
            [PreserveSig] int SetUINT64(ref Guid guidKey, ulong unValue);
            [PreserveSig] int SetDouble(ref Guid guidKey, double fValue);
            [PreserveSig] int SetGUID(ref Guid guidKey, ref Guid guidValue);
            [PreserveSig] int SetString(ref Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
            [PreserveSig] int SetBlob(ref Guid guidKey, IntPtr pBuf, uint cbBufSize);
            [PreserveSig] int SetUnknown(ref Guid guidKey, IntPtr pUnknown);
            [PreserveSig] int LockStore();
            [PreserveSig] int UnlockStore();
            [PreserveSig] int GetCount(out uint pcItems);
            [PreserveSig] int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
            [PreserveSig] int CopyAllItems(IntPtr pDest);
        }

        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMFMediaType
        {
            [PreserveSig] int GetItem(ref Guid guidKey, IntPtr pValue);
            [PreserveSig] int GetItemType(ref Guid guidKey, out int pType);
            [PreserveSig] int CompareItem(ref Guid guidKey, IntPtr value, out int pbResult);
            [PreserveSig] int Compare(IntPtr pTheirs, int matchType, out int pbResult);
            [PreserveSig] int GetUINT32(ref Guid guidKey, out uint punValue);
            [PreserveSig] int GetUINT64(ref Guid guidKey, out ulong punValue);
            [PreserveSig] int GetDouble(ref Guid guidKey, out double pfValue);
            [PreserveSig] int GetGUID(ref Guid guidKey, out Guid pguidValue);
            [PreserveSig] int GetStringLength(ref Guid guidKey, out uint pcchLength);
            [PreserveSig] int GetString(ref Guid guidKey, IntPtr pwszValue, uint cchBufSize, out uint pcchLength);
            [PreserveSig] int GetAllocatedString(ref Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);
            [PreserveSig] int GetBlobSize(ref Guid guidKey, out uint pcbBlobSize);
            [PreserveSig] int GetBlob(ref Guid guidKey, IntPtr pBuf, uint cbBufSize, out uint pcbBlobSize);
            [PreserveSig] int GetAllocatedBlob(ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
            [PreserveSig] int GetUnknown(ref Guid guidKey, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int SetItem(ref Guid guidKey, IntPtr value);
            [PreserveSig] int DeleteItem(ref Guid guidKey);
            [PreserveSig] int DeleteAllItems();
            [PreserveSig] int SetUINT32(ref Guid guidKey, uint unValue);
            [PreserveSig] int SetUINT64(ref Guid guidKey, ulong unValue);
            [PreserveSig] int SetDouble(ref Guid guidKey, double fValue);
            [PreserveSig] int SetGUID(ref Guid guidKey, ref Guid guidValue);
            [PreserveSig] int SetString(ref Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
            [PreserveSig] int SetBlob(ref Guid guidKey, IntPtr pBuf, uint cbBufSize);
            [PreserveSig] int SetUnknown(ref Guid guidKey, IntPtr pUnknown);
            [PreserveSig] int LockStore();
            [PreserveSig] int UnlockStore();
            [PreserveSig] int GetCount(out uint pcItems);
            [PreserveSig] int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
            [PreserveSig] int CopyAllItems(IntPtr pDest);
            [PreserveSig] int GetMajorType(out Guid majorType);
            [PreserveSig] int IsCompressedFormat(out int compressed);
            [PreserveSig] int IsEqual(IntPtr other, out uint flags);
            [PreserveSig] int GetRepresentation(Guid representation, out IntPtr value);
            [PreserveSig] int FreeRepresentation(Guid representation, IntPtr value);
        }

        [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr buffer, out uint maxLength, out uint currentLength);
            [PreserveSig] int Unlock();
            [PreserveSig] int GetCurrentLength(out uint currentLength);
            [PreserveSig] int SetCurrentLength(uint currentLength);
            [PreserveSig] int GetMaxLength(out uint maxLength);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMFSample
        {
            [PreserveSig] int GetItem(ref Guid guidKey, IntPtr pValue);
            [PreserveSig] int GetItemType(ref Guid guidKey, out int pType);
            [PreserveSig] int CompareItem(ref Guid guidKey, IntPtr value, out int pbResult);
            [PreserveSig] int Compare(IntPtr pTheirs, int matchType, out int pbResult);
            [PreserveSig] int GetUINT32(ref Guid guidKey, out uint punValue);
            [PreserveSig] int GetUINT64(ref Guid guidKey, out ulong punValue);
            [PreserveSig] int GetDouble(ref Guid guidKey, out double pfValue);
            [PreserveSig] int GetGUID(ref Guid guidKey, out Guid pguidValue);
            [PreserveSig] int GetStringLength(ref Guid guidKey, out uint pcchLength);
            [PreserveSig] int GetString(ref Guid guidKey, IntPtr pwszValue, uint cchBufSize, out uint pcchLength);
            [PreserveSig] int GetAllocatedString(ref Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);
            [PreserveSig] int GetBlobSize(ref Guid guidKey, out uint pcbBlobSize);
            [PreserveSig] int GetBlob(ref Guid guidKey, IntPtr pBuf, uint cbBufSize, out uint pcbBlobSize);
            [PreserveSig] int GetAllocatedBlob(ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
            [PreserveSig] int GetUnknown(ref Guid guidKey, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int SetItem(ref Guid guidKey, IntPtr value);
            [PreserveSig] int DeleteItem(ref Guid guidKey);
            [PreserveSig] int DeleteAllItems();
            [PreserveSig] int SetUINT32(ref Guid guidKey, uint unValue);
            [PreserveSig] int SetUINT64(ref Guid guidKey, ulong unValue);
            [PreserveSig] int SetDouble(ref Guid guidKey, double fValue);
            [PreserveSig] int SetGUID(ref Guid guidKey, ref Guid guidValue);
            [PreserveSig] int SetString(ref Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
            [PreserveSig] int SetBlob(ref Guid guidKey, IntPtr pBuf, uint cbBufSize);
            [PreserveSig] int SetUnknown(ref Guid guidKey, IntPtr pUnknown);
            [PreserveSig] int LockStore();
            [PreserveSig] int UnlockStore();
            [PreserveSig] int GetCount(out uint pcItems);
            [PreserveSig] int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
            [PreserveSig] int CopyAllItems(IntPtr pDest);
            [PreserveSig] int GetSampleFlags(out uint flags);
            [PreserveSig] int SetSampleFlags(uint flags);
            [PreserveSig] int GetSampleTime(out long time);
            [PreserveSig] int SetSampleTime(long time);
            [PreserveSig] int GetSampleDuration(out long duration);
            [PreserveSig] int SetSampleDuration(long duration);
            [PreserveSig] int GetBufferCount(out uint count);
            [PreserveSig] int GetBufferByIndex(uint index, out IMFMediaBuffer buffer);
            [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
        }

        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMFSourceReader
        {
            [PreserveSig] int GetStreamSelection(uint streamIndex, [MarshalAs(UnmanagedType.Bool)] out bool selected);
            [PreserveSig] int SetStreamSelection(uint streamIndex, [MarshalAs(UnmanagedType.Bool)] bool selected);
            [PreserveSig] int GetNativeMediaType(uint streamIndex, uint mediaTypeIndex, out IMFMediaType mediaType);
            [PreserveSig] int GetCurrentMediaType(uint streamIndex, [MarshalAs(UnmanagedType.Interface)] out IMFMediaType mediaType);
            [PreserveSig] int SetCurrentMediaType(uint streamIndex, IntPtr reserved, [MarshalAs(UnmanagedType.Interface)] IMFMediaType mediaType);
            [PreserveSig] int SetCurrentPosition(ref Guid timeFormat, IntPtr position);
            [PreserveSig] int ReadSample(uint streamIndex, uint controlFlags, out uint actualStreamIndex,
                out uint streamFlags, out long timestamp, [MarshalAs(UnmanagedType.Interface)] out IMFSample sample);
            [PreserveSig] int Flush(uint streamIndex);
            [PreserveSig] int GetServiceForStream(uint streamIndex, ref Guid service, ref Guid riid, out IntPtr obj);
            [PreserveSig] int GetPresentationAttribute(uint streamIndex, ref Guid attribute, IntPtr value);
        }
    }
}

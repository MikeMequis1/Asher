using System;
using System.Threading;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Non-invasive probe of the global mutex Dust creates in Dust.Program.Main.
    /// The mutex is never created, acquired or released here.
    /// </summary>
    public sealed class DustMutexProbe : IDustInstanceProbe
    {
        public const string MutexName = @"Global\8468ca28-4f7e-4fc3-bf03-e4d3bb5f80cb";

        private string _detail = "not probed";

        public string Detail
        {
            get { return _detail; }
        }

        public DustInstanceState Probe()
        {
            try
            {
                using (Mutex.OpenExisting(MutexName))
                {
                    _detail = "mutex present";
                    return DustInstanceState.Present;
                }
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                _detail = "mutex absent";
                return DustInstanceState.Absent;
            }
            catch (UnauthorizedAccessException)
            {
                _detail = "mutex exists but access was denied";
                return DustInstanceState.Unknown;
            }
            catch (Exception ex)
            {
                _detail = ex.GetType().Name + ": " + ex.Message;
                return DustInstanceState.Unknown;
            }
        }
    }
}

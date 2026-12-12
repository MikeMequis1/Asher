using System;

namespace Asher.Patching.Audio
{
    public sealed class Xwb2Exception : Exception
    {
        public Xwb2Exception(string message) : base(message) { }
    }

    public sealed class Xsb2Exception : Exception
    {
        public Xsb2Exception(string message) : base(message) { }
    }

    public sealed class AdpcmException : Exception
    {
        public AdpcmException(string message) : base(message) { }
    }
}



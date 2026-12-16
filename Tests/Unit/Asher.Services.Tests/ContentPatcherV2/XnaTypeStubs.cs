// Offline stand-ins whose full names match the XNA types the v2 loaders declare. The loaders are
// intentionally free of XNA references, so these stubs let the net8 test runner exercise them.
namespace Microsoft.Xna.Framework.Graphics
{
    internal sealed class Texture2D : System.IDisposable
    {
        public int DisposeCount { get; private set; }
        public void Dispose() => DisposeCount++;
    }
}

namespace Microsoft.Xna.Framework.Media
{
    internal sealed class Song : System.IDisposable
    {
        public int DisposeCount { get; private set; }
        public void Dispose() => DisposeCount++;
    }
}

namespace Microsoft.Xna.Framework.Graphics
{
    internal sealed class Effect : System.IDisposable
    {
        public int DisposeCount { get; private set; }
        public bool ThrowOnDispose { get; set; }

        public void Dispose()
        {
            DisposeCount++;
            if (ThrowOnDispose)
                throw new System.InvalidOperationException("simulated dispose failure");
        }
    }
}

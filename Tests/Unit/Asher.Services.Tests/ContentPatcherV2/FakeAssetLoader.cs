using Asher.Patching.ContentPatcher.V2;

namespace Asher.Services.Tests;

internal sealed class FakeLoader : IAssetReplacementLoader
{
    private readonly Type _assetType;

    public FakeLoader(string typeName, Type assetType)
    {
        TypeName = typeName;
        _assetType = assetType;
    }

    public string TypeName { get; }
    public string AssetTypeFullName => _assetType.FullName!;
    public object? Value { get; set; }
    public bool OwnsInstance { get; set; } = true;
    public IReplacementDisposalPolicy? DisposalPolicy { get; set; }

    public bool CanLoad(Type assetType) => assetType == _assetType;

    public bool TryLoad(AssetLoadContext context, out object value, out string error)
    {
        value = Value!;
        error = Value == null ? "no value" : string.Empty;
        return Value != null;
    }
}

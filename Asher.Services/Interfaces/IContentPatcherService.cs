using Asher.Services.Application.Contracts;
using Asher.Services.ContentPatcher;

namespace Asher.Services.Interfaces
{
    public interface IContentPatcherService
    {
        ContentPatcherStateDto GetState();
        Task<IReadOnlyList<ContentReplacement>> GetReplacementsAsync();
        Task<bool> AddReplacementAsync(string target, string sourceFilePath);
        Task<bool> UpdateReplacementAsync(
            string originalTarget,
            string target,
            string? sourceFilePath,
            bool enabled);
        Task<bool> RemoveReplacementAsync(string target);
        Task<bool> SetReplacementEnabledAsync(string target, bool enabled);
    }
}

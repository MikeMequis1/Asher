using Asher.Services.Application.Contracts;

namespace Asher.Services.Interfaces
{
    public interface IMusicReplacerService
    {
        Task<MusicReplacerStateDto> GetStateAsync(CancellationToken cancellationToken = default);
        Task<MusicReplacerResultDto> ImportAsync(
            string cue,
            string sourceFilePath,
            CancellationToken cancellationToken = default);
        Task<MusicReplacerResultDto> RemoveAsync(
            string cue,
            CancellationToken cancellationToken = default);
        Task<MusicReplacerResultDto> SetGainAsync(
            string cue,
            double gainDb,
            CancellationToken cancellationToken = default);

        Task<MusicReplacerFileInfoDto> InspectAsync(
            string sourceFilePath,
            CancellationToken cancellationToken = default);
    }
}

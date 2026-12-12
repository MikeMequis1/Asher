using Asher.Services.Application.Contracts;

namespace Asher.Services.Interfaces
{
    public interface IAudioReplacementService
    {
        Task<AudioManagerStateDto> GetStateAsync(CancellationToken cancellationToken = default);
        Task<AudioManagerResultDto> ImportAsync(
            string cue,
            string sourceFilePath,
            CancellationToken cancellationToken = default);
        Task<AudioManagerResultDto> RemoveAsync(
            string cue,
            CancellationToken cancellationToken = default);
        Task<AudioManagerResultDto> SetGainAsync(
            string cue,
            double gainDb,
            CancellationToken cancellationToken = default);

        Task<AudioFileInfoDto> InspectAsync(
            string sourceFilePath,
            CancellationToken cancellationToken = default);
    }
}

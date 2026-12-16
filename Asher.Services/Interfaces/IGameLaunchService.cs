namespace Asher.Services.Interfaces
{
    public interface IGameLaunchService
    {
        string? ResolveGameFolderPath();
        bool TryLaunchGame(out string? errorMessage);

        Asher.Services.Application.OperationResult LaunchGame()
        {
            if (TryLaunchGame(out var errorMessage))
                return Asher.Services.Application.OperationResult.Succeeded();

            return Asher.Services.Application.OperationResult.Failed(errorMessage, "launch_failed");
        }

        Asher.Services.Application.OperationResult LaunchStaging(string stagingId) =>
            Asher.Services.Application.OperationResult.Failed(
                "Staging launch is not supported.",
                "staging_launch_unavailable");
    }
}

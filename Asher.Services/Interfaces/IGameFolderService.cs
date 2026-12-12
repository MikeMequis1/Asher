using Asher.Core.Models;

namespace Asher.Services.Interfaces
{
    public interface IGameFolderService
    {
        GameFolderInfo DetectGameFolder();
        IReadOnlyList<GameFolderInfo> DetectGameFolders();
        GameFolderInfo GetInfo(string folderPath);
    }
}

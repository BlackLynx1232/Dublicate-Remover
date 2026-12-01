using System.IO;
using File_Cleaner.Models;

namespace File_Cleaner.Services;

public sealed class DriveService
{
    public IReadOnlyList<DriveItem> GetAvailableDrives()
    {
        return DriveInfo.GetDrives()
            .Where(drive => drive.IsReady)
            .Select(drive => new DriveItem
            {
                Name = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Локальный диск" : drive.VolumeLabel,
                RootPath = drive.RootDirectory.FullName,
                TotalSize = drive.TotalSize,
                AvailableFreeSpace = drive.AvailableFreeSpace
            })
            .ToList();
    }
}

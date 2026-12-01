namespace File_Cleaner.Models;

public sealed class DriveItem
{
    public string Name { get; init; } = string.Empty;
    public string RootPath { get; init; } = string.Empty;
    public long TotalSize { get; init; }
    public long AvailableFreeSpace { get; init; }
    public long UsedSpace => TotalSize - AvailableFreeSpace;
    public double UsedPercent => TotalSize == 0 ? 0 : UsedSpace * 100d / TotalSize;
}

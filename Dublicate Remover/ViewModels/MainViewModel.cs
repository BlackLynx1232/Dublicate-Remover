using File_Cleaner.Services;

namespace File_Cleaner.ViewModels;

public sealed class MainViewModel
{
    public DriveService Drives { get; } = new();
    public FileSystemService FileSystem { get; } = new();
}

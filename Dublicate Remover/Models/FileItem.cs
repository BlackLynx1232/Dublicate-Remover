using System.IO;

namespace File_Cleaner.Models;

public sealed class FileItem
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public bool IsDirectory { get; init; }
    public long Size { get; init; }
    public DateTime CreationTime { get; init; }
    public DateTime LastWriteTime { get; init; }
    public string Type => IsDirectory ? "Папка" : Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
}

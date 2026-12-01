using System.IO;
using File_Cleaner.Models;

namespace File_Cleaner.Services;

public sealed class FileSystemService
{
    public IReadOnlyList<FileItem> GetItems(string path)
    {
        var result = new List<FileItem>();
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(path))
            {
                try { result.Add(Create(directory, true)); } catch { }
            }
            foreach (var file in Directory.EnumerateFiles(path))
            {
                try { result.Add(Create(file, false)); } catch { }
            }
        }
        catch { }
        return result.OrderByDescending(item => item.IsDirectory).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static FileItem Create(string path, bool isDirectory)
    {
        FileSystemInfo info = isDirectory ? new DirectoryInfo(path) : new FileInfo(path);
        return new FileItem { Name = info.Name, FullPath = info.FullName, IsDirectory = isDirectory, Size = isDirectory ? 0 : ((FileInfo)info).Length, CreationTime = info.CreationTime, LastWriteTime = info.LastWriteTime };
    }
}

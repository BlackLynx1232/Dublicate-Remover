using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows;
using System.Windows.Media;
using System.Windows.Data;
using MessageBox = System.Windows.MessageBox;
using File_Cleaner.ViewModels;
using File_Cleaner.Models;
using File_Cleaner.Services;
using System.Diagnostics;

namespace File_Cleaner;

public partial class MainWindow : Window
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);
    private const uint RecycleBinNoConfirmation = 0x00000001;
    private const uint RecycleBinNoProgressUi = 0x00000002;
    private const uint RecycleBinNoSound = 0x00000004;
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RecycleBinInfo { public uint Size; public long Files; public long Bytes; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? rootPath, ref RecycleBinInfo info);
    private readonly ObservableCollection<DuplicateFile> _duplicates = new();
    private readonly ObservableCollection<CacheEntry> _cacheEntries = new();
    private readonly ObservableCollection<DriveItem> _drives = new();
    private readonly FileSystemService _fileSystemService = new();
    private List<FileItem> _explorerItems = new();
    private string? _currentExplorerPath;
    private CancellationTokenSource? _scanCancellation;
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DuplicateList.ItemsSource = _duplicates;
        CacheList.ItemsSource = _cacheEntries;
        DriveList.ItemsSource = _drives;
        LoadDrives();
        ApplyTheme(false);
        UpdateSystemDriveInfo();
        UpdateRecycleBinInfo();
    }

    private void DuplicatesNavigation_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 4;
    private void CacheNavigation_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 5;
    private void HomeNavigation_Click(object sender, RoutedEventArgs e) { StatusText.Text = "Главная страница будет добавлена на этапе анализа дисков"; MainTabs.SelectedIndex = 0; }
    private void RecycleNavigation_Click(object sender, RoutedEventArgs e) { MainTabs.SelectedIndex = 3; UpdateRecycleBinInfo(); }
    private void ThemeNavigation_Click(object sender, RoutedEventArgs e) { ThemeComboBox.Focus(); ThemeComboBox.IsDropDownOpen = true; }
    private void BackNavigation_Click(object sender, RoutedEventArgs e) => StatusText.Text = "История навигации будет подключена вместе с файловым проводником";
    private void ForwardNavigation_Click(object sender, RoutedEventArgs e) => StatusText.Text = "История навигации будет подключена вместе с файловым проводником";
    private void UpNavigation_Click(object sender, RoutedEventArgs e) => StatusText.Text = "Переход вверх будет подключён вместе с файловым проводником";
    private void RefreshNavigation_Click(object sender, RoutedEventArgs e) { UpdateSystemDriveInfo(); StatusText.Text = "Состояние системы обновлено"; }

    private void UpdateRecycleBinInfo()
    {
        var info = new RecycleBinInfo { Size = (uint)Marshal.SizeOf<RecycleBinInfo>() };
        if (SHQueryRecycleBin(null, ref info) == 0) RecycleBinInfoText.Text = $"Элементов: {info.Files:N0} · Размер: {FormatSize(info.Bytes)}";
        else RecycleBinInfoText.Text = "Содержимое корзины недоступно";
    }

    private void LoadDrives()
    {
        _drives.Clear();
        foreach (var drive in new DriveService().GetAvailableDrives()) _drives.Add(drive);
    }

    private void DriveList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DriveList.SelectedItem is DriveItem drive) NavigateExplorer(drive.RootPath);
    }

    private void NavigateExplorer(string path)
    {
        if (!Directory.Exists(path)) return;
        _currentExplorerPath = path;
        ExplorerPathTextBox.Text = path;
        ExplorerSearchTextBox.Clear();
        LoadExplorerItems();
        MainTabs.SelectedIndex = 1;
    }

    private void LoadExplorerItems()
    {
        if (string.IsNullOrWhiteSpace(_currentExplorerPath)) return;
        var items = _fileSystemService.GetItems(_currentExplorerPath);
        var filter = ExplorerSearchTextBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(filter)) items = items.Where(item => item.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        _explorerItems = items.ToList();
        FileList.ItemsSource = _explorerItems;
        ExplorerDetailsText.Text = $"{items.Count} объектов\n{_currentExplorerPath}";
    }

    private void ExplorerUpButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentExplorerPath is null) return;
        var parent = Directory.GetParent(_currentExplorerPath);
        if (parent is not null) NavigateExplorer(parent.FullName);
    }

    private void ExplorerRefreshButton_Click(object sender, RoutedEventArgs e) { LoadDrives(); LoadExplorerItems(); }
    private void ExplorerSearchTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => LoadExplorerItems();
    private void ExplorerPathTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Enter) NavigateExplorer(ExplorerPathTextBox.Text.Trim()); }

    private void FileList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (FileList.SelectedItem is not FileItem item) return;
        if (item.IsDirectory) NavigateExplorer(item.FullPath);
        else try { Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true }); } catch { }
    }

    private void FileList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdateExplorerDetails();

    private void UpdateExplorerDetails()
    {
        var selected = FileList.SelectedItems.Cast<FileItem>().ToList();
        if (selected.Count == 0) { ExplorerDetailsText.Text = "Выберите файл или папку"; return; }
        if (selected.Count > 1) { ExplorerDetailsText.Text = $"Выбрано объектов: {selected.Count}\nОбщий размер: {FormatSize(selected.Sum(item => item.Size))}"; return; }
        var item = selected[0]; ExplorerDetailsText.Text = $"{item.Name}\n\nПуть:\n{item.FullPath}\n\nТип: {item.Type}\nРазмер: {FormatSize(item.Size)}\nСоздан: {item.CreationTime:g}\nИзменён: {item.LastWriteTime:g}";
    }

    private void OpenSelectedFile_Click(object sender, RoutedEventArgs e) { if (FileList.SelectedItem is FileItem item) { if (item.IsDirectory) NavigateExplorer(item.FullPath); else try { Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true }); } catch { } } }
    private void ShowSelectedProperties_Click(object sender, RoutedEventArgs e) => UpdateExplorerDetails();

    private void FileListHeader_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not System.Windows.Controls.GridViewColumnHeader header || header.Column?.DisplayMemberBinding is not System.Windows.Data.Binding binding) return;
        var view = new System.Windows.Data.ListCollectionView((System.Collections.IList)_explorerItems);
        view.SortDescriptions.Clear();
        view.SortDescriptions.Add(new System.ComponentModel.SortDescription(binding.Path.Path, System.ComponentModel.ListSortDirection.Ascending));
        FileList.ItemsSource = view;
    }

    private void UpdateSystemDriveInfo()
    {
        try
        {
            var drive = new DriveInfo("C");
            var used = drive.TotalSize - drive.AvailableFreeSpace;
            var percent = drive.TotalSize == 0 ? 0 : used * 100d / drive.TotalSize;
            CDriveBar.Value = percent;
            CDriveText.Text = $"Диск C: занято {FormatSize(used)} из {FormatSize(drive.TotalSize)} ({percent:0}%)";
        }
        catch { CDriveText.Text = "Диск C: данные недоступны"; CDriveBar.Value = 0; }
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new FolderBrowserDialog { Description = "Выберите папку для сканирования", UseDescriptionForTitle = true };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) FolderPathTextBox.Text = dialog.SelectedPath;
    }

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        var folder = FolderPathTextBox.Text;
        if (!Directory.Exists(folder)) { MessageBox.Show("Выберите существующую папку.", "File Cleaner"); return; }
        ScanButton.IsEnabled = false; DeleteButton.IsEnabled = false; EmptyState.Visibility = Visibility.Collapsed; DuplicateProgressBar.Visibility = Visibility.Visible; StatusText.Text = "Сканирование…"; _duplicates.Clear();
        _scanCancellation?.Cancel();
        _scanCancellation?.Dispose();
        _scanCancellation = new CancellationTokenSource();
        var cancellationToken = _scanCancellation.Token;
        try
        {
            IProgress<DuplicateBatch> progress = new Progress<DuplicateBatch>(batch => { foreach (var file in batch.Files) _duplicates.Add(new DuplicateFile(file, batch.Group)); UpdateSummary(); });
            await Task.Run(() => FindDuplicates(folder, cancellationToken, progress.Report), cancellationToken);
            StatusText.Text = _duplicates.Count == 0 ? "Дубликаты не найдены" : "Сканирование завершено"; EmptyState.Visibility = _duplicates.Count == 0 ? Visibility.Visible : Visibility.Collapsed; UpdateSummary();
        }
        catch (OperationCanceledException) { StatusText.Text = "Сканирование отменено"; }
        catch (Exception exception) { MessageBox.Show(exception.Message, "Ошибка сканирования", MessageBoxButton.OK, MessageBoxImage.Error); StatusText.Text = "Ошибка сканирования"; }
        finally { DuplicateProgressBar.Visibility = Visibility.Collapsed; ScanButton.IsEnabled = true; _scanCancellation?.Dispose(); _scanCancellation = null; }
    }

    private static void FindDuplicates(string folder, CancellationToken cancellationToken, Action<DuplicateBatch> reportDuplicates)
    {
        // Разные размеры сразу исключают возможность дубликата, поэтому хэшируем только кандидатов.
        var bySize = new Dictionary<long, List<FileInfo>>();
        foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { var info = new FileInfo(path); if (!bySize.TryGetValue(info.Length, out var files)) bySize[info.Length] = files = new(); files.Add(info); }
            catch { }
        }

        var duplicates = new List<FileInfo>();
        var groupNumber = 0;
        foreach (var sizeGroup in bySize.Values.Where(group => group.Count > 1))
        {
            var byHash = new Dictionary<string, List<FileInfo>>(StringComparer.Ordinal);
            foreach (var info in sizeGroup)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    using var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 64, FileOptions.SequentialScan);
                    var hash = Convert.ToHexString(SHA256.HashData(stream));
                    if (!byHash.TryGetValue(hash, out var files)) byHash[hash] = files = new();
                    files.Add(info);
                }
                catch { }
            }
            var groupDuplicates = byHash.Values.Where(group => group.Count > 1).SelectMany(group => group.Skip(1)).ToList();
            if (groupDuplicates.Count > 0) reportDuplicates(new DuplicateBatch(groupDuplicates, ++groupNumber));
        }
    }

    private async void RefreshCacheButton_Click(object sender, RoutedEventArgs e)
    {
        CacheSummaryText.Text = "Анализ кэша…"; ClearCacheButton.IsEnabled = false; CacheScanButton.IsEnabled = false; CacheProgressBar.Visibility = Visibility.Visible; _cacheEntries.Clear();
        var locations = GetCacheLocations().ToList();
        CacheProgressBar.IsIndeterminate = false; CacheProgressBar.Maximum = Math.Max(1, locations.Count); CacheProgressBar.Value = 0;
        try
        {
            for (var index = 0; index < locations.Count; index++)
            {
                var entry = await Task.Run(() => AnalyzeCache(locations[index]));
                if (entry is not null) _cacheEntries.Add(entry);
                CacheProgressBar.Value = index + 1;
                CacheSummaryText.Text = $"Проверено {index + 1} из {locations.Count} · найдено {_cacheEntries.Count}";
                await Task.Yield();
            }
            CacheSummaryText.Text = $"Найдено: {_cacheEntries.Count} расположений · {FormatSize(_cacheEntries.Sum(entry => entry.Size))}";
            ClearCacheButton.IsEnabled = _cacheEntries.Count > 0;
        }
        finally { CacheProgressBar.Visibility = Visibility.Collapsed; CacheScanButton.IsEnabled = true; }
    }

    private void ClearCacheButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = _cacheEntries.Where(entry => entry.IsSelected).ToList();
        if (selected.Count == 0) { MessageBox.Show("Выберите кэш, который нужно очистить.", "File Cleaner"); return; }
        if (MessageBox.Show($"Удалить файлы кэша ({FormatSize(selected.Sum(entry => entry.Size))})?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var deleted = 0L;
        foreach (var entry in selected) deleted += entry.Clear();
        CacheSummaryText.Text = $"Очищено: {FormatSize(deleted)} · нажмите «Обновить» для повторного анализа";
        ClearCacheButton.IsEnabled = false;
        UpdateSystemDriveInfo();
    }

    private void EmptyRecycleBinButton_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Безвозвратно очистить корзину для всех дисков?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var result = SHEmptyRecycleBin(IntPtr.Zero, null, RecycleBinNoConfirmation | RecycleBinNoProgressUi | RecycleBinNoSound);
        if (result != 0) MessageBox.Show($"Не удалось очистить корзину. Код: 0x{result:X8}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        else MessageBox.Show("Корзина очищена.", "File Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
        UpdateSystemDriveInfo();
    }

    private static IEnumerable<(string Name, string Path)> GetCacheLocations()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var temp = Path.GetTempPath();
        var locations = new List<(string, string)> { ("Временные файлы · пользователя", temp) };
        var windowsTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");
        if (Directory.Exists(windowsTemp)) locations.Add(("Временные файлы · Windows", windowsTemp));
        FindApplicationCaches(locations, local, 0);
        FindApplicationCaches(locations, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), 0);
        return locations.DistinctBy(location => location.Item2, StringComparer.OrdinalIgnoreCase);
    }

    private static void FindApplicationCaches(List<(string, string)> locations, string root, int depth)
    {
        if (depth > 5 || !Directory.Exists(root)) return;
        IEnumerable<string> directories;
        try { directories = Directory.EnumerateDirectories(root); } catch { return; }
        foreach (var directory in directories)
        {
            var name = new DirectoryInfo(directory).Name;
            if (IsCacheDirectory(name)) locations.Add(($"{GetApplicationName(root, directory)} — {name}", directory));
            FindApplicationCaches(locations, directory, depth + 1);
        }
    }

    private static string GetApplicationName(string root, string cachePath)
    {
        var relative = Path.GetRelativePath(root, cachePath);
        var firstFolder = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(firstFolder)) return "Приложение";

        var value = cachePath.ToLowerInvariant();
        if (value.Contains("google\\chrome")) return "Google Chrome";
        if (value.Contains("microsoft\\edge")) return "Microsoft Edge";
        if (value.Contains("mozilla\\firefox")) return "Mozilla Firefox";
        if (value.Contains("discord")) return "Discord";
        if (value.Contains("spotify")) return "Spotify";
        if (value.Contains("steam")) return "Steam";
        if (value.Contains("jetbrains")) return "JetBrains";
        if (value.Contains("microsoft\\teams")) return "Microsoft Teams";
        if (value.Contains("microsoft\\visualstudio")) return "Visual Studio";
        return firstFolder;
    }

    private static bool IsCacheDirectory(string name)
    {
        var value = name.Replace("_", "").Replace("-", "").ToLowerInvariant();
        return value is "cache" or "caches" or "codecache" or "gpucache" or "shadercache" or "thumbnails" or "temp" or "tmp";
    }

    private static CacheEntry? AnalyzeCache((string Name, string Path) location)
    {
        try
        {
            long size = 0; var count = 0;
            foreach (var file in Directory.EnumerateFiles(location.Path, "*", SearchOption.AllDirectories)) try { size += new FileInfo(file).Length; count++; } catch { }
            return count == 0 ? null : new CacheEntry(location.Name, location.Path, size, count, "Удаляйте осторожно: приложения могут потерять временные данные или кэш авторизации.");
        }
        catch { return null; }
    }

    private void ThemeComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        ApplyTheme(ThemeComboBox.SelectedIndex == 1);
    }

    private void ApplyTheme(bool dark)
    {
        var colors = new Dictionary<string, string>
        {
            ["WindowBg"] = dark ? "#111827" : "#F7F9FC",
            ["Surface"] = dark ? "#1F2937" : "#FFFFFF",
            ["SoftSurface"] = dark ? "#273449" : "#FAFBFD",
            ["Ink"] = dark ? "#F3F4F6" : "#172033",
            ["DriveText"] = dark ? "#FFFFFF" : "#000000",
            ["Muted"] = dark ? "#AAB4C5" : "#6B7485",
            ["Line"] = dark ? "#374151" : "#E4E8F0",
            ["ButtonSurface"] = dark ? "#374151" : "#EEF2F7",
            ["ButtonHoverSurface"] = dark ? "#4B5563" : "#E2E8F0",
            ["ButtonPressedSurface"] = dark ? "#596579" : "#CBD5E1",
            ["Accent"] = dark ? "#3B82F6" : "#2563EB",
            ["AccentHover"] = dark ? "#60A5FA" : "#1D4ED8",
            ["AccentSoft"] = dark ? "#263B5B" : "#E8F0FF",
            ["Danger"] = dark ? "#F05252" : "#E5484D",
            ["DangerHover"] = dark ? "#F87171" : "#C9363B",
            ["Warning"] = dark ? "#FBBF24" : "#9A5B00",
            ["ButtonText"] = "#FFFFFF",
            ["SelectionSurface"] = dark ? "#334B70" : "#DBEAFE",
            ["SelectionText"] = dark ? "#F3F4F6" : "#172033",
            ["TabSelectedSurface"] = dark ? "#6B7280" : "#D8DEE8",
            ["TabSelectedText"] = dark ? "#FFFFFF" : "#000000",
            ["DisabledSurface"] = dark ? "#343A46" : "#E5E7EB",
            ["DisabledText"] = dark ? "#8791A1" : "#9CA3AF",
            ["InputSurface"] = dark ? "#1B2636" : "#FAFBFD",
            ["HeaderSurface"] = dark ? "#273449" : "#F3F5F8",
            ["ProgressTrack"] = dark ? "#374151" : "#E4E8F0"
        };

        foreach (var (key, value) in colors)
        {
            Resources[key] = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(value));
        }
    }

    private void SelectAllCheckBox_Changed(object sender, RoutedEventArgs e) { foreach (var file in _duplicates) file.IsSelected = SelectAllCheckBox.IsChecked == true; UpdateSummary(); }
    private void FileSelectionChanged(object sender, RoutedEventArgs e) => UpdateSummary();
    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = _duplicates.Where(file => file.IsSelected).ToList(); if (selected.Count == 0) return;
        if (MessageBox.Show($"Переместить {selected.Count} файлов в корзину?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var file in selected) try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { }
        foreach (var file in selected) _duplicates.Remove(file); UpdateSummary();
    }

    private void UpdateSummary() { var selected = _duplicates.Where(file => file.IsSelected).ToList(); CountText.Text = $"{_duplicates.Count} файлов"; SummaryText.Text = $"Найдено: {_duplicates.Count} файлов · можно освободить: {FormatSize(_duplicates.Sum(file => file.Size))} · выбрано: {selected.Count}"; DeleteButton.IsEnabled = selected.Count > 0; }
    private static string FormatSize(long size) => size switch { >= 1_000_000_000 => $"{size / 1_000_000_000d:0.##} ГБ", >= 1_000_000 => $"{size / 1_000_000d:0.##} МБ", >= 1_000 => $"{size / 1_000d:0.##} КБ", _ => $"{size} Б" };

    private sealed class DuplicateFile : System.ComponentModel.INotifyPropertyChanged
    {
        public string Name { get; } public string Path { get; } public long Size { get; } public string SizeText => FormatSize(Size); public string GroupText { get; } private bool _isSelected;
        public bool IsSelected { get => _isSelected; set { _isSelected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); } }
        public DuplicateFile(FileInfo file, int group) { Name = file.Name; Path = file.FullName; Size = file.Length; GroupText = $"Группа {group}"; }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    private sealed record DuplicateBatch(IReadOnlyList<FileInfo> Files, int Group);

    private sealed class CacheEntry
    {
        public string Name { get; } public string Path { get; } public long Size { get; private set; } public int FileCount { get; } public string Warning { get; } public string SizeText => FormatSize(Size); public string FileCountText => $"{FileCount} файлов"; public bool IsSelected { get; set; }
        public CacheEntry(string name, string path, long size, int fileCount, string warning) { Name = name; Path = path; Size = size; FileCount = fileCount; Warning = warning; }
        public long Clear() { long deleted = 0; try { foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories)) try { var info = new FileInfo(file); deleted += info.Length; info.Delete(); } catch { } } catch { } Size = 0; return deleted; }
    }
}
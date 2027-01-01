using Avalonia.Platform.Storage;

// Replace just the OS dialog. Validation, file reads, indexing and navigation
// still use the real game and a temporary song library.
internal sealed class PickerFixture : IStorageProvider
{
    internal string Folder, Archive, LastTitle;
    internal int FolderRequests, FileRequests;
    public bool CanPickFolder => true;
    public bool CanOpen => true;
    public bool CanSave => false;

    public Task<IReadOnlyList<IStorageFolder>> OpenFolderPickerAsync(FolderPickerOpenOptions options)
    {
        if (options.AllowMultiple) throw new InvalidOperationException("Only a single source can be active.");
        FolderRequests++;
        LastTitle = options.Title;
        return Task.FromResult<IReadOnlyList<IStorageFolder>>(Folder == null ? [] : [new DirectoryItem(Folder)]);
    }

    public Task<IReadOnlyList<IStorageFile>> OpenFilePickerAsync(FilePickerOpenOptions options)
    {
        if (!options.AllowMultiple || !options.FileTypeFilter.Single().Patterns.Contains("*.osz"))
            throw new InvalidOperationException("Expected a multi-file beatmap picker.");
        FileRequests++;
        return Task.FromResult<IReadOnlyList<IStorageFile>>(Archive == null ? [] : [new ArchiveItem(Archive)]);
    }

    public Task<IStorageFolder> TryGetFolderFromPathAsync(Uri path) =>
        Task.FromResult<IStorageFolder>(Directory.Exists(path.LocalPath) ? new DirectoryItem(path.LocalPath) : null);

    public Task<IStorageFile> TryGetFileFromPathAsync(Uri path) => throw new NotSupportedException();
    public Task<IStorageFile> SaveFilePickerAsync(FilePickerSaveOptions options) => throw new NotSupportedException();
    public Task<SaveFilePickerResult> SaveFilePickerWithResultAsync(FilePickerSaveOptions options) => throw new NotSupportedException();
    public Task<IStorageBookmarkFile> OpenFileBookmarkAsync(string id) => throw new NotSupportedException();
    public Task<IStorageBookmarkFolder> OpenFolderBookmarkAsync(string id) => throw new NotSupportedException();
    public Task<IStorageFolder> TryGetWellKnownFolderAsync(WellKnownFolder folder) => throw new NotSupportedException();

    private abstract class Item(string path) : IStorageItem
    {
        public Uri Path { get; } = new(path);
        public string Name => System.IO.Path.GetFileName(Path.LocalPath);
        public bool CanBookmark => false;
        public void Dispose() { }
        public Task<StorageItemProperties> GetBasicPropertiesAsync() => throw new NotSupportedException();
        public Task<string> SaveBookmarkAsync() => throw new NotSupportedException();
        public Task<IStorageFolder> GetParentAsync() => throw new NotSupportedException();
        public Task DeleteAsync() => throw new NotSupportedException();
        public Task<IStorageItem> MoveAsync(IStorageFolder destination) => throw new NotSupportedException();
    }

    private sealed class DirectoryItem(string path) : Item(path), IStorageFolder
    {
        public IAsyncEnumerable<IStorageItem> GetItemsAsync() => throw new NotSupportedException();
        public Task<IStorageFile> GetFileAsync(string name) => throw new NotSupportedException();
        public Task<IStorageFolder> GetFolderAsync(string name) => throw new NotSupportedException();
        public Task<IStorageFile> CreateFileAsync(string name) => throw new NotSupportedException();
        public Task<IStorageFolder> CreateFolderAsync(string name) => throw new NotSupportedException();
    }

    private sealed class ArchiveItem(string path) : Item(path), IStorageFile
    {
        public Task<Stream> OpenReadAsync() => Task.FromResult<Stream>(File.OpenRead(Path.LocalPath));
        public Task<Stream> OpenWriteAsync() => throw new NotSupportedException();
    }
}

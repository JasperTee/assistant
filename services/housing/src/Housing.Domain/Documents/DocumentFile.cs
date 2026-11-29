namespace Housing.Domain.Documents;

/// <summary>One stored file of a document (a photo, a PDF) and every place a copy of it is kept: the server, backups, the cloud (ADR-20).</summary>
public sealed class DocumentFile
{
    private readonly List<FileLocation> _locations = [];

    /// <summary>Create a file with the place it was first stored.</summary>
    /// <param name="id">The file's id.</param>
    /// <param name="fileName">The original name, such as "cccd-front.jpg".</param>
    /// <param name="contentType">The media type, such as "image/jpeg" or "application/pdf".</param>
    /// <param name="size">The size in bytes.</param>
    /// <param name="sha256">The SHA-256 hash of the file, used to check that every copy is the same.</param>
    /// <param name="location">Where it was first stored, usually the server.</param>
    public DocumentFile(Guid id, string fileName, string contentType, long size, string sha256, FileLocation location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        ArgumentNullException.ThrowIfNull(location);
        Id = id;
        FileName = fileName.Trim();
        ContentType = contentType.Trim();
        Size = size;
        Sha256 = sha256.Trim();
        _locations.Add(location);
    }

    // for EF Core, which loads the locations
    private DocumentFile(Guid id, string fileName, string contentType, long size, string sha256)
    {
        Id = id;
        FileName = fileName;
        ContentType = contentType;
        Size = size;
        Sha256 = sha256;
    }

    /// <summary>The file's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The original name.</summary>
    public string FileName { get; }

    /// <summary>The media type.</summary>
    public string ContentType { get; }

    /// <summary>The size in bytes.</summary>
    public long Size { get; }

    /// <summary>The SHA-256 hash, to check that a copy matches.</summary>
    public string Sha256 { get; }

    /// <summary>Every place a copy is kept, oldest first.</summary>
    public IReadOnlyList<FileLocation> Locations => _locations.AsReadOnly();

    /// <summary>Record another copy, such as a backup or a cloud copy; a path already recorded is ignored.</summary>
    /// <param name="location">Where the copy is.</param>
    public void AddLocation(FileLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (_locations.Exists(known => known.Path == location.Path))
        {
            return;
        }

        _locations.Add(location);
    }

    /// <summary>Forget a copy that was deleted; the file must keep at least one copy.</summary>
    /// <param name="path">The path or URL of the copy.</param>
    public void RemoveLocation(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var location = _locations.Find(known => known.Path == path)
            ?? throw new ArgumentException($"No copy is recorded at {path}.", nameof(path));
        if (_locations.Count == 1)
        {
            throw new PersonException(PersonException.LastFileLocation);
        }

        _locations.Remove(location);
    }
}

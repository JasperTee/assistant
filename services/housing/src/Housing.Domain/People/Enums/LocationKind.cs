namespace Housing.Domain.People.Enums;

/// <summary>Where a copy of a file is kept.</summary>
public enum LocationKind
{
    /// <summary>The folder on the home server the service writes to.</summary>
    Server,

    /// <summary>A backup disk or folder.</summary>
    Backup,

    /// <summary>A cloud store.</summary>
    Cloud,
}

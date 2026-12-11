namespace Housing.Domain.Rooms.Enums;

/// <summary>What is let; an area can take different charges from each kind (ADR-60).</summary>
public enum RoomKind
{
    /// <summary>A room to live in.</summary>
    Room,

    /// <summary>A shop on the street side.</summary>
    Kiosk,

    /// <summary>A whole house.</summary>
    House,

    /// <summary>A smaller house on the plot of another.</summary>
    Annex,
}

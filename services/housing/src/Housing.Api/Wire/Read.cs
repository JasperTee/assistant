using System.Globalization;
using Google.Protobuf.Collections;

namespace Housing.Api.Wire;

/// <summary>
/// Turns a call's text and messages into what the use cases take (ADR-46). A value that does not parse, or a missing message, is an
/// argument mistake (INVALID_ARGUMENT) naming the field. New documents and files get their ids here.
/// </summary>
public static class Read
{
    private const NumberStyles AmountStyle = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    /// <summary>A day written "yyyy-MM-dd".</summary>
    /// <param name="text">The text, such as "2026-12-05".</param>
    /// <param name="field">The field's name, for the error.</param>
    /// <returns>The day.</returns>
    public static DateOnly Day(this string text, string field) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day)
            ? day
            : throw new ArgumentException($"{field} must be a day like 2026-12-05, not \"{text}\".", field);

    /// <summary>An amount written as a decimal number with no thousands separator, such as "1500000" or "-3500.5".</summary>
    /// <param name="text">The text.</param>
    /// <param name="field">The field's name, for the error.</param>
    /// <returns>The amount.</returns>
    public static decimal Amount(this string text, string field) =>
        decimal.TryParse(text, AmountStyle, CultureInfo.InvariantCulture, out decimal amount)
            ? amount
            : throw new ArgumentException($"{field} must be a number like 1500000 or -3500.5, not \"{text}\".", field);

    /// <summary>An id written as a UUID.</summary>
    /// <param name="text">The text.</param>
    /// <param name="field">The field's name, for the error.</param>
    /// <returns>The id.</returns>
    public static Guid Id(this string text, string field) =>
        Guid.TryParse(text, out Guid id) ? id : throw new ArgumentException($"{field} must be an id from an earlier reply, not \"{text}\".", field);

    /// <summary>Ids written as UUIDs.</summary>
    /// <param name="texts">The texts.</param>
    /// <param name="field">The field's name, for the error.</param>
    /// <returns>The ids.</returns>
    public static IReadOnlyList<Guid> Ids(this RepeatedField<string> texts, string field) => texts.Select(text => text.Id(field)).ToList();

    /// <summary>A message the call must carry.</summary>
    /// <typeparam name="TMessage">The message's type.</typeparam>
    /// <param name="message">The message, null when the call left it out.</param>
    /// <param name="field">The field's name, for the error.</param>
    /// <returns>The message.</returns>
    public static TMessage Required<TMessage>(this TMessage? message, string field)
        where TMessage : class =>
        message ?? throw new ArgumentException($"{field} is required.", field);

    /// <summary>The domain value of a contract enum with the same member names; the unset value is a mistake.</summary>
    /// <typeparam name="TEnum">The domain enum.</typeparam>
    /// <param name="value">The contract value.</param>
    /// <param name="field">The field's name, for the error.</param>
    /// <returns>The domain value.</returns>
    public static TEnum Same<TEnum>(this Enum value, string field)
        where TEnum : struct, Enum =>
        Enum.TryParse(value?.ToString(), out TEnum result) && Enum.IsDefined(result)
            ? result
            : throw new ArgumentException($"{field} must be set.", field);

    /// <summary>A new ID card, read from a photo.</summary>
    /// <param name="card">The card.</param>
    /// <returns>The document.</returns>
    public static IdentityCard ToIdentityCard(this Contracts.IdentityCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new IdentityCard(
            Guid.CreateVersion7(),
            card.Number,
            card.LastName,
            card.FirstName,
            card.BirthDate.Day("birth_date"),
            card.Sex,
            card.Nationality,
            card.PlaceOfOrigin,
            card.PlaceOfResidence,
            card.IssuedOn.Day("issued_on"),
            card.HasExpiresOn ? card.ExpiresOn.Day("expires_on") : null);
    }

    /// <summary>A new residence registration.</summary>
    /// <param name="registration">The registration.</param>
    /// <returns>The document.</returns>
    public static ResidenceRegistration ToRegistration(this Contracts.ResidenceRegistration registration)
    {
        ArgumentNullException.ThrowIfNull(registration);
        return new ResidenceRegistration(
            Guid.CreateVersion7(),
            registration.LastName,
            registration.FirstName,
            registration.IdentityNumber,
            registration.BirthDate.Day("birth_date"),
            registration.Address,
            registration.StartOn.Day("start_on"),
            registration.ExpiresOn.Day("expires_on"),
            registration.RegisteredBy,
            registration.ConfirmedOn.Day("confirmed_on"));
    }

    /// <summary>A new contact detail.</summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The document.</returns>
    public static ContactDetail ToContact(this Contracts.ContactDetail contact)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return new ContactDetail(Guid.CreateVersion7(), contact.Kind.Same<ContactKind>("kind"), contact.Value);
    }

    /// <summary>A new lease, copied from the paper.</summary>
    /// <param name="lease">The lease.</param>
    /// <returns>The document.</returns>
    public static Lease ToLease(this Contracts.NewLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        return new Lease(
            Guid.CreateVersion7(),
            lease.Number,
            lease.SignedOn.Day("signed_on"),
            lease.Owner.Required("owner").ToParty(),
            lease.Tenant.Required("tenant").ToParty(),
            lease.StartOn.Day("start_on"),
            lease.ContractEndOn.Day("contract_end_on"),
            lease.MonthlyRent.Amount("monthly_rent"),
            lease.Deposit.Amount("deposit"),
            lease.HasPaymentDay ? lease.PaymentDay : null,
            lease.HasMaxOccupants ? lease.MaxOccupants : null,
            lease.HasTerms ? lease.Terms : null);
    }

    /// <summary>A new file of a document, with its first copy.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The file.</returns>
    public static DocumentFile ToFile(this Contracts.NewFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return new DocumentFile(Guid.CreateVersion7(), file.ContentType, file.Size, file.Sha256, file.Location.Required("location").ToLocation());
    }

    /// <summary>Where a copy of a file is.</summary>
    /// <param name="location">The location.</param>
    /// <returns>The location.</returns>
    public static FileLocation ToLocation(this Contracts.FileLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return new FileLocation(location.Kind.Same<LocationKind>("kind"), location.Path, location.SavedAt.Required("saved_at").ToDateTimeOffset());
    }

    /// <summary>The lines given for a room.</summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<BillLine> ToLines(this RepeatedField<Contracts.BillLine> lines) =>
        lines.Select(line => new BillLine(line.ChargeType, line.HasValue ? line.Value.Amount("value") : null, line.HasNote ? line.Note : null)).ToList();

    /// <summary>The lines given for an area's rooms, by room code in the area; a room given twice is a mistake.</summary>
    /// <param name="rooms">The rooms.</param>
    /// <returns>The lines by room code.</returns>
    public static IReadOnlyDictionary<string, IReadOnlyList<BillLine>> ToLines(this RepeatedField<Contracts.RoomLines> rooms) =>
        rooms.ToDictionary(room => room.Room, room => room.Lines.ToLines());

    /// <summary>New tenants who arrive with a lease.</summary>
    /// <param name="newcomers">The newcomers.</param>
    /// <returns>The newcomers.</returns>
    public static IReadOnlyList<Newcomer> ToNewcomers(this RepeatedField<Contracts.Newcomer> newcomers) =>
        newcomers.Select(newcomer => new Newcomer(newcomer.LastName, newcomer.FirstName, newcomer.Phone, newcomer.IdentityCard?.ToIdentityCard())).ToList();

    private static LeaseParty ToParty(this Contracts.LeaseParty party) =>
        new LeaseParty(
            party.LastName, party.FirstName, party.IdentityNumber, party.Phone, party.Address, party.HasBirthDate ? party.BirthDate.Day("birth_date") : null);
}

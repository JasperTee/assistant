using System.Globalization;
using Timestamp = Google.Protobuf.WellKnownTypes.Timestamp;

namespace Housing.Api.Wire;

/// <summary>
/// Turns what the use cases return into the contracts' messages (ADR-46): amounts and days as text, areas, rooms and charge types by
/// their codes, everything else the app passes back by its id. Only what the call loaded is written.
/// </summary>
public static class Write
{
    /// <summary>An amount as text with no trailing zeros, such as "280000" or "-3500.5".</summary>
    /// <param name="amount">The amount.</param>
    /// <returns>The text.</returns>
    public static string Text(this decimal amount) => amount.ToString("0.############################", CultureInfo.InvariantCulture);

    /// <summary>A day as "yyyy-MM-dd".</summary>
    /// <param name="day">The day.</param>
    /// <returns>The text.</returns>
    public static string Text(this DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The contract value of a domain enum with the same member names.</summary>
    /// <typeparam name="TEnum">The contract enum.</typeparam>
    /// <param name="value">The domain value.</param>
    /// <returns>The contract value.</returns>
    public static TEnum Same<TEnum>(this Enum value)
        where TEnum : struct, Enum => Enum.Parse<TEnum>(value?.ToString() ?? string.Empty);

    /// <summary>A room's full code, such as "AT1_P1".</summary>
    /// <param name="room">The room, with its area.</param>
    /// <returns>The code.</returns>
    public static string FullCode(this Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        return $"{room.Area.Code}{Codes.Separator}{room.Code}";
    }

    public static Contracts.Area ToMessage(this Area area)
    {
        ArgumentNullException.ThrowIfNull(area);
        Contracts.Area message = new Contracts.Area
        {
            Code = area.Code,
            Name = area.Name,
            Address = area.Address,
            CollectionDay = area.CollectionDay,
            DueDays = area.DueDays,
        };
        message.ChargeTypes.Add(area.ChargeTypes.OrderBy(type => type.Code, StringComparer.Ordinal).Select(type => type.ToMessage()));
        if (area.RemovedOn is { } removedOn)
        {
            message.RemovedOn = removedOn.Text();
        }

        return message;
    }

    public static Contracts.ChargeType ToMessage(this ChargeType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        Contracts.ChargeType message = new Contracts.ChargeType { Code = type.Code, Name = type.Name, Method = type.Method.Same<Contracts.ChargeMethod>() };
        if (type.UnitPrice is { } price)
        {
            message.UnitPrice = price.Text();
        }

        if (type.Unit is not null)
        {
            message.Unit = type.Unit;
        }

        message.RoomKinds.Add(type.RoomKinds.Select(kind => kind.Same<Contracts.RoomKind>()));
        return message;
    }

    public static Contracts.Room ToMessage(this Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        Contracts.Room message = new Contracts.Room { Code = room.FullCode(), Name = room.Name, Kind = room.Kind.Same<Contracts.RoomKind>(), Owed = room.Owed.Text() };
        message.Residents.Add(room.Residents.Select(tenant => tenant.ToMessage()));
        message.Meters.Add(room.Meters.Select(meter =>
            meter.ToMessage(TypeCode(room, meter.ChargeTypeId), room.Area.Rooms.SingleOrDefault(other => other.Id == meter.BehindRoomId)?.FullCode())));
        foreach ((Guid typeId, decimal price) in room.Prices)
        {
            message.Prices[TypeCode(room, typeId)] = price.Text();
        }

        message.Tab.Add(room.Tab.Select(item => item.ToMessage()));
        message.Invoices.Add(room.Invoices.Where(invoice => invoice.Status != InvoiceStatus.Voided).OrderBy(invoice => invoice.Year).ThenBy(invoice => invoice.Month).Select(invoice => invoice.ToMessage()));
        if (room.RemovedOn is { } removedOn)
        {
            message.RemovedOn = removedOn.Text();
        }

        return message;
    }

    public static Contracts.Meter ToMessage(this Meter meter, string typeCode, string? behind = null)
    {
        ArgumentNullException.ThrowIfNull(meter);
        Contracts.Meter message = new Contracts.Meter { ChargeType = typeCode, InstalledOn = meter.InstalledOn.Text() };
        if (meter.RetiredOn is { } retiredOn)
        {
            message.RetiredOn = retiredOn.Text();
        }

        if (behind is not null)
        {
            message.Behind = behind;
        }

        message.Readings.Add(meter.Readings.Select(reading => reading.ToMessage()));
        return message;
    }

    public static Contracts.MeterReading ToMessage(this MeterReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return new Contracts.MeterReading { ReadOn = reading.ReadOn.Text(), Value = reading.Value };
    }

    public static Contracts.Charge ToMessage(this Charge item)
    {
        ArgumentNullException.ThrowIfNull(item);
        Contracts.Charge message = new Contracts.Charge
        {
            Id = item.Id.ToString(),
            Name = item.Name,
            Amount = item.Amount.Text(),
            Status = item.Status.Same<Contracts.ChargeStatus>(),
        };
        if (item.Note is not null)
        {
            message.Note = item.Note;
        }

        if (item.StartOn is { } startOn)
        {
            message.StartOn = startOn.Text();
        }

        if (item.EndOn is { } endOn)
        {
            message.EndOn = endOn.Text();
        }

        if (item.AddedOn is { } addedOn)
        {
            message.AddedOn = addedOn.Text();
        }

        if (item.Quantity is { } quantity)
        {
            message.Quantity = quantity.Text();
        }

        if (item.Unit is not null)
        {
            message.Unit = item.Unit;
        }

        if (item.UnitPrice is { } unitPrice)
        {
            message.UnitPrice = unitPrice.Text();
        }

        if (item.CancelReason is not null)
        {
            message.CancelReason = item.CancelReason;
        }

        message.MeterSegments.Add((item.MeterSegments ?? []).Select(segment => new Contracts.MeterSegment
        {
            From = segment.From.ToMessage(),
            To = segment.To.ToMessage(),
            Deducted = segment.Deducted,
        }));
        return message;
    }

    public static Contracts.Payment ToMessage(this Payment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return new Contracts.Payment { Id = payment.Id.ToString(), Amount = payment.Amount.Text(), PaidOn = payment.PaidOn.Text() };
    }

    public static Contracts.Invoice ToMessage(this Invoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        Contracts.Invoice message = new Contracts.Invoice
        {
            Year = invoice.Year,
            Month = invoice.Month,
            Status = invoice.Status.Same<Contracts.InvoiceStatus>(),
            Total = invoice.Total.Text(),
            Paid = invoice.Paid.Text(),
            Balance = invoice.Balance.Text(),
        };
        if (invoice.Number is not null)
        {
            message.Number = invoice.Number;
        }

        if (invoice.IssuedOn is { } issuedOn)
        {
            message.IssuedOn = issuedOn.Text();
        }

        if (invoice.DueOn is { } dueOn)
        {
            message.DueOn = dueOn.Text();
        }

        if (invoice.Note is not null)
        {
            message.Note = invoice.Note;
        }

        if (invoice.ImageFileName is not null && invoice.ImagePath is not null)
        {
            message.ImageFileName = invoice.ImageFileName;
            message.ImagePath = invoice.ImagePath;
        }

        if (invoice.VoidReason is not null)
        {
            message.VoidReason = invoice.VoidReason;
        }

        if (invoice.MovedInOn is { } movedInOn)
        {
            message.MovedInOn = movedInOn.Text();
        }

        message.Items.Add(invoice.Items.Select(item => item.ToMessage()));
        message.Payments.Add(invoice.Payments.Select(payment => payment.ToMessage()));
        return message;
    }

    public static Contracts.RoomInvoice ToMessage(this RoomInvoice line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new Contracts.RoomInvoice { Room = line.RoomCode, Invoice = line.Invoice.ToMessage() };
    }

    public static Contracts.Person ToMessage(this Person person)
    {
        ArgumentNullException.ThrowIfNull(person);
        Contracts.Person message = new Contracts.Person { Id = person.Id.ToString(), LastName = person.LastName, FirstName = person.FirstName };
        message.Documents.Add(person.Documents.Select(document => document.ToMessage()));
        return message;
    }

    public static Contracts.Document ToMessage(this Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Contracts.Document message = new Contracts.Document { Id = document.Id.ToString() };
        message.Files.Add(document.Files.Select(file => file.ToMessage()));
        switch (document)
        {
            case IdentityCard card:
                message.IdentityCard = card.ToPaper();
                break;
            case ResidenceRegistration registration:
                message.ResidenceRegistration = registration.ToPaper();
                break;
            case ContactDetail contact:
                message.ContactDetail = new Contracts.ContactDetail { Kind = contact.Kind.Same<Contracts.ContactKind>(), Value = contact.Value };
                break;
            case Lease lease:
                message.Lease = lease.ToPaper();
                break;
            default:
                throw new ArgumentException($"No message for a {document.GetType().Name}.", nameof(document));
        }

        return message;
    }

    public static Contracts.DocumentFile ToMessage(this DocumentFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        Contracts.DocumentFile message = new Contracts.DocumentFile
        {
            Id = file.Id.ToString(),
            ContentType = file.ContentType,
            Size = file.Size,
            Sha256 = file.Sha256,
        };
        message.Locations.Add(file.Locations.Select(location => new Contracts.FileLocation
        {
            Kind = location.Kind.Same<Contracts.LocationKind>(),
            Path = location.Path,
            SavedAt = Timestamp.FromDateTimeOffset(location.SavedAt),
        }));
        return message;
    }

    public static Contracts.AreaBill ToMessage(this AreaBill bill)
    {
        ArgumentNullException.ThrowIfNull(bill);
        Contracts.AreaBill message = new Contracts.AreaBill();
        message.Drafts.Add(bill.Drafts.Select(pair => new RoomInvoice(pair.Key, pair.Value).ToMessage()));
        message.AlreadyIssued.Add(bill.AlreadyIssued.Select(pair => new RoomInvoice(pair.Key, pair.Value).ToMessage()));
        message.NoData.Add(bill.NoData);
        return message;
    }

    public static Contracts.TakenIn ToMessage(this TakenIn takenIn)
    {
        ArgumentNullException.ThrowIfNull(takenIn);
        Contracts.TakenIn message = new Contracts.TakenIn { Lease = takenIn.Lease.ToMessage(), Draft = takenIn.Draft.ToMessage() };
        message.Tenants.Add(takenIn.Tenants.Select(tenant => tenant.ToMessage()));
        return message;
    }

    public static Contracts.PurgeResult ToMessage(this Purge purge)
    {
        ArgumentNullException.ThrowIfNull(purge);
        Contracts.PurgeResult message = new Contracts.PurgeResult
        {
            Invoices = purge.Invoices,
            Rooms = purge.Rooms,
            Areas = purge.Areas,
            Tenants = purge.Tenants,
            Leases = purge.Leases,
        };
        message.Files.Add(purge.Files);
        message.InvoiceImages.Add(purge.InvoiceImages);
        return message;
    }

    public static Contracts.AreaOverview ToMessage(this AreaOverview overview)
    {
        ArgumentNullException.ThrowIfNull(overview);
        Contracts.AreaOverview message = new Contracts.AreaOverview { Area = overview.Area.ToMessage() };
        message.Rooms.Add(overview.Rooms.Select(room => room.ToMessage()));
        message.LetRooms.Add(overview.Rooms.Where(room => overview.LetRoomIds.Contains(room.Id)).Select(room => room.FullCode()));
        return message;
    }

    public static Contracts.RoomOverview ToMessage(this RoomOverview overview)
    {
        ArgumentNullException.ThrowIfNull(overview);
        return new Contracts.RoomOverview { Room = overview.Room.ToMessage(), Lease = overview.Lease?.ToMessage() };
    }

    public static Contracts.ExpiringPaper ToMessage(this ExpiringPaper paper)
    {
        ArgumentNullException.ThrowIfNull(paper);
        Contracts.ExpiringPaper message = new Contracts.ExpiringPaper { Paper = paper.Paper.ToMessage(), ExpiresOn = paper.ExpiresOn.Text() };
        message.Holders.Add(paper.Holders.Select(holder => holder.ToMessage()));
        if (paper.RoomCode is not null)
        {
            message.Room = paper.RoomCode;
        }

        return message;
    }

    public static Contracts.TenantLine ToMessage(this TenantLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        Contracts.TenantLine message = new Contracts.TenantLine { Tenant = line.Tenant.ToMessage() };
        if (line.RoomCode is not null)
        {
            message.Room = line.RoomCode;
        }

        return message;
    }

    public static Contracts.Everything ToMessage(this Everything everything)
    {
        ArgumentNullException.ThrowIfNull(everything);
        Contracts.Everything message = new Contracts.Everything { Owner = everything.Owner.ToMessage() };
        message.Areas.Add(everything.Areas.Select(area => area.ToMessage()));
        message.Rooms.Add(everything.Rooms.Select(room => room.ToWholeMessage()));
        message.Tenants.Add(everything.Tenants.Select(line => line.ToMessage()));
        Dictionary<Guid, string> names = NamesOf(everything);
        foreach (Lease lease in everything.Owner.Documents.OfType<Lease>())
        {
            if (lease.RoomId is { } roomId)
            {
                message.LeaseRooms[lease.Id.ToString()] = names[roomId];
            }
        }

        message.History.Add(everything.History.Select(entry => new Contracts.HistoryLine
        {
            At = Timestamp.FromDateTimeOffset(entry.At),
            Command = entry.Command,
            Target = names.GetValueOrDefault(entry.TargetId) ?? entry.TargetId.ToString(),
        }));
        return message;
    }

    // a room with its voided invoices and cancelled charges too, and without its residents, who are in the list of tenants
    private static Contracts.Room ToWholeMessage(this Room room)
    {
        Contracts.Room message = room.ToMessage();
        message.Residents.Clear();
        message.Invoices.Add(room.Invoices.Where(invoice => invoice.Status == InvoiceStatus.Voided).OrderBy(invoice => invoice.Number, StringComparer.Ordinal).Select(invoice => invoice.ToMessage()));
        message.Cancelled.Add(room.Cancelled.Select(item => item.ToMessage()));
        return message;
    }

    // what the app calls the things whose ids stay inside the service (ADR-41)
    private static Dictionary<Guid, string> NamesOf(Everything everything)
    {
        Dictionary<Guid, string> names = new Dictionary<Guid, string>();
        foreach (Area area in everything.Areas)
        {
            names[area.Id] = area.Code;
            foreach (ChargeType type in area.ChargeTypes)
            {
                names[type.Id] = $"{area.Code} {type.Code}";
            }
        }

        foreach (Room room in everything.Rooms)
        {
            names[room.Id] = room.FullCode();
            foreach (Meter meter in room.Meters)
            {
                names[meter.Id] = $"{room.FullCode()} {TypeCode(room, meter.ChargeTypeId)}";
            }

            foreach (Invoice invoice in room.Invoices)
            {
                names[invoice.Id] = invoice.Number ?? room.FullCode();
            }
        }

        return names;
    }

    private static Contracts.IdentityCard ToPaper(this IdentityCard card)
    {
        Contracts.IdentityCard message = new Contracts.IdentityCard
        {
            Number = card.Number,
            LastName = card.LastName,
            FirstName = card.FirstName,
            BirthDate = card.BirthDate.Text(),
            Sex = card.Sex,
            Nationality = card.Nationality,
            PlaceOfOrigin = card.PlaceOfOrigin,
            PlaceOfResidence = card.PlaceOfResidence,
            IssuedOn = card.IssuedOn.Text(),
        };
        if (card.ExpiresOn is { } expiresOn)
        {
            message.ExpiresOn = expiresOn.Text();
        }

        return message;
    }

    private static Contracts.ResidenceRegistration ToPaper(this ResidenceRegistration registration) =>
        new Contracts.ResidenceRegistration
        {
            LastName = registration.LastName,
            FirstName = registration.FirstName,
            IdentityNumber = registration.IdentityNumber,
            BirthDate = registration.BirthDate.Text(),
            Address = registration.Address,
            StartOn = registration.StartOn.Text(),
            ExpiresOn = registration.ExpiresOn.Text(),
            RegisteredBy = registration.RegisteredBy,
            ConfirmedOn = registration.ConfirmedOn.Text(),
        };

    private static Contracts.Lease ToPaper(this Lease lease)
    {
        Contracts.Lease message = new Contracts.Lease
        {
            Number = lease.Number,
            SignedOn = lease.SignedOn.Text(),
            Owner = lease.Owner.ToMessage(),
            Tenant = lease.Tenant.ToMessage(),
            StartOn = lease.StartOn.Text(),
            ContractEndOn = lease.ContractEndOn.Text(),
            MonthlyRent = lease.MonthlyRent.Text(),
            Deposit = lease.Deposit.Text(),
        };
        if (lease.PaymentDay is { } paymentDay)
        {
            message.PaymentDay = paymentDay;
        }

        if (lease.MaxOccupants is { } maxOccupants)
        {
            message.MaxOccupants = maxOccupants;
        }

        if (lease.Terms is not null)
        {
            message.Terms = lease.Terms;
        }

        if (lease.EndedOn is { } endedOn)
        {
            message.EndedOn = endedOn.Text();
        }

        if (lease.EndReason is not null)
        {
            message.EndReason = lease.EndReason;
        }

        return message;
    }

    private static Contracts.LeaseParty ToMessage(this LeaseParty party)
    {
        Contracts.LeaseParty message = new Contracts.LeaseParty
        {
            LastName = party.LastName,
            FirstName = party.FirstName,
            IdentityNumber = party.IdentityNumber,
            Phone = party.Phone,
            Address = party.Address,
        };
        if (party.BirthDate is { } birthDate)
        {
            message.BirthDate = birthDate.Text();
        }

        return message;
    }

    private static string TypeCode(Room room, Guid typeId) => room.Area.ChargeTypes.Single(type => type.Id == typeId).Code;
}

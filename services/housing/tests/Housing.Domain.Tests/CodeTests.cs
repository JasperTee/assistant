namespace Housing.Domain.Tests;

// fake places only
public class CodeTests
{
    [Theory]
    [InlineData("at1", "AT1")]
    [InlineData(" P1 ", "P1")]
    [InlineData("ELEC2026AB", "ELEC2026AB")]
    public void Check_LettersAndDigits_GivenInCapitals(string typed, string stored)
    {
        Assert.Equal(stored, Codes.Check(typed));
    }

    [Theory]
    [InlineData("")]
    [InlineData("P_1")]
    [InlineData("P-1")]
    [InlineData("P 1")]
    [InlineData("ELECTRICITY")]
    [InlineData("CAF\u00c91")]
    public void Check_NotACode_Throws(string typed)
    {
        Expect.Rule<RoomException>(RoomException.InvalidCode, () => Codes.Check(typed));
    }

    [Fact]
    public void Split_RoomCode_GivesTheAreaAndTheRoom()
    {
        Assert.Equal(("AT1", "P1"), Codes.Split("at1_p1"));
        Expect.Rule<RoomException>(RoomException.InvalidCode, () => Codes.Split("AT1P1"));
        Expect.Rule<RoomException>(RoomException.InvalidCode, () => Codes.Split("AT1_P1_X"));
    }

    [Fact]
    public void ChangeCodeAndRename_AreaRoomAndType_Changed()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("p1", "Room 1");
        ChargeType electricity = area.AddChargeType("elec", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");

        area.ChangeCode("at01");
        area.Rename("Riverside 1");
        room.ChangeCode("p01");
        room.Rename("Room 1, ground floor");
        area.ChangeTypeCode(electricity.Id, "power");
        electricity.Rename("Power");

        Assert.Equal(("AT01", "Riverside 1"), (area.Code, area.Name));
        Assert.Equal(("P01", "Room 1, ground floor"), (room.Code, room.Name));
        Assert.Equal(("POWER", "Power"), (electricity.Code, electricity.Name));
    }

    [Fact]
    public void ChangeTypeCode_TakenInTheArea_Throws()
    {
        Area area = Fake.Area();
        ChargeType internet = area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.DuplicateChargeType, () => area.ChangeTypeCode(internet.Id, "late"));
        Assert.Equal("NET", internet.Code);
    }

    [Fact]
    public void Rename_TwoRoomsWithTheSameName_Allowed()
    {
        Area area = Fake.Area();
        Room first = area.AddRoom("P1", "Ground floor");
        Room second = area.AddRoom("P2", "Ground floor");

        Assert.Equal(first.Name, second.Name);
    }
}

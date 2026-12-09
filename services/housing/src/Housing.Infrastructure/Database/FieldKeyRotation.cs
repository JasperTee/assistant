using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql;

namespace Housing.Infrastructure.Database;

/// <summary>
/// Changes the field key (ADR-51): every encrypted value is read with the old key and written again with the new one, in one
/// transaction, so it either all changes or nothing does. Run with the service stopped (docs/operations.md). The columns come from
/// the model: every text or date stored as bytes through <see cref="FieldCipher"/>.
/// </summary>
public static class FieldKeyRotation
{
    /// <summary>Re-encrypt every encrypted value with the new key.</summary>
    /// <param name="db">A context on the database.</param>
    /// <param name="oldCipher">The key every value is encrypted with now.</param>
    /// <param name="newCipher">The key to encrypt them with.</param>
    /// <param name="cancellationToken">Stops the change; nothing is saved.</param>
    /// <returns>How many values were encrypted again.</returns>
    /// <exception cref="System.Security.Cryptography.AuthenticationTagMismatchException">
    /// A value does not open with the old key (a wrong key, or the key was already changed); nothing was saved.
    /// </exception>
    public static async Task<int> RotateAsync(HousingDbContext db, FieldCipher oldCipher, FieldCipher newCipher, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(oldCipher);
        ArgumentNullException.ThrowIfNull(newCipher);
        NpgsqlConnection connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        int count = 0;
        foreach ((string table, string id, string column) in EncryptedColumns(db.Model))
        {
            List<(Guid Id, byte[] Value)> rows = [];
            await using (NpgsqlCommand select = new NpgsqlCommand($"SELECT \"{id}\", \"{column}\" FROM \"{table}\" WHERE \"{column}\" IS NOT NULL", connection, transaction))
            await using (NpgsqlDataReader reader = await select.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    rows.Add((reader.GetGuid(0), (byte[])reader.GetValue(1)));
                }
            }

            foreach ((Guid rowId, byte[] value) in rows)
            {
                await using NpgsqlCommand update = new NpgsqlCommand($"UPDATE \"{table}\" SET \"{column}\" = $1 WHERE \"{id}\" = $2", connection, transaction);
                update.Parameters.Add(new NpgsqlParameter { Value = newCipher.Encrypt(oldCipher.Decrypt(value)) });
                update.Parameters.Add(new NpgsqlParameter { Value = rowId });
                await update.ExecuteNonQueryAsync(cancellationToken);
                count++;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    // every table and column holding a value encrypted by FieldCipher, with the table's key column
    private static IEnumerable<(string Table, string Id, string Column)> EncryptedColumns(IModel model) =>
        model.GetEntityTypes()
            .Select(entity => (Entity: entity, Table: StoreObjectIdentifier.Create(entity, StoreObjectType.Table)))
            .Where(item => item.Table is not null)
            .SelectMany(item => PropertiesOf(item.Entity, declaredOnly: true)
                .Where(IsEncrypted)
                .Select(property => (
                    Table: item.Table!.Value.Name,
                    Id: item.Entity.FindPrimaryKey()!.Properties[0].GetColumnName(item.Table.Value)!,
                    Column: property.GetColumnName(item.Table.Value)!)))
            .Distinct();

    // a type's own properties and those of its complex properties, such as a lease's parties
    private static IEnumerable<IProperty> PropertiesOf(ITypeBase type, bool declaredOnly)
    {
        IEnumerable<IProperty> own = declaredOnly ? type.GetDeclaredProperties() : type.GetProperties();
        IEnumerable<IComplexProperty> complex = declaredOnly ? type.GetDeclaredComplexProperties() : type.GetComplexProperties();
        return own.Concat(complex.SelectMany(property => PropertiesOf(property.ComplexType, declaredOnly: false)));
    }

    private static bool IsEncrypted(IProperty property) =>
        property.GetValueConverter() is ValueConverter converter
        && converter.ProviderClrType == typeof(byte[])
        && (converter.ModelClrType == typeof(string) || converter.ModelClrType == typeof(DateOnly));
}

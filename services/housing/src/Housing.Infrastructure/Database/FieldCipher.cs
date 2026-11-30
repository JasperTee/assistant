using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Housing.Infrastructure.Database;

/// <summary>
/// Encrypts personal fields before they reach the database (AES-256-GCM, a new random nonce for every value), so a stolen
/// database or backup shows no names, phone numbers or document fields (ADR-20). Stored as nonce (12 bytes) + cipher text + tag (16 bytes).
/// The key comes from secrets, never from the repository; EF Core builds the model once per process, so a process uses one key.
/// </summary>
public sealed class FieldCipher
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    /// <summary>Create a cipher with a 256-bit key.</summary>
    /// <param name="key">32 random bytes.</param>
    public FieldCipher(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != 32)
        {
            throw new ArgumentException("The field key must be 32 bytes (AES-256).", nameof(key));
        }

        _key = key.ToArray();
        Text = new ValueConverter<string, byte[]>(text => Encrypt(text), data => Decrypt(data));
        Date = new ValueConverter<DateOnly, byte[]>(
            date => Encrypt(date.ToString("O", CultureInfo.InvariantCulture)),
            data => DateOnly.ParseExact(Decrypt(data), "O", CultureInfo.InvariantCulture));
    }

    /// <summary>Stores a text field encrypted.</summary>
    public ValueConverter<string, byte[]> Text { get; }

    /// <summary>Stores a date field encrypted.</summary>
    public ValueConverter<DateOnly, byte[]> Date { get; }

    /// <summary>Encrypt a text.</summary>
    /// <param name="text">The plain text.</param>
    /// <returns>Nonce, cipher text and tag.</returns>
    public byte[] Encrypt(string text)
    {
        byte[] plain = Encoding.UTF8.GetBytes(text);
        byte[] stored = new byte[NonceSize + plain.Length + TagSize];
        Span<byte> nonce = stored.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using AesGcm aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, stored.AsSpan(NonceSize, plain.Length), stored.AsSpan(NonceSize + plain.Length));
        return stored;
    }

    /// <summary>Decrypt what <see cref="Encrypt"/> made; fails if the data was changed or the key is wrong.</summary>
    /// <param name="stored">Nonce, cipher text and tag.</param>
    /// <returns>The plain text.</returns>
    public string Decrypt(byte[] stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        byte[] plain = new byte[stored.Length - NonceSize - TagSize];
        using AesGcm aes = new AesGcm(_key, TagSize);
        aes.Decrypt(stored.AsSpan(0, NonceSize), stored.AsSpan(NonceSize, plain.Length), stored.AsSpan(NonceSize + plain.Length), plain);
        return Encoding.UTF8.GetString(plain);
    }
}

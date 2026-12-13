using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Rekit.Core.Secure;

/// <summary>The password was wrong (or the first block of the file is damaged; the two look the same).</summary>
public sealed class WrongPasswordException() : CryptographicException("Wrong password, or the backup file is damaged.");

/// <summary>
/// Rekit's password-encrypted file format (.rekitsec), streamed so a multi-gigabyte browser profile never sits
/// unencrypted on disk or whole in memory.
///
/// Key: PBKDF2-HMAC-SHA256 over the UTF-8 password with a random 16-byte salt (600,000 rounds by default) gives a
/// 256-bit AES key. Data: AES-256-GCM in 1 MiB chunks. Chunk i uses nonce = random 8-byte prefix || i (big-endian
/// uint32), and authenticates the whole header, i and a "last chunk" flag, so chunks can't be reordered, dropped,
/// cut off or moved between files. The password is never written anywhere.
///
/// Layout: "REKITSEC" | version 1 | rounds (int32 LE) | chunk size (int32 LE) | salt (16) | nonce prefix (8)
/// then per chunk: plaintext length (int32 LE) | ciphertext | 16-byte tag. The last chunk is always present
/// (possibly empty).
/// </summary>
public static class SecretFormat
{
    public static ReadOnlySpan<byte> Magic => "REKITSEC"u8;
    public const byte Version = 1;
    public const int DefaultRounds = 600_000;
    public const int MinRounds = 100_000;
    public const int MaxRounds = 10_000_000;
    public const int DefaultChunk = 1 << 20;
    public const int MaxChunk = 16 << 20;
    public const int SaltLength = 16;
    public const int PrefixLength = 8;
    public const int TagLength = 16;
    public const int HeaderLength = 8 + 1 + 4 + 4 + SaltLength + PrefixLength;
    public const string Extension = ".rekitsec";

    public static byte[] DeriveKey(string password, byte[] salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, rounds, HashAlgorithmName.SHA256, 32);

    internal static byte[] Nonce(byte[] prefix, uint index)
    {
        var n = new byte[12];
        prefix.CopyTo(n, 0);
        BinaryPrimitives.WriteUInt32BigEndian(n.AsSpan(8), index);
        return n;
    }

    internal static byte[] Aad(byte[] header, uint index, bool last)
    {
        var a = new byte[header.Length + 5];
        header.CopyTo(a, 0);
        BinaryPrimitives.WriteUInt32BigEndian(a.AsSpan(header.Length), index);
        a[^1] = last ? (byte)1 : (byte)0;
        return a;
    }

    /// <summary>True when the stream starts with the .rekitsec header (doesn't check the password).</summary>
    public static bool LooksEncrypted(Stream s)
    {
        Span<byte> m = stackalloc byte[8];
        var n = s.ReadAtLeast(m, 8, throwOnEndOfStream: false);
        return n == 8 && m.SequenceEqual(Magic);
    }

    internal static void ReadExactly(Stream s, Span<byte> buf, string what)
    {
        if (s.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false) != buf.Length)
            throw new InvalidDataException($"The backup file is cut short ({what}).");
    }
}

/// <summary>Write-only stream that encrypts into <see cref="SecretFormat"/>. Dispose (or <see cref="Complete"/>) writes the last chunk.</summary>
public sealed class EncryptingStream : Stream
{
    private readonly Stream _inner;
    private readonly bool _leaveOpen;
    private readonly AesGcm _aes;
    private readonly byte[] _header;
    private readonly byte[] _prefix;
    private readonly byte[] _buf;
    private int _fill;
    private uint _index;
    private bool _completed;

    public EncryptingStream(Stream inner, string password, int rounds = SecretFormat.DefaultRounds, int chunkSize = SecretFormat.DefaultChunk, bool leaveOpen = false)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("A password is needed.", nameof(password));
        if (rounds < 1) throw new ArgumentOutOfRangeException(nameof(rounds));
        if (chunkSize is < 16 or > SecretFormat.MaxChunk) throw new ArgumentOutOfRangeException(nameof(chunkSize));
        _inner = inner;
        _leaveOpen = leaveOpen;
        var salt = RandomNumberGenerator.GetBytes(SecretFormat.SaltLength);
        _prefix = RandomNumberGenerator.GetBytes(SecretFormat.PrefixLength);
        _header = new byte[SecretFormat.HeaderLength];
        SecretFormat.Magic.CopyTo(_header);
        _header[8] = SecretFormat.Version;
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(9), rounds);
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(13), chunkSize);
        salt.CopyTo(_header, 17);
        _prefix.CopyTo(_header, 17 + SecretFormat.SaltLength);
        var key = SecretFormat.DeriveKey(password, salt, rounds);
        _aes = new AesGcm(key, SecretFormat.TagLength);
        CryptographicOperations.ZeroMemory(key);
        _buf = new byte[chunkSize];
        _inner.Write(_header);
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => !_completed;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => _inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> data)
    {
        if (_completed) throw new ObjectDisposedException(nameof(EncryptingStream));
        while (data.Length > 0)
        {
            // A full buffer is only sealed as "not last" once more data arrives, so the last chunk is never empty by accident.
            if (_fill == _buf.Length) EmitChunk(last: false);
            var n = Math.Min(data.Length, _buf.Length - _fill);
            data[..n].CopyTo(_buf.AsSpan(_fill));
            _fill += n;
            data = data[n..];
        }
    }

    private void EmitChunk(bool last)
    {
        var plain = _buf.AsSpan(0, _fill);
        var cipher = new byte[_fill];
        var tag = new byte[SecretFormat.TagLength];
        _aes.Encrypt(SecretFormat.Nonce(_prefix, _index), plain, cipher, tag, SecretFormat.Aad(_header, _index, last));
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(len, _fill);
        _inner.Write(len);
        _inner.Write(cipher);
        _inner.Write(tag);
        CryptographicOperations.ZeroMemory(plain);
        _fill = 0;
        _index = checked(_index + 1);
    }

    /// <summary>Writes the last chunk. Without it the file reads as cut short, so a crash mid-write is never mistaken for a whole backup.</summary>
    public void Complete()
    {
        if (_completed) return;
        EmitChunk(last: true);
        _completed = true;
        _inner.Flush();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { Complete(); }
            finally
            {
                _aes.Dispose();
                if (!_leaveOpen) _inner.Dispose();
            }
        }
        base.Dispose(disposing);
    }
}

/// <summary>Read-only stream that checks and decrypts a <see cref="SecretFormat"/> file chunk by chunk.</summary>
public sealed class DecryptingStream : Stream
{
    private readonly Stream _inner;
    private readonly bool _leaveOpen;
    private readonly AesGcm _aes;
    private readonly byte[] _header = new byte[SecretFormat.HeaderLength];
    private readonly byte[] _prefix;
    private readonly int _chunk;
    private byte[] _plain = [];
    private int _pos;
    private uint _index;
    private bool _sawLast;

    /// <summary>Reads the header and derives the key. Throws <see cref="WrongPasswordException"/> on the first read if the password is wrong.</summary>
    public DecryptingStream(Stream inner, string password, bool leaveOpen = false)
    {
        _inner = inner;
        _leaveOpen = leaveOpen;
        SecretFormat.ReadExactly(inner, _header, "header");
        if (!_header.AsSpan(0, 8).SequenceEqual(SecretFormat.Magic))
            throw new InvalidDataException("This isn't a Rekit encrypted backup.");
        if (_header[8] != SecretFormat.Version)
            throw new InvalidDataException($"This backup uses format version {_header[8]}, which this Rekit can't read.");
        var rounds = BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(9));
        _chunk = BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(13));
        if (rounds is < 1 or > SecretFormat.MaxRounds || _chunk is < 16 or > SecretFormat.MaxChunk)
            throw new InvalidDataException("The backup's header is damaged.");
        var salt = _header.AsSpan(17, SecretFormat.SaltLength).ToArray();
        _prefix = _header.AsSpan(17 + SecretFormat.SaltLength, SecretFormat.PrefixLength).ToArray();
        var key = SecretFormat.DeriveKey(password, salt, rounds);
        _aes = new AesGcm(key, SecretFormat.TagLength);
        CryptographicOperations.ZeroMemory(key);
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> dest)
    {
        while (_pos == _plain.Length)
        {
            if (_sawLast) return 0;
            NextChunk();
        }
        var n = Math.Min(dest.Length, _plain.Length - _pos);
        _plain.AsSpan(_pos, n).CopyTo(dest);
        _pos += n;
        return n;
    }

    private void NextChunk()
    {
        Span<byte> len = stackalloc byte[4];
        if (_inner.ReadAtLeast(len, 4, throwOnEndOfStream: false) != 4)
            throw new InvalidDataException("The backup file is cut short: its last part is missing.");
        var n = BinaryPrimitives.ReadInt32LittleEndian(len);
        if (n < 0 || n > _chunk) throw new InvalidDataException("The backup file is damaged.");
        var cipher = new byte[n];
        var tag = new byte[SecretFormat.TagLength];
        SecretFormat.ReadExactly(_inner, cipher, "data");
        SecretFormat.ReadExactly(_inner, tag, "data");
        var plain = new byte[n];
        var nonce = SecretFormat.Nonce(_prefix, _index);
        // The writer only marks a chunk "last" at the end, so try "not last" for full chunks and "last" otherwise; a
        // full-size last chunk is tried both ways.
        var last = n < _chunk;
        if (!TryDecrypt(nonce, cipher, tag, plain, last))
        {
            if (n == _chunk && TryDecrypt(nonce, cipher, tag, plain, true)) last = true;
            else if (_index == 0) throw new WrongPasswordException();
            else throw new InvalidDataException("The backup file is damaged (a block failed its check).");
        }
        _index = checked(_index + 1);
        _plain = plain;
        _pos = 0;
        if (last)
        {
            _sawLast = true;
            Span<byte> extra = stackalloc byte[1];
            if (_inner.Read(extra) != 0) throw new InvalidDataException("The backup file has extra data after its end.");
        }
    }

    private bool TryDecrypt(byte[] nonce, byte[] cipher, byte[] tag, byte[] plain, bool last)
    {
        try
        {
            _aes.Decrypt(nonce, cipher, tag, plain, SecretFormat.Aad(_header, _index, last));
            return true;
        }
        catch (AuthenticationTagMismatchException) { return false; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _aes.Dispose();
            if (!_leaveOpen) _inner.Dispose();
        }
        base.Dispose(disposing);
    }
}

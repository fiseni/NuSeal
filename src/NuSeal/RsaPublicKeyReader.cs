using System;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace NuSeal;

// RSA.ImportFromPem is available in .NET 5.0 and later, and we're targeting netstandard2.0.
// We could use a library for this (e.g. BouncyCastle), but our assembly is packed in the protected packages,
// and such a dependency would add ~5 MB to each one of them. Reading an RSA public key is simple enough to do it manually.
//
// Supported formats:
// - "BEGIN PUBLIC KEY"      X.509 SubjectPublicKeyInfo. That's what NuSeal.Generator and OpenSSL export by default.
// - "BEGIN RSA PUBLIC KEY"  PKCS#1 RSAPublicKey.
internal static class RsaPublicKeyReader
{
    private const string SubjectPublicKeyInfoLabel = "PUBLIC KEY";
    private const string RsaPublicKeyLabel = "RSA PUBLIC KEY";

    private const byte IntegerTag = 0x02;
    private const byte BitStringTag = 0x03;
    private const byte ObjectIdentifierTag = 0x06;
    private const byte SequenceTag = 0x30;

    // The content of the rsaEncryption object identifier (1.2.840.113549.1.1.1).
    private static readonly byte[] _rsaEncryptionOid = [0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x01, 0x01];

    // The whitespace is not necessarily a new line. We keep the PEM in an XML attribute, where new lines end up as spaces.
    private static readonly Regex _pemRegex = new(
        @"-----BEGIN (?<label>[A-Z0-9 ]+)-----(?<body>[A-Za-z0-9+/=\s]*)-----END \k<label>-----",
        RegexOptions.CultureInvariant);

    // Returns true if the content is an RSA public key, and nothing else.
    internal static bool IsRsaPublicKey(string? pem)
    {
        if (string.IsNullOrWhiteSpace(pem))
            return false;

        try
        {
            var match = _pemRegex.Match(pem);
            if (!match.Success || match.Value != pem!.Trim())
                return false;

            Read(pem);
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static RSAParameters Read(string pem)
    {
        var match = _pemRegex.Match(pem);
        if (!match.Success)
            throw new FormatException("The content is not in PEM format.");

        var der = Convert.FromBase64String(Regex.Replace(match.Groups["body"].Value, @"\s", ""));

        return match.Groups["label"].Value switch
        {
            SubjectPublicKeyInfoLabel => ReadSubjectPublicKeyInfo(der),
            RsaPublicKeyLabel => ReadRsaPublicKey(new DerReader(der, 0, der.Length)),
            _ => throw new FormatException("The PEM does not contain a public key.")
        };
    }

    // SubjectPublicKeyInfo ::= SEQUENCE {
    //   algorithm         SEQUENCE { algorithm OBJECT IDENTIFIER, parameters ANY OPTIONAL },
    //   subjectPublicKey  BIT STRING }
    private static RSAParameters ReadSubjectPublicKeyInfo(byte[] der)
    {
        var reader = new DerReader(der, 0, der.Length);
        var subjectPublicKeyInfo = reader.ReadElement(SequenceTag);
        reader.EnsureNoMoreData();

        var algorithm = subjectPublicKeyInfo.ReadElement(SequenceTag);
        var oid = algorithm.ReadElement(ObjectIdentifierTag);
        if (!oid.ContentEquals(_rsaEncryptionOid))
            throw new FormatException("The public key is not an RSA key.");

        var subjectPublicKey = subjectPublicKeyInfo.ReadElement(BitStringTag);
        subjectPublicKeyInfo.EnsureNoMoreData();

        // The first byte of a bit string is the number of unused bits in the last byte. It's always zero here.
        if (subjectPublicKey.ReadByte() != 0)
            throw new FormatException("The public key is not valid.");

        return ReadRsaPublicKey(subjectPublicKey);
    }

    // RSAPublicKey ::= SEQUENCE { modulus INTEGER, publicExponent INTEGER }
    private static RSAParameters ReadRsaPublicKey(DerReader reader)
    {
        var rsaPublicKey = reader.ReadElement(SequenceTag);
        reader.EnsureNoMoreData();

        var modulus = rsaPublicKey.ReadElement(IntegerTag).ToUnsignedInteger();
        var exponent = rsaPublicKey.ReadElement(IntegerTag).ToUnsignedInteger();
        rsaPublicKey.EnsureNoMoreData();

        return new RSAParameters
        {
            Modulus = modulus,
            Exponent = exponent
        };
    }

    // A minimal reader for DER encoded data; just enough for the structures above.
    private sealed class DerReader
    {
        private readonly byte[] _data;
        private readonly int _end;
        private int _position;

        public DerReader(byte[] data, int offset, int length)
        {
            _data = data;
            _position = offset;
            _end = offset + length;
        }

        public byte ReadByte()
        {
            if (_position >= _end)
                throw new FormatException("The public key is not valid.");

            return _data[_position++];
        }

        // Reads the next element and returns a reader for its content.
        public DerReader ReadElement(byte expectedTag)
        {
            if (ReadByte() != expectedTag)
                throw new FormatException("The public key is not valid.");

            int length = ReadByte();
            if (length > 0x7F)
            {
                // The long form. The first byte holds the number of the bytes that hold the length.
                var count = length & 0x7F;
                if (count is 0 or > 4)
                    throw new FormatException("The public key is not valid.");

                length = 0;
                for (var i = 0; i < count; i++)
                {
                    length = (length << 8) | ReadByte();
                }
            }

            if (length < 0 || length > _end - _position)
                throw new FormatException("The public key is not valid.");

            var element = new DerReader(_data, _position, length);
            _position += length;
            return element;
        }

        public void EnsureNoMoreData()
        {
            if (_position != _end)
                throw new FormatException("The public key is not valid.");
        }

        public bool ContentEquals(byte[] value)
        {
            if (_end - _position != value.Length)
                return false;

            for (var i = 0; i < value.Length; i++)
            {
                if (_data[_position + i] != value[i])
                    return false;
            }
            return true;
        }

        // Integers are signed. A positive number has a leading zero byte if its first bit is set.
        // RSAParameters expects the unsigned big-endian value, with no leading zeros.
        public byte[] ToUnsignedInteger()
        {
            var length = _end - _position;
            if (length == 0 || (_data[_position] & 0x80) != 0)
                throw new FormatException("The public key is not valid.");

            var start = _position;
            while (length > 1 && _data[start] == 0)
            {
                start++;
                length--;
            }

            var value = new byte[length];
            Buffer.BlockCopy(_data, start, value, 0, length);
            return value;
        }
    }
}

using System;
using System.Net;

public enum RoomCodeError
{
    None = 0,
    InvalidLength = 1,
    InvalidCharacter = 2,
    ChecksumMismatch = 3,
    InvalidAddress = 4,
    InvalidPort = 5
}

public static class RoomCodeCodec
{
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int PayloadLength = NetConstants.RoomCodePayloadLength;
    private const int CompactLength = NetConstants.RoomCodeCompactLength;
    private const byte CrcPolynomial = 0x07;

    public static byte ComputeCrc8(byte[] data, int offset, int count)
    {
        byte crc = 0;
        if (data == null)
        {
            return crc;
        }

        for (int i = 0; i < count; i++)
        {
            crc ^= data[offset + i];
            for (int bit = 0; bit < 8; bit++)
            {
                if ((crc & 0x80) != 0)
                {
                    crc = (byte)((crc << 1) ^ CrcPolynomial);
                }
                else
                {
                    crc = (byte)(crc << 1);
                }
            }
        }
        return crc;
    }

    public static bool IsValidAddress(IPAddress address)
    {
        if (address == null)
        {
            return false;
        }

        IPAddress ipv4 = NormalizeAddress(address);
        if (ipv4 == null)
        {
            return false;
        }

        byte[] bytes = ipv4.GetAddressBytes();
        if (bytes.Length != 4)
        {
            return false;
        }

        bool allZero = bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0;
        bool allBroadcast = bytes[0] == 255 && bytes[1] == 255 && bytes[2] == 255 && bytes[3] == 255;
        if (allZero || allBroadcast)
        {
            return false;
        }

        return true;
    }

    public static byte[] EncodePayload(IPAddress address, ushort port)
    {
        if (!IsValidAddress(address) || port == 0)
        {
            return null;
        }

        IPAddress ipv4 = NormalizeAddress(address);
        byte[] addressBytes = ipv4.GetAddressBytes();
        byte[] payload = new byte[PayloadLength];
        payload[0] = addressBytes[0];
        payload[1] = addressBytes[1];
        payload[2] = addressBytes[2];
        payload[3] = addressBytes[3];
        payload[4] = (byte)((port >> 8) & 0xFF);
        payload[5] = (byte)(port & 0xFF);
        payload[6] = ComputeCrc8(payload, 0, 6);
        return payload;
    }

    public static string EncodeCompact(IPAddress address, ushort port)
    {
        byte[] payload = EncodePayload(address, port);
        if (payload == null)
        {
            return string.Empty;
        }
        return EncodeCompactFromPayload(payload, 0);
    }

    public static string Encode(IPAddress address, ushort port)
    {
        string compact = EncodeCompact(address, port);
        return string.IsNullOrEmpty(compact) ? string.Empty : FormatCompact(compact);
    }

    public static string EncodeCompactFromPayload(byte[] payload, int offset)
    {
        if (payload == null || offset < 0 || payload.Length - offset < PayloadLength)
        {
            return string.Empty;
        }

        char[] chars = new char[CompactLength];
        int accumulator = 0;
        int accumulatorBits = 4;
        int charIndex = 0;
        for (int i = 0; i < PayloadLength; i++)
        {
            accumulator = (accumulator << 8) | payload[offset + i];
            accumulatorBits += 8;
            while (accumulatorBits >= 5)
            {
                accumulatorBits -= 5;
                chars[charIndex] = Alphabet[(accumulator >> accumulatorBits) & 0x1F];
                charIndex++;
            }
        }
        return new string(chars);
    }

    public static string FormatCompact(string compact)
    {
        if (string.IsNullOrEmpty(compact))
        {
            return string.Empty;
        }
        if (compact.Length != CompactLength)
        {
            return compact;
        }
        return compact.Substring(0, 4) + "-" + compact.Substring(4, 4) + "-" + compact.Substring(8, 4);
    }

    public static string Normalize(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        char[] chars = new char[CompactLength];
        int count = 0;
        for (int i = 0; i < input.Length; i++)
        {
            char raw = input[i];
            if (char.IsWhiteSpace(raw) || raw == '-' || raw == '_')
            {
                continue;
            }
            if (!TryMapCharacter(raw, out char mapped))
            {
                return string.Empty;
            }
            if (count >= CompactLength)
            {
                return string.Empty;
            }
            chars[count] = mapped;
            count++;
        }
        if (count != CompactLength)
        {
            return string.Empty;
        }
        return new string(chars);
    }

    public static string FormatInput(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        char[] chars = new char[CompactLength];
        int count = 0;
        for (int i = 0; i < input.Length; i++)
        {
            char raw = input[i];
            if (char.IsWhiteSpace(raw) || raw == '-' || raw == '_')
            {
                continue;
            }
            if (!TryMapCharacter(raw, out char mapped))
            {
                continue;
            }
            if (count >= CompactLength)
            {
                continue;
            }
            chars[count] = mapped;
            count++;
        }
        if (count == 0)
        {
            return string.Empty;
        }

        string compact = new string(chars, 0, count);
        if (count <= 4)
        {
            return compact;
        }
        if (count <= 8)
        {
            return compact.Substring(0, 4) + "-" + compact.Substring(4);
        }
        return compact.Substring(0, 4) + "-" + compact.Substring(4, 4) + "-" + compact.Substring(8);
    }

    public static bool TryDecode(string input, out IPAddress address, out ushort port)
    {
        return TryDecode(input, out address, out port, out RoomCodeError _);
    }

    public static bool TryDecode(string input, out IPAddress address, out ushort port, out RoomCodeError error)
    {
        address = null;
        port = 0;
        error = RoomCodeError.None;

        string compact = Normalize(input);
        if (string.IsNullOrEmpty(compact))
        {
            error = ClassifyInputError(input);
            return false;
        }

        byte[] payload;
        if (!TryDecodeCompact(compact, out payload, out error))
        {
            return false;
        }

        return TryReadPayload(payload, out address, out port, out error);
    }

    public static bool TryDecodeCompact(string compact, out byte[] payload, out RoomCodeError error)
    {
        payload = null;
        error = RoomCodeError.None;
        if (string.IsNullOrEmpty(compact) || compact.Length != CompactLength)
        {
            error = RoomCodeError.InvalidLength;
            return false;
        }

        ulong value = 0;
        for (int i = 0; i < compact.Length; i++)
        {
            if (!TryMapCharacter(compact[i], out char mapped))
            {
                error = RoomCodeError.InvalidCharacter;
                return false;
            }
            int digit = Alphabet.IndexOf(mapped);
            if (digit < 0)
            {
                error = RoomCodeError.InvalidCharacter;
                return false;
            }
            value = (value << 5) | (ulong)digit;
        }

        if ((value >> 56) != 0)
        {
            error = RoomCodeError.InvalidCharacter;
            return false;
        }

        byte[] result = new byte[PayloadLength];
        for (int i = PayloadLength - 1; i >= 0; i--)
        {
            result[i] = (byte)(value & 0xFF);
            value >>= 8;
        }

        byte expected = ComputeCrc8(result, 0, 6);
        if (expected != result[6])
        {
            error = RoomCodeError.ChecksumMismatch;
            return false;
        }

        payload = result;
        return true;
    }

    public static bool TryDecodePayload(byte[] payload, int offset, out IPAddress address, out ushort port)
    {
        address = null;
        port = 0;
        if (payload == null || offset < 0 || payload.Length - offset < PayloadLength)
        {
            return false;
        }

        byte expected = ComputeCrc8(payload, offset, 6);
        if (expected != payload[offset + 6])
        {
            return false;
        }

        byte[] copy = new byte[PayloadLength];
        Buffer.BlockCopy(payload, offset, copy, 0, PayloadLength);
        return TryReadPayload(copy, out address, out port, out RoomCodeError _);
    }

    public static bool TryParseAddress(string text, out IPAddress address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (!IPAddress.TryParse(text.Trim(), out IPAddress parsed))
        {
            return false;
        }

        if (!IsValidAddress(parsed))
        {
            return false;
        }

        address = NormalizeAddress(parsed);
        return true;
    }

    private static bool TryReadPayload(byte[] payload, out IPAddress address, out ushort port, out RoomCodeError error)
    {
        address = null;
        port = 0;
        error = RoomCodeError.None;
        if (payload == null || payload.Length != PayloadLength)
        {
            error = RoomCodeError.InvalidLength;
            return false;
        }

        port = (ushort)((payload[4] << 8) | payload[5]);
        if (port == 0)
        {
            error = RoomCodeError.InvalidPort;
            return false;
        }

        byte[] bytes = new byte[4];
        bytes[0] = payload[0];
        bytes[1] = payload[1];
        bytes[2] = payload[2];
        bytes[3] = payload[3];
        IPAddress parsed = new IPAddress(bytes);
        if (!IsValidAddress(parsed))
        {
            error = RoomCodeError.InvalidAddress;
            return false;
        }

        address = parsed;
        return true;
    }

    private static RoomCodeError ClassifyInputError(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return RoomCodeError.InvalidLength;
        }

        int count = 0;
        for (int i = 0; i < input.Length; i++)
        {
            char raw = input[i];
            if (char.IsWhiteSpace(raw) || raw == '-' || raw == '_')
            {
                continue;
            }
            if (!TryMapCharacter(raw, out char _))
            {
                return RoomCodeError.InvalidCharacter;
            }
            count++;
        }
        return count == CompactLength ? RoomCodeError.InvalidCharacter : RoomCodeError.InvalidLength;
    }

    private static bool TryMapCharacter(char raw, out char mapped)
    {
        char upper = char.ToUpperInvariant(raw);
        if (upper == 'I' || upper == 'L')
        {
            mapped = '1';
            return true;
        }
        if (upper == 'O')
        {
            mapped = '0';
            return true;
        }
        if (upper >= '0' && upper <= '9')
        {
            mapped = upper;
            return true;
        }
        if (upper >= 'A' && upper <= 'Z' && upper != 'U' && upper != 'I' && upper != 'L' && upper != 'O')
        {
            mapped = upper;
            return true;
        }
        mapped = '\0';
        return false;
    }

    private static IPAddress NormalizeAddress(IPAddress address)
    {
        if (address == null)
        {
            return null;
        }
        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return address;
        }
        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4();
        }
        return null;
    }
}

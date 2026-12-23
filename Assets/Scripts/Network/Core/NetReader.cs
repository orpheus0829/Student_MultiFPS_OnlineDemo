using System;
using System.Text;
using UnityEngine;

public sealed class NetReader
{
    private readonly byte[] _buffer;
    private readonly int _end;
    private int _position;
    private bool _failed;

    public NetReader(byte[] buffer) : this(buffer, 0, buffer != null ? buffer.Length : 0)
    {
    }

    public NetReader(byte[] buffer, int offset, int length)
    {
        _buffer = buffer;
        _position = offset;
        _end = buffer != null ? Mathf.Clamp(offset + length, 0, buffer.Length) : 0;
        if (buffer == null || offset < 0 || length < 0)
        {
            _failed = true;
        }
    }

    public bool Failed { get { return _failed; } }

    public int Remaining { get { return _end - _position; } }

    public int Position { get { return _position; } }

    public byte ReadByte()
    {
        if (!CanRead(1))
        {
            return 0;
        }

        byte value = _buffer[_position];
        _position += 1;
        return value;
    }

    public bool ReadBool()
    {
        return ReadByte() != 0;
    }

    public ushort ReadUInt16()
    {
        if (!CanRead(2))
        {
            return 0;
        }

        ushort value = (ushort)(_buffer[_position] | (_buffer[_position + 1] << 8));
        _position += 2;
        return value;
    }

    public short ReadInt16()
    {
        return unchecked((short)ReadUInt16());
    }

    public uint ReadUInt32()
    {
        if (!CanRead(4))
        {
            return 0;
        }

        uint value = (uint)(_buffer[_position] |
            (_buffer[_position + 1] << 8) |
            (_buffer[_position + 2] << 16) |
            (_buffer[_position + 3] << 24));
        _position += 4;
        return value;
    }

    public int ReadInt32()
    {
        return unchecked((int)ReadUInt32());
    }

    public ulong ReadUInt64()
    {
        if (!CanRead(8))
        {
            return 0;
        }

        ulong value = 0;
        for (int i = 0; i < 8; i++)
        {
            value |= (ulong)_buffer[_position + i] << (i * 8);
        }
        _position += 8;
        return value;
    }

    public float ReadFloat()
    {
        return BitConverter.Int32BitsToSingle(unchecked((int)ReadUInt32()));
    }

    public Vector2 ReadVector2()
    {
        float x = ReadFloat();
        float y = ReadFloat();
        return new Vector2(x, y);
    }

    public Vector3 ReadVector3()
    {
        float x = ReadFloat();
        float y = ReadFloat();
        float z = ReadFloat();
        return new Vector3(x, y, z);
    }

    public string ReadString(int maxLength = 256)
    {
        ushort byteLength = ReadUInt16();
        if (_failed || byteLength == 0)
        {
            return string.Empty;
        }
        if (byteLength > Remaining || maxLength <= 0)
        {
            _failed = true;
            return string.Empty;
        }

        string value = Encoding.UTF8.GetString(_buffer, _position, byteLength);
        _position += byteLength;
        if (value.Length > maxLength)
        {
            value = value.Substring(0, maxLength);
        }
        return value;
    }

    public byte[] ReadBytes(int count)
    {
        if (count < 0 || !CanRead(count))
        {
            return Array.Empty<byte>();
        }

        byte[] result = new byte[count];
        if (count > 0)
        {
            Buffer.BlockCopy(_buffer, _position, result, 0, count);
            _position += count;
        }
        return result;
    }

    public void Skip(int count)
    {
        if (count < 0 || !CanRead(count))
        {
            return;
        }
        _position += count;
    }

    private bool CanRead(int count)
    {
        if (_failed)
        {
            return false;
        }
        if (count < 0 || _end - _position < count)
        {
            _failed = true;
            return false;
        }
        return true;
    }
}

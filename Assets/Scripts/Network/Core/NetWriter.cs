using System;
using System.Text;
using UnityEngine;

public sealed class NetWriter
{
    private const int DefaultCapacity = 256;

    private byte[] _buffer;
    private int _length;

    public NetWriter(int capacity = DefaultCapacity)
    {
        _buffer = new byte[Mathf.Max(16, capacity)];
    }

    public int Length { get { return _length; } }

    public byte[] Buffer { get { return _buffer; } }

    public void Reset()
    {
        _length = 0;
    }

    public void WriteByte(byte value)
    {
        EnsureCapacity(1);
        _buffer[_length] = value;
        _length++;
    }

    public void WriteBool(bool value)
    {
        WriteByte(value ? (byte)1 : (byte)0);
    }

    public void WriteUInt16(ushort value)
    {
        EnsureCapacity(2);
        _buffer[_length] = (byte)(value & 0xFF);
        _buffer[_length + 1] = (byte)((value >> 8) & 0xFF);
        _length += 2;
    }

    public void WriteInt16(short value)
    {
        WriteUInt16(unchecked((ushort)value));
    }

    public void WriteUInt32(uint value)
    {
        EnsureCapacity(4);
        _buffer[_length] = (byte)(value & 0xFF);
        _buffer[_length + 1] = (byte)((value >> 8) & 0xFF);
        _buffer[_length + 2] = (byte)((value >> 16) & 0xFF);
        _buffer[_length + 3] = (byte)((value >> 24) & 0xFF);
        _length += 4;
    }

    public void WriteInt32(int value)
    {
        WriteUInt32(unchecked((uint)value));
    }

    public void WriteUInt64(ulong value)
    {
        EnsureCapacity(8);
        for (int i = 0; i < 8; i++)
        {
            _buffer[_length + i] = (byte)((value >> (i * 8)) & 0xFF);
        }
        _length += 8;
    }

    public void WriteFloat(float value)
    {
        WriteUInt32(unchecked((uint)BitConverter.SingleToInt32Bits(value)));
    }

    public void WriteVector2(Vector2 value)
    {
        WriteFloat(value.x);
        WriteFloat(value.y);
    }

    public void WriteVector3(Vector3 value)
    {
        WriteFloat(value.x);
        WriteFloat(value.y);
        WriteFloat(value.z);
    }

    public void WriteString(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            WriteUInt16(0);
            return;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length > ushort.MaxValue)
        {
            throw new ArgumentException("字符串超出协议允许的最大长度。", nameof(value));
        }

        WriteUInt16((ushort)bytes.Length);
        WriteBytes(bytes, 0, bytes.Length);
    }

    public void WriteBytes(byte[] value, int offset, int count)
    {
        if (value == null || count <= 0)
        {
            return;
        }

        EnsureCapacity(count);
        System.Buffer.BlockCopy(value, offset, _buffer, _length, count);
        _length += count;
    }

    public byte[] ToArray()
    {
        byte[] result = new byte[_length];
        if (_length > 0)
        {
            System.Buffer.BlockCopy(_buffer, 0, result, 0, _length);
        }
        return result;
    }

    private void EnsureCapacity(int additional)
    {
        int required = _length + additional;
        if (required <= _buffer.Length)
        {
            return;
        }

        int capacity = _buffer.Length;
        while (capacity < required)
        {
            capacity *= 2;
        }

        byte[] next = new byte[capacity];
        System.Buffer.BlockCopy(_buffer, 0, next, 0, _length);
        _buffer = next;
    }
}

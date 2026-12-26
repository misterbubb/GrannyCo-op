using System;
using System.Text;

namespace GrannyCoop.Net
{
    /// <summary>Growable little-endian buffer for building a message.</summary>
    public sealed class ByteWriter
    {
        private byte[] buffer = new byte[256];

        public int Length { get; private set; }
        public byte[] Buffer => buffer;

        public ByteWriter Clear()
        {
            Length = 0;
            return this;
        }

        public ByteWriter Byte(byte value)
        {
            Reserve(1);
            buffer[Length++] = value;
            return this;
        }

        public ByteWriter Bool(bool value) => Byte(value ? (byte)1 : (byte)0);

        public ByteWriter UShort(ushort value)
        {
            Reserve(2);
            buffer[Length++] = (byte)value;
            buffer[Length++] = (byte)(value >> 8);
            return this;
        }

        public ByteWriter UInt(uint value)
        {
            Reserve(4);
            for (int shift = 0; shift < 32; shift += 8) buffer[Length++] = (byte)(value >> shift);
            return this;
        }

        public ByteWriter Int(int value) => UInt((uint)value);
        public ByteWriter Float(float value) => Int(BitConverter.SingleToInt32Bits(value));

        public ByteWriter Text(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            int length = Math.Min(bytes.Length, 255);
            return Byte((byte)length).Bytes(bytes, 0, length);
        }

        public ByteWriter Bytes(byte[] source, int offset, int count)
        {
            Reserve(count);
            Array.Copy(source, offset, buffer, Length, count);
            Length += count;
            return this;
        }

        public byte[] ToArray()
        {
            byte[] result = new byte[Length];
            Array.Copy(buffer, result, Length);
            return result;
        }

        private void Reserve(int count)
        {
            if (Length + count > buffer.Length) Array.Resize(ref buffer, Math.Max(buffer.Length * 2, Length + count));
        }
    }

    /// <summary>Reads back what a <see cref="ByteWriter"/> wrote. Throws if a message is cut short.</summary>
    public sealed class ByteReader
    {
        private readonly byte[] buffer;
        private readonly int end;
        private int position;

        public ByteReader(byte[] buffer, int offset, int count)
        {
            this.buffer = buffer;
            position = offset;
            end = offset + count;
        }

        public int Remaining => end - position;
        public int Position => position;

        public byte Byte()
        {
            Require(1);
            return buffer[position++];
        }

        public bool Bool() => Byte() != 0;

        public ushort UShort()
        {
            Require(2);
            ushort value = (ushort)(buffer[position] | buffer[position + 1] << 8);
            position += 2;
            return value;
        }

        public uint UInt()
        {
            Require(4);
            uint value = 0;
            for (int shift = 0; shift < 32; shift += 8) value |= (uint)buffer[position++] << shift;
            return value;
        }

        public int Int() => (int)UInt();
        public float Float() => BitConverter.Int32BitsToSingle(Int());

        public string Text()
        {
            int length = Byte();
            Require(length);
            string value = Encoding.UTF8.GetString(buffer, position, length);
            position += length;
            return value;
        }

        public void Skip(int count)
        {
            Require(count);
            position += count;
        }

        private void Require(int count)
        {
            if (count < 0 || position + count > end) throw new FormatException("Message ended early");
        }
    }
}

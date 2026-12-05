using System.Buffers.Binary;
using System.Text;

namespace Crusher;

internal static class CrFrame
{
    internal static int Parse(ReadOnlySpan<byte> data, ushort key, int maxBytes, out string json)
    {
        json = null;
        if (data.Length < 3 || BinaryPrimitives.ReadUInt16LittleEndian(data) != key)
        {
            return 0;
        }

        int position = 2;
        if (!Packed(data, ref position, out int length) || length < 1 || length > maxBytes + 5 || length > data.Length - position)
        {
            return 0;
        }

        int bodyStart = position;
        if (!Packed(data, ref position, out int text) || text <= 0 || text > maxBytes || position + text != bodyStart + length)
        {
            return 0;
        }

        try
        {
            json = new UTF8Encoding(false, true).GetString(data.Slice(position, text));
        }
        catch (ArgumentException)
        {
            json = null;
            return 0;
        }

        return bodyStart + length;
    }

    internal static byte[] Encode(ushort key, string json)
    {
        byte[] text = Encoding.UTF8.GetBytes(json);
        var body = new List<byte>();
        WritePacked(body, text.Length);
        body.AddRange(text);
        var frame = new List<byte> { (byte)key, (byte)(key >> 8) };
        WritePacked(frame, body.Count);
        frame.AddRange(body);
        return frame.ToArray();
    }

    internal static bool Packed(ReadOnlySpan<byte> data, ref int position, out int value)
    {
        value = 0;
        uint packed = 0;
        for (int shift = 0; shift < 35; shift += 7)
        {
            if (position >= data.Length)
            {
                return false;
            }

            byte current = data[position++];
            if (shift == 28 && current > 15)
            {
                return false;
            }

            packed |= (uint)(current & 127) << shift;
            if ((current & 128) == 0)
            {
                value = (int)(packed >> 1) ^ -(int)(packed & 1);
                return true;
            }
        }

        return false;
    }

    private static void WritePacked(List<byte> output, int value)
    {
        uint zigzag = (uint)((value << 1) ^ (value >> 31));
        while (zigzag >= 128)
        {
            output.Add((byte)(zigzag | 128));
            zigzag >>= 7;
        }

        output.Add((byte)zigzag);
    }
}

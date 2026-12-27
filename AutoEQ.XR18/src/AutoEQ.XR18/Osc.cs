using System.Buffers.Binary;
using System.Text;

namespace AutoEQ.XR18;

public record Osc(string Path, params object[] Values)
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    public byte[] Encode()
    {
        using var stream = new MemoryStream();
        void Pad()
        {
            while (stream.Length % 4 != 0) stream.WriteByte(0);
        }
        void WriteText(string text)
        {
            if (text.Contains('\0')) throw new ArgumentException("Chuỗi chứa ký tự NUL");
            stream.Write(Utf8.GetBytes(text));
            stream.WriteByte(0);
            Pad();
        }
        void Integer(int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(bytes, value);
            stream.Write(bytes);
        }
        if (!Path.StartsWith('/')) throw new ArgumentException("Địa chỉ OSC không hợp lệ");
        WriteText(Path);
        WriteText("," + string.Concat(Values.Select(v => v switch
        {
            int => "i", float => "f", string => "s", byte[] => "b",
            _ => throw new NotSupportedException()
        })));
        foreach (var value in Values)
            switch (value)
            {
                case int i: Integer(i); break;
                case float f: Integer(BitConverter.SingleToInt32Bits(f)); break;
                case string s: WriteText(s); break;
                case byte[] b: Integer(b.Length); stream.Write(b); Pad(); break;
            }
        return stream.ToArray();
    }

    public static Osc Decode(byte[] packet)
    {
        int offset = 0;
        ReadOnlySpan<byte> Take(int length)
        {
            if (length < 0 || length > packet.Length - offset) throw new FormatException();
            offset += length;
            return packet.AsSpan(offset - length, length);
        }
        void Padding()
        {
            if (Take((-offset) & 3).ContainsAnyExcept((byte)0)) throw new FormatException();
        }
        string ReadText()
        {
            int count = packet.AsSpan(offset).IndexOf((byte)0);
            if (count < 0) throw new FormatException();
            var bytes = Take(count + 1);
            Padding();
            try { return Utf8.GetString(bytes[..count]); }
            catch (DecoderFallbackException e) { throw new FormatException("Mã hóa không hợp lệ", e); }
        }
        int Integer() => BinaryPrimitives.ReadInt32BigEndian(Take(4));
        byte[] Blob()
        {
            var data = Take(Integer()).ToArray();
            Padding();
            return data;
        }
        var path = ReadText();
        var tags = ReadText();
        if (!path.StartsWith('/') || !tags.StartsWith(',')) throw new FormatException();
        var args = new object[tags.Length - 1];
        for (int i = 0; i < args.Length; i++)
            args[i] = tags[i + 1] switch
            {
                's' => ReadText(), 'i' => Integer(),
                'f' => BitConverter.Int32BitsToSingle(Integer()), 'b' => Blob(),
                _ => throw new FormatException()
            };
        if (offset != packet.Length) throw new FormatException();
        return new(path, args);
    }
}

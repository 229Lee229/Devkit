using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace SerialAssistant
{
    internal static class SerialProtocol
    {
        internal static byte[] BuildPayload(string input, bool hexadecimal, bool appendCrLf, Encoding encoding)
        {
            if (!hexadecimal)
            {
                var sendEncoding = (Encoding)encoding.Clone();
                sendEncoding.EncoderFallback = EncoderFallback.ExceptionFallback;
                return sendEncoding.GetBytes(appendCrLf ? input + "\r\n" : input);
            }

            byte[] payload = ParseHex(input);
            if (appendCrLf)
            {
                Array.Resize(ref payload, payload.Length + 2);
                payload[payload.Length - 2] = 0x0D;
                payload[payload.Length - 1] = 0x0A;
            }

            return payload;
        }

        internal static string FormatHex(byte[] bytes)
        {
            return BitConverter.ToString(bytes).Replace('-', ' ');
        }

        private static byte[] ParseHex(string input)
        {
            var bytes = new List<byte>();
            foreach (string token in Regex.Split(input, @"[\s,，]+"))
            {
                if (token.Length == 0)
                {
                    continue;
                }

                int start = token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? 2 : 0;
                int digits = token.Length - start;
                if (digits == 0 || digits % 2 != 0)
                {
                    throw new FormatException("HEX 数据中的每个字节需要两位十六进制字符，例如 01 A0 FF。");
                }

                for (int i = start; i < token.Length; i += 2)
                {
                    int high = HexDigit(token[i]);
                    int low = HexDigit(token[i + 1]);
                    if (high < 0 || low < 0)
                    {
                        throw new FormatException("HEX 数据只能使用 0–9 和 A–F，可用空格或逗号分隔，也可加 0x 前缀。");
                    }

                    bytes.Add((byte)((high << 4) | low));
                }
            }

            return bytes.ToArray();
        }

        private static int HexDigit(char value)
        {
            if (value >= '0' && value <= '9')
            {
                return value - '0';
            }

            char uppercase = char.ToUpperInvariant(value);
            return uppercase >= 'A' && uppercase <= 'F' ? uppercase - 'A' + 10 : -1;
        }
    }

    internal sealed class SerialReceiveDecoder
    {
        private Encoding encoding;
        private Decoder decoder;

        internal SerialReceiveDecoder(Encoding encoding)
        {
            Reset(encoding);
        }

        internal void Reset(Encoding encoding)
        {
            this.encoding = encoding;
            decoder = encoding.GetDecoder();
        }

        internal string Decode(byte[] bytes, bool hexadecimal)
        {
            if (hexadecimal)
            {
                decoder.Reset();
                return SerialProtocol.FormatHex(bytes);
            }

            char[] characters = new char[encoding.GetMaxCharCount(bytes.Length)];
            int count = decoder.GetChars(bytes, 0, bytes.Length, characters, 0, false);
            return new string(characters, 0, count);
        }
    }
}

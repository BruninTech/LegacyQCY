using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

namespace QcyWinRT.Protocol
{
    public sealed class QcyFrameBlock
    {
        public byte Opcode { get; private set; }
        public byte[] Params { get; private set; }

        public QcyFrameBlock(byte opcode, byte[] parameters)
        {
            Opcode = opcode;
            if (parameters == null || parameters.Length == 0)
            {
                Params = new byte[0];
            }
            else
            {
                byte[] copy = new byte[parameters.Length];
                Buffer.BlockCopy(parameters, 0, copy, 0, parameters.Length);
                Params = copy;
            }
        }
    }

    public static class QcyFrameCodec
    {
        public static byte[] Encode(byte opcode, byte[] parameters)
        {
            int paramLen = (parameters != null) ? parameters.Length : 0;
            if (paramLen > 253)
            {
                return null;
            }

            byte bodyLen = (byte)(2 + paramLen);
            byte[] packet = new byte[2 + bodyLen];
            packet[0] = QcyProtocolConstants.FrameHeaderByte;
            packet[1] = bodyLen;
            packet[2] = opcode;
            packet[3] = (byte)paramLen;

            if (paramLen > 0)
            {
                Buffer.BlockCopy(parameters, 0, packet, 4, paramLen);
            }

            return packet;
        }

        public static IList<QcyFrameBlock> ParseFrame(byte[] data, out string error)
        {
            error = null;
            if (data == null || data.Length < 4)
            {
                int len = (data != null) ? data.Length : 0;
                error = string.Format(
                    CultureInfo.InvariantCulture,
                    "Frame too short ({0} bytes)",
                    len);
                return null;
            }

            if (data[0] != QcyProtocolConstants.FrameHeaderByte)
            {
                error = string.Format(
                    CultureInfo.InvariantCulture,
                    "Invalid frame header 0x{0:X2} (expected 0xFF)",
                    data[0]);
                return null;
            }

            int bodyLen = data[1];
            if (bodyLen + 2 != data.Length)
            {
                error = string.Format(
                    CultureInfo.InvariantCulture,
                    "Length mismatch: bodyLen+2={0} != packet={1}",
                    bodyLen + 2,
                    data.Length);
                return null;
            }

            List<QcyFrameBlock> blocks = new List<QcyFrameBlock>();
            int offset = 2;
            while (offset < data.Length)
            {
                if (offset + 2 > data.Length)
                {
                    error = string.Format(
                        CultureInfo.InvariantCulture,
                        "Truncated TLV header at offset {0}",
                        offset);
                    return null;
                }

                byte opcode = data[offset];
                int paramLen = data[offset + 1];
                offset += 2;

                if (offset + paramLen > data.Length)
                {
                    error = string.Format(
                        CultureInfo.InvariantCulture,
                        "Truncated TLV payload for opcode 0x{0:X2} at offset {1}",
                        opcode,
                        offset);
                    return null;
                }

                byte[] parameters = new byte[paramLen];
                if (paramLen > 0)
                {
                    Buffer.BlockCopy(data, offset, parameters, 0, paramLen);
                }
                blocks.Add(new QcyFrameBlock(opcode, parameters));
                offset += paramLen;
            }

            if (blocks.Count == 0)
            {
                error = "Frame decoded to 0 TLV blocks";
                return null;
            }

            return new ReadOnlyCollection<QcyFrameBlock>(blocks);
        }
    }
}

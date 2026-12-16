using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QcyWinRT.Protocol
{
    public static class QcyProtocolConstants
    {
        public const ushort ManufacturerIdPrimary = 0x521C;
        public const ushort ManufacturerIdAlternate = 0x522C;
        public const ushort VendorIdMeloBudsPro = 0x4D4A;

        public const string ServiceShortPrimary = "A001";
        public const string ServiceShortSecondary = "7033";
        public const string ServiceShortJL = "A002";

        public const string CharShortCommand = "1001";
        public const string CharShortNotify = "1002";
        public const string CharShortVersion = "0007";
        public const string CharShortBattery = "0008";
        public const string CharShortEq = "000B";
        public const string CharShortKeyFunc = "000D";

        public static readonly Guid ServiceUuidPrimary = BluetoothBaseGuidFromShortId(0xA001);
        public static readonly Guid ServiceUuidSecondary = BluetoothBaseGuidFromShortId(0x7033);
        public static readonly Guid ServiceUuidJL = BluetoothBaseGuidFromShortId(0xA002);

        public static readonly Guid CharUuidCommand = BluetoothBaseGuidFromShortId(0x1001);
        public static readonly Guid CharUuidNotify = BluetoothBaseGuidFromShortId(0x1002);
        public static readonly Guid CharUuidVersion = BluetoothBaseGuidFromShortId(0x0007);
        public static readonly Guid CharUuidBattery = BluetoothBaseGuidFromShortId(0x0008);
        public static readonly Guid CharUuidEq = BluetoothBaseGuidFromShortId(0x000B);
        public static readonly Guid CharUuidKeyFunc = BluetoothBaseGuidFromShortId(0x000D);

        public const byte FrameHeaderByte = 0xFF;
        public const byte OpcodeAncSetting = 0x17;
        public const byte OpcodeMultiEq2 = 0x22;
        public const byte OpcodeAncResult = 0x28;

        private const string BluetoothBaseSuffix = "-0000-1000-8000-00805F9B34FB";

        public static Guid BluetoothBaseGuidFromShortId(ushort shortId)
        {
            return new Guid(
                (int)shortId,
                0x0000,
                0x1000,
                0x80, 0x00, 0x00, 0x80, 0x5F, 0x9B, 0x34, 0xFB);
        }

        public static string FormatGuid(Guid uuid)
        {
            string upper = uuid.ToString("D").ToUpperInvariant();
            if (upper.StartsWith("0000", StringComparison.Ordinal) &&
                upper.EndsWith(BluetoothBaseSuffix, StringComparison.Ordinal) &&
                upper.Length == 36)
            {
                return upper.Substring(4, 4);
            }
            return upper;
        }

        public static bool GuidMatchesShortCode(Guid uuid, string shortHex4)
        {
            if (string.IsNullOrEmpty(shortHex4))
            {
                return false;
            }

            string formatted = FormatGuid(uuid).ToUpperInvariant();
            string target = shortHex4.Trim().ToUpperInvariant();
            if (target.Length == 4 && formatted == target)
            {
                return true;
            }

            if (target.Length == 4)
            {
                string fullExpected = "0000" + target + BluetoothBaseSuffix;
                return uuid.ToString("D").ToUpperInvariant() == fullExpected;
            }

            return uuid.ToString("D").ToUpperInvariant() == target;
        }

        public static string ToHexString(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return "<empty>";
            }

            StringBuilder sb = new StringBuilder(data.Length * 3);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(' ');
                }
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0:X2}", data[i]);
            }
            return sb.ToString();
        }

        public static byte[] FromHexString(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return new byte[0];
            }

            StringBuilder clean = new StringBuilder(hex.Length);
            for (int i = 0; i < hex.Length; i++)
            {
                char c = hex[i];
                if (!char.IsWhiteSpace(c))
                {
                    clean.Append(c);
                }
            }

            string compact = clean.ToString();
            if ((compact.Length % 2) != 0)
            {
                throw new FormatException("Hex string must have an even number of hex digits.");
            }

            byte[] result = new byte[compact.Length / 2];
            for (int i = 0; i < result.Length; i++)
            {
                string pair = compact.Substring(i * 2, 2);
                result[i] = byte.Parse(pair, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            return result;
        }

        public static string[] RetrieveConnectedServiceShortCodes()
        {
            return new string[]
            {
                ServiceShortPrimary,
                ServiceShortSecondary,
                ServiceShortJL
            };
        }

        public static Guid[] AllServiceUuids()
        {
            return new Guid[]
            {
                ServiceUuidPrimary,
                ServiceUuidSecondary,
                ServiceUuidJL
            };
        }

        public static KeyValuePair<Guid, string>[] KnownA001Characteristics()
        {
            return new KeyValuePair<Guid, string>[]
            {
                new KeyValuePair<Guid, string>(CharUuidCommand, "Command (1001)"),
                new KeyValuePair<Guid, string>(CharUuidNotify, "Notify / State Sync (1002)"),
                new KeyValuePair<Guid, string>(CharUuidVersion, "Firmware Version (0007)"),
                new KeyValuePair<Guid, string>(CharUuidBattery, "Battery (0008)"),
                new KeyValuePair<Guid, string>(CharUuidEq, "EQ Baseline (000B)"),
                new KeyValuePair<Guid, string>(CharUuidKeyFunc, "Touch Controls (000D)")
            };
        }
    }
}

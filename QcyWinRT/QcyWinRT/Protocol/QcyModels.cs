using System;
using System.Globalization;
using System.Text;

namespace QcyWinRT.Protocol
{
    public sealed class QcyBatteryStatus
    {
        public byte[] RawData { get; private set; }
        public bool IsValid { get; private set; }
        public bool IsUnexpectedLength { get; private set; }

        public byte LeftRaw { get; private set; }
        public byte RightRaw { get; private set; }
        public byte CaseRaw { get; private set; }

        public int LeftPercent { get; private set; }
        public int RightPercent { get; private set; }
        public int CasePercent { get; private set; }

        public bool LeftCharging { get; private set; }
        public bool RightCharging { get; private set; }
        public bool CaseCharging { get; private set; }

        private QcyBatteryStatus(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                RawData = new byte[0];
            }
            else
            {
                byte[] copy = new byte[data.Length];
                Buffer.BlockCopy(data, 0, copy, 0, data.Length);
                RawData = copy;
            }

            int len = RawData.Length;
            IsValid = (len >= 3);
            IsUnexpectedLength = (len != 3);

            if (IsValid)
            {
                LeftRaw = RawData[0];
                RightRaw = RawData[1];
                CaseRaw = RawData[2];

                LeftPercent = LeftRaw & 0x7F;
                RightPercent = RightRaw & 0x7F;
                CasePercent = CaseRaw & 0x7F;

                LeftCharging = (LeftRaw & 0x80) != 0;
                RightCharging = (RightRaw & 0x80) != 0;
                CaseCharging = (CaseRaw & 0x80) != 0;
            }
        }

        public static QcyBatteryStatus FromData(byte[] data)
        {
            return new QcyBatteryStatus(data);
        }

        public string FormatSlot(byte raw, int percent, bool charging)
        {
            if (!IsValid)
            {
                return "--";
            }
            if (raw == 0x00)
            {
                return "\u2014";
            }
            if (charging)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}% (Charging)", percent);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0}%", percent);
        }

        private static string LogSlot(byte raw, int percent, bool charging)
        {
            if (raw == 0x00)
            {
                return "\u2014 (0x00)";
            }
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}% (chg={1}, 0x{2:X2})",
                percent,
                charging ? "YES" : "NO",
                raw);
        }

        public string LogSummary()
        {
            string rawHex = QcyProtocolConstants.ToHexString(RawData);
            if (!IsValid)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "raw=[{0}] ({1} bytes) -> INVALID (expected >= 3 bytes)",
                    rawHex,
                    RawData.Length);
            }

            StringBuilder summary = new StringBuilder();
            summary.AppendFormat(
                CultureInfo.InvariantCulture,
                "raw=[{0}] -> L: {1} | R: {2} | Case: {3}",
                rawHex,
                LogSlot(LeftRaw, LeftPercent, LeftCharging),
                LogSlot(RightRaw, RightPercent, RightCharging),
                LogSlot(CaseRaw, CasePercent, CaseCharging));

            if (IsUnexpectedLength)
            {
                summary.AppendFormat(
                    CultureInfo.InvariantCulture,
                    " [WARN: unexpected length {0} != 3]",
                    RawData.Length);
            }

            return summary.ToString();
        }
    }

    public sealed class QcyFirmwareVersion
    {
        public byte[] RawData { get; private set; }
        public bool IsValid { get; private set; }
        public bool HasRightVersion { get; private set; }
        public bool IsUnexpectedLength { get; private set; }
        public string LeftVersion { get; private set; }
        public string RightVersion { get; private set; }

        private QcyFirmwareVersion(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                RawData = new byte[0];
            }
            else
            {
                byte[] copy = new byte[data.Length];
                Buffer.BlockCopy(data, 0, copy, 0, data.Length);
                RawData = copy;
            }

            int len = RawData.Length;
            IsValid = (len >= 3);
            HasRightVersion = (len >= 6);
            IsUnexpectedLength = (len != 3 && len != 6);

            if (IsValid)
            {
                LeftVersion = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}.{1}.{2}",
                    RawData[0], RawData[1], RawData[2]);
                if (HasRightVersion)
                {
                    RightVersion = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}.{1}.{2}",
                        RawData[3], RawData[4], RawData[5]);
                }
            }
        }

        public static QcyFirmwareVersion FromData(byte[] data)
        {
            return new QcyFirmwareVersion(data);
        }

        public string LogSummary()
        {
            string rawHex = QcyProtocolConstants.ToHexString(RawData);
            if (!IsValid)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "raw=[{0}] ({1} bytes) -> INVALID (expected >= 3 bytes)",
                    rawHex,
                    RawData.Length);
            }

            StringBuilder summary = new StringBuilder();
            summary.AppendFormat(
                CultureInfo.InvariantCulture,
                "raw=[{0}] -> Left: {1}",
                rawHex,
                LeftVersion);

            if (HasRightVersion)
            {
                summary.AppendFormat(CultureInfo.InvariantCulture, " | Right: {0}", RightVersion);
            }
            else
            {
                summary.Append(" | Right: N/A (3-byte payload)");
            }

            if (IsUnexpectedLength)
            {
                summary.AppendFormat(
                    CultureInfo.InvariantCulture,
                    " [WARN: unexpected length {0}]",
                    RawData.Length);
            }

            return summary.ToString();
        }
    }

    public enum QcyAncMode
    {
        Unknown = 0,
        Anc = 1,
        Transparency = 2,
        Off = 3
    }

    public sealed class QcyAncState
    {
        public QcyAncMode TopLevelMode { get; private set; }
        public byte ModeByte { get; private set; }
        public byte SubSceneByte { get; private set; }
        public byte NoiseValueByte { get; private set; }
        public string SceneDescription { get; private set; }
        public string TripletHex { get; private set; }

        private QcyAncState(byte mode, byte subScene, byte noiseValue)
        {
            ModeByte = mode;
            SubSceneByte = subScene;
            NoiseValueByte = noiseValue;
            TripletHex = string.Format(
                CultureInfo.InvariantCulture,
                "{0:X2} {1:X2} {2:X2}",
                mode, subScene, noiseValue);

            if (mode == 0x01)
            {
                TopLevelMode = QcyAncMode.Anc;
                switch (subScene)
                {
                    case 0x05:
                        SceneDescription = "ANC (Adaptive)";
                        break;
                    case 0x01:
                        SceneDescription = string.Format(
                            CultureInfo.InvariantCulture,
                            "ANC (Indoor L{0})",
                            noiseValue + 1);
                        break;
                    case 0x02:
                        SceneDescription = string.Format(
                            CultureInfo.InvariantCulture,
                            "ANC (Commute L{0})",
                            noiseValue + 1);
                        break;
                    case 0x03:
                        SceneDescription = string.Format(
                            CultureInfo.InvariantCulture,
                            "ANC (Noisy L{0})",
                            noiseValue + 1);
                        break;
                    case 0x04:
                        SceneDescription = "ANC (Wind)";
                        break;
                    default:
                        SceneDescription = string.Format(
                            CultureInfo.InvariantCulture,
                            "ANC ({0})",
                            TripletHex);
                        break;
                }
            }
            else if (mode == 0x03)
            {
                TopLevelMode = QcyAncMode.Transparency;
                if (subScene == 0x02)
                {
                    SceneDescription = "Transparency (Vocal)";
                }
                else if (subScene == 0x01)
                {
                    SceneDescription = string.Format(
                        CultureInfo.InvariantCulture,
                        "Transparency (Ambient L{0})",
                        noiseValue);
                }
                else
                {
                    SceneDescription = string.Format(
                        CultureInfo.InvariantCulture,
                        "Transparency ({0})",
                        TripletHex);
                }
            }
            else if (mode == 0x02 && subScene == 0x00 && noiseValue == 0x00)
            {
                TopLevelMode = QcyAncMode.Off;
                SceneDescription = "Off (Normal)";
            }
            else
            {
                TopLevelMode = QcyAncMode.Unknown;
                SceneDescription = string.Format(
                    CultureInfo.InvariantCulture,
                    "Unknown ({0})",
                    TripletHex);
            }
        }

        public static QcyAncState FromTriplet(byte mode, byte subScene, byte noiseValue)
        {
            return new QcyAncState(mode, subScene, noiseValue);
        }

        public static QcyAncState DefaultStateForTopLevelMode(QcyAncMode mode)
        {
            switch (mode)
            {
                case QcyAncMode.Anc:
                    return FromTriplet(0x01, 0x05, 0x00);
                case QcyAncMode.Transparency:
                    return FromTriplet(0x03, 0x02, 0x00);
                case QcyAncMode.Off:
                    return FromTriplet(0x02, 0x00, 0x00);
                case QcyAncMode.Unknown:
                default:
                    return null;
            }
        }

        public static byte[] WriteFrameForTopLevelMode(QcyAncMode mode)
        {
            byte[] triplet = new byte[3];
            switch (mode)
            {
                case QcyAncMode.Anc:
                    triplet[0] = 0x01;
                    triplet[1] = 0x05;
                    triplet[2] = 0x00;
                    break;
                case QcyAncMode.Transparency:
                    triplet[0] = 0x03;
                    triplet[1] = 0x02;
                    triplet[2] = 0x00;
                    break;
                case QcyAncMode.Off:
                    triplet[0] = 0x02;
                    triplet[1] = 0x00;
                    triplet[2] = 0x00;
                    break;
                case QcyAncMode.Unknown:
                default:
                    return null;
            }

            return QcyFrameCodec.Encode(QcyProtocolConstants.OpcodeAncSetting, triplet);
        }

        public static string DisplayNameForTopLevelMode(QcyAncMode mode)
        {
            switch (mode)
            {
                case QcyAncMode.Anc:
                    return "ANC (Adaptive)";
                case QcyAncMode.Transparency:
                    return "Transparency";
                case QcyAncMode.Off:
                    return "Off (Normal)";
                case QcyAncMode.Unknown:
                default:
                    return "Unknown";
            }
        }
    }
}

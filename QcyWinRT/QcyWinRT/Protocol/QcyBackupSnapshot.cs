using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QcyWinRT.Protocol
{
    public sealed class QcyBackupSnapshot
    {
        public string SavedDeviceId { get; private set; }
        public byte[] SavedEqData { get; private set; }
        public string EqTimestamp { get; private set; }
        public byte[] SavedTouchData { get; private set; }
        public string TouchTimestamp { get; private set; }

        public bool HasCompleteBackup
        {
            get
            {
                return SavedEqData != null && SavedEqData.Length > 0 &&
                       SavedTouchData != null && SavedTouchData.Length > 0;
            }
        }

        public bool SaveInitialEqDataIfNeeded(byte[] data, string deviceId, DateTimeOffset timestamp)
        {
            if (data == null || data.Length == 0 || (SavedEqData != null && SavedEqData.Length > 0))
            {
                return false;
            }

            byte[] copy = new byte[data.Length];
            Buffer.BlockCopy(data, 0, copy, 0, data.Length);
            SavedEqData = copy;
            EqTimestamp = FormatIsoTimestamp(timestamp);

            if (!string.IsNullOrEmpty(deviceId) && string.IsNullOrEmpty(SavedDeviceId))
            {
                SavedDeviceId = deviceId;
            }

            return true;
        }

        public bool SaveInitialTouchDataIfNeeded(byte[] data, string deviceId, DateTimeOffset timestamp)
        {
            if (data == null || data.Length == 0 || (SavedTouchData != null && SavedTouchData.Length > 0))
            {
                return false;
            }

            byte[] copy = new byte[data.Length];
            Buffer.BlockCopy(data, 0, copy, 0, data.Length);
            SavedTouchData = copy;
            TouchTimestamp = FormatIsoTimestamp(timestamp);

            if (!string.IsNullOrEmpty(deviceId) && string.IsNullOrEmpty(SavedDeviceId))
            {
                SavedDeviceId = deviceId;
            }

            return true;
        }

        public string ToHumanReadableText()
        {
            StringBuilder text = new StringBuilder();
            text.Append("# QCY MeloBuds Pro Initial Backup\n");
            text.AppendFormat(
                CultureInfo.InvariantCulture,
                "deviceID: {0}\n",
                !string.IsNullOrEmpty(SavedDeviceId) ? SavedDeviceId : "<unknown>");

            text.AppendFormat(
                CultureInfo.InvariantCulture,
                "eq000B_timestamp: {0}\n",
                !string.IsNullOrEmpty(EqTimestamp) ? EqTimestamp : "--");
            text.AppendFormat(
                CultureInfo.InvariantCulture,
                "eq000B_len: {0}\n",
                SavedEqData != null ? SavedEqData.Length : 0);
            text.AppendFormat(
                CultureInfo.InvariantCulture,
                "eq000B_hex: {0}\n",
                SavedEqData != null ? QcyProtocolConstants.ToHexString(SavedEqData) : "--");

            text.AppendFormat(
                CultureInfo.InvariantCulture,
                "touch000D_timestamp: {0}\n",
                !string.IsNullOrEmpty(TouchTimestamp) ? TouchTimestamp : "--");
            text.AppendFormat(
                CultureInfo.InvariantCulture,
                "touch000D_len: {0}\n",
                SavedTouchData != null ? SavedTouchData.Length : 0);
            text.AppendFormat(
                CultureInfo.InvariantCulture,
                "touch000D_hex: {0}\n",
                SavedTouchData != null ? QcyProtocolConstants.ToHexString(SavedTouchData) : "--");

            return text.ToString();
        }

        public string ToJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            AppendJsonProperty(sb, "deviceID", SavedDeviceId, true);
            AppendJsonProperty(sb, "eq000BTimestamp", EqTimestamp, true);
            AppendJsonProperty(
                sb,
                "eq000BHex",
                SavedEqData != null ? QcyProtocolConstants.ToHexString(SavedEqData) : null,
                true);
            AppendJsonProperty(sb, "touch000DTimestamp", TouchTimestamp, true);
            AppendJsonProperty(
                sb,
                "touch000DHex",
                SavedTouchData != null ? QcyProtocolConstants.ToHexString(SavedTouchData) : null,
                false);
            sb.Append("}\n");
            return sb.ToString();
        }

        public static QcyBackupSnapshot FromJson(string json)
        {
            QcyBackupSnapshot snapshot = new QcyBackupSnapshot();
            if (string.IsNullOrWhiteSpace(json))
            {
                return snapshot;
            }

            Dictionary<string, string> fields = ParseFlatJsonObject(json);

            string deviceId;
            if (fields.TryGetValue("deviceID", out deviceId) && !string.IsNullOrEmpty(deviceId))
            {
                snapshot.SavedDeviceId = deviceId;
            }

            string eqTs;
            if (fields.TryGetValue("eq000BTimestamp", out eqTs) && !string.IsNullOrEmpty(eqTs))
            {
                snapshot.EqTimestamp = eqTs;
            }

            string eqHex;
            if (fields.TryGetValue("eq000BHex", out eqHex) && !string.IsNullOrEmpty(eqHex))
            {
                try
                {
                    byte[] parsed = QcyProtocolConstants.FromHexString(eqHex);
                    if (parsed.Length > 0)
                    {
                        snapshot.SavedEqData = parsed;
                    }
                }
                catch (FormatException)
                {
                }
            }

            string touchTs;
            if (fields.TryGetValue("touch000DTimestamp", out touchTs) && !string.IsNullOrEmpty(touchTs))
            {
                snapshot.TouchTimestamp = touchTs;
            }

            string touchHex;
            if (fields.TryGetValue("touch000DHex", out touchHex) && !string.IsNullOrEmpty(touchHex))
            {
                try
                {
                    byte[] parsed = QcyProtocolConstants.FromHexString(touchHex);
                    if (parsed.Length > 0)
                    {
                        snapshot.SavedTouchData = parsed;
                    }
                }
                catch (FormatException)
                {
                }
            }

            return snapshot;
        }

        private static string FormatIsoTimestamp(DateTimeOffset timestamp)
        {
            return timestamp.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        }

        private static void AppendJsonProperty(StringBuilder sb, string key, string value, bool trailingComma)
        {
            sb.Append("  \"");
            sb.Append(EscapeJsonString(key));
            sb.Append("\": ");
            if (value == null)
            {
                sb.Append("null");
            }
            else
            {
                sb.Append('"');
                sb.Append(EscapeJsonString(value));
                sb.Append('"');
            }
            if (trailingComma)
            {
                sb.Append(',');
            }
            sb.Append('\n');
        }

        private static string EscapeJsonString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (c < 0x20)
                        {
                            sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:X4}", (int)c);
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        private static Dictionary<string, string> ParseFlatJsonObject(string json)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
            int index = 0;
            SkipWhitespace(json, ref index);
            if (index >= json.Length || json[index] != '{')
            {
                return result;
            }
            index++;

            while (index < json.Length)
            {
                SkipWhitespace(json, ref index);
                if (index >= json.Length || json[index] == '}')
                {
                    break;
                }

                if (json[index] == ',')
                {
                    index++;
                    continue;
                }

                if (json[index] != '"')
                {
                    break;
                }

                string key = ReadJsonString(json, ref index);
                SkipWhitespace(json, ref index);
                if (index >= json.Length || json[index] != ':')
                {
                    break;
                }
                index++;
                SkipWhitespace(json, ref index);

                if (index >= json.Length)
                {
                    break;
                }

                if (json[index] == '"')
                {
                    string val = ReadJsonString(json, ref index);
                    result[key] = val;
                }
                else if (json.IndexOf("null", index, StringComparison.Ordinal) == index)
                {
                    result[key] = null;
                    index += 4;
                }
                else
                {
                    // Skip unsupported scalar token up to comma or closing brace
                    while (index < json.Length && json[index] != ',' && json[index] != '}')
                    {
                        index++;
                    }
                }
            }

            return result;
        }

        private static void SkipWhitespace(string json, ref int index)
        {
            while (index < json.Length && char.IsWhiteSpace(json[index]))
            {
                index++;
            }
        }

        private static string ReadJsonString(string json, ref int index)
        {
            StringBuilder sb = new StringBuilder();
            index++; // skip opening quote
            while (index < json.Length)
            {
                char c = json[index++];
                if (c == '"')
                {
                    return sb.ToString();
                }
                if (c == '\\' && index < json.Length)
                {
                    char esc = json[index++];
                    switch (esc)
                    {
                        case '"':
                            sb.Append('"');
                            break;
                        case '\\':
                            sb.Append('\\');
                            break;
                        case '/':
                            sb.Append('/');
                            break;
                        case 'b':
                            sb.Append('\b');
                            break;
                        case 'f':
                            sb.Append('\f');
                            break;
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case 'u':
                            if (index + 4 <= json.Length)
                            {
                                string hex = json.Substring(index, 4);
                                ushort code;
                                if (ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                {
                                    sb.Append((char)code);
                                }
                                index += 4;
                            }
                            break;
                        default:
                            sb.Append(esc);
                            break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}

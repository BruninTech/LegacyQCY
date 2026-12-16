using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

namespace QcyWinRT.Protocol
{
    public enum QcyTouchSlot : byte
    {
        LeftSingle = 0x01,
        RightSingle = 0x02,
        LeftDouble = 0x03,
        RightDouble = 0x04,
        LeftTriple = 0x05,
        RightTriple = 0x06
    }

    public enum QcyTouchAction : byte
    {
        None = 0x00,
        PlayPause = 0x01,
        PreviousTrack = 0x02,
        NextTrack = 0x03,
        VoiceAssistant = 0x04,
        VolumeUp = 0x05,
        VolumeDown = 0x06
    }

    public sealed class QcyTouchControlMap
    {
        private readonly Dictionary<byte, byte> slotActions;

        public byte[] RawData { get; private set; }

        private QcyTouchControlMap(byte[] data, Dictionary<byte, byte> parsed)
        {
            RawData = data;
            slotActions = parsed;
        }

        public static QcyTouchControlMap FromData(byte[] data)
        {
            byte[] copy;
            if (data == null || data.Length == 0)
            {
                copy = new byte[0];
            }
            else
            {
                copy = new byte[data.Length];
                Buffer.BlockCopy(data, 0, copy, 0, data.Length);
            }

            Dictionary<byte, byte> parsed = new Dictionary<byte, byte>();
            if (copy.Length >= 2)
            {
                int pairLimit = (copy.Length / 2) * 2;
                for (int i = 0; i < pairLimit; i += 2)
                {
                    byte slot = copy[i];
                    byte action = copy[i + 1];
                    if (QcyTouchControls.IsWritableSlot(slot))
                    {
                        parsed[slot] = action;
                    }
                }
            }

            return new QcyTouchControlMap(copy, parsed);
        }

        public bool HasActionForSlot(QcyTouchSlot slot)
        {
            return slotActions.ContainsKey((byte)slot);
        }

        public byte ActionByteForSlot(QcyTouchSlot slot)
        {
            byte value;
            if (slotActions.TryGetValue((byte)slot, out value))
            {
                return value;
            }
            return 0x00;
        }

        public string DisplayActionForSlot(QcyTouchSlot slot)
        {
            if (!HasActionForSlot(slot))
            {
                return "--";
            }
            return QcyTouchControls.DisplayNameForActionByte(ActionByteForSlot(slot));
        }

        public string DecodedLogSummary()
        {
            string[] shortLabels = new string[] { "L1", "R1", "L2", "R2", "L3", "R3" };
            QcyTouchSlot[] slots = QcyTouchControls.AllWritableSlots();
            List<string> parts = new List<string>();

            for (int idx = 0; idx < slots.Length; idx++)
            {
                QcyTouchSlot slot = slots[idx];
                byte slotByte = (byte)slot;
                string shortLabel = shortLabels[idx];
                if (HasActionForSlot(slot))
                {
                    byte action = ActionByteForSlot(slot);
                    string name = QcyTouchControls.DisplayNameForActionByte(action);
                    parts.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:X2}({1})={2}(0x{3:X2})",
                        slotByte,
                        shortLabel,
                        name,
                        action));
                }
                else
                {
                    parts.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:X2}({1})=missing",
                        slotByte,
                        shortLabel));
                }
            }

            if (RawData.Length >= 2)
            {
                List<string> extra = new List<string>();
                int pairLimit = (RawData.Length / 2) * 2;
                for (int i = 0; i < pairLimit; i += 2)
                {
                    byte slot = RawData[i];
                    byte action = RawData[i + 1];
                    if (slot == 0x07 || slot == 0x08)
                    {
                        extra.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0:X2}=0x{1:X2}",
                            slot,
                            action));
                    }
                }
                if (extra.Count > 0)
                {
                    parts.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "unmapped:[{0}]",
                        string.Join(", ", extra.ToArray())));
                }
            }

            return string.Join(", ", parts.ToArray());
        }
    }

    public static class QcyTouchControls
    {
        public static QcyTouchSlot[] AllWritableSlots()
        {
            return new QcyTouchSlot[]
            {
                QcyTouchSlot.LeftSingle,
                QcyTouchSlot.RightSingle,
                QcyTouchSlot.LeftDouble,
                QcyTouchSlot.RightDouble,
                QcyTouchSlot.LeftTriple,
                QcyTouchSlot.RightTriple
            };
        }

        public static QcyTouchAction[] PickerActions()
        {
            // Strictly 0x00..0x06 only (leaving out 0x07 and 0x0B)
            return new QcyTouchAction[]
            {
                QcyTouchAction.None,
                QcyTouchAction.PlayPause,
                QcyTouchAction.PreviousTrack,
                QcyTouchAction.NextTrack,
                QcyTouchAction.VoiceAssistant,
                QcyTouchAction.VolumeUp,
                QcyTouchAction.VolumeDown
            };
        }

        public static bool IsWritableSlot(byte slot)
        {
            return slot >= (byte)QcyTouchSlot.LeftSingle &&
                   slot <= (byte)QcyTouchSlot.RightTriple;
        }

        public static bool IsAllowedPickerAction(byte action)
        {
            return action <= (byte)QcyTouchAction.VolumeDown;
        }

        public static string DisplayNameForSlot(QcyTouchSlot slot)
        {
            switch (slot)
            {
                case QcyTouchSlot.LeftSingle:
                    return "Left Single Tap";
                case QcyTouchSlot.RightSingle:
                    return "Right Single Tap";
                case QcyTouchSlot.LeftDouble:
                    return "Left Double Tap";
                case QcyTouchSlot.RightDouble:
                    return "Right Double Tap";
                case QcyTouchSlot.LeftTriple:
                    return "Left Triple Tap";
                case QcyTouchSlot.RightTriple:
                    return "Right Triple Tap";
                default:
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Slot 0x{0:X2}",
                        (byte)slot);
            }
        }

        public static string DisplayNameForActionByte(byte actionByte)
        {
            switch (actionByte)
            {
                case (byte)QcyTouchAction.None:
                    return "No action";
                case (byte)QcyTouchAction.PlayPause:
                    return "Play / Pause";
                case (byte)QcyTouchAction.PreviousTrack:
                    return "Previous track";
                case (byte)QcyTouchAction.NextTrack:
                    return "Next track";
                case (byte)QcyTouchAction.VoiceAssistant:
                    return "Voice assistant";
                case (byte)QcyTouchAction.VolumeUp:
                    return "Volume up";
                case (byte)QcyTouchAction.VolumeDown:
                    return "Volume down";
                case 0x07:
                    return "Game mode (0x07)";
                case 0x0B:
                    return "ANC / 0x0B";
                default:
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Unknown (0x{0:X2})",
                        actionByte);
            }
        }

        public static byte[] WritePayloadForSlot(byte slot, byte actionByte)
        {
            if (!IsWritableSlot(slot))
            {
                return null;
            }
            return new byte[] { slot, actionByte };
        }

        public static IList<byte[]> RestorePayloadsFromBackupData(byte[] backupData)
        {
            List<byte[]> payloads = new List<byte[]>();
            if (backupData == null || backupData.Length < 2)
            {
                return new ReadOnlyCollection<byte[]>(payloads);
            }

            QcyTouchControlMap map = QcyTouchControlMap.FromData(backupData);
            QcyTouchSlot[] slots = AllWritableSlots();
            for (int i = 0; i < slots.Length; i++)
            {
                QcyTouchSlot slot = slots[i];
                if (!map.HasActionForSlot(slot))
                {
                    continue;
                }
                byte actionByte = map.ActionByteForSlot(slot);
                byte[] payload = WritePayloadForSlot((byte)slot, actionByte);
                if (payload != null && payload.Length == 2)
                {
                    payloads.Add(payload);
                }
            }

            return new ReadOnlyCollection<byte[]>(payloads);
        }
    }
}

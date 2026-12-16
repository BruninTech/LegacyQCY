using System;
using System.Collections.Generic;
using System.Globalization;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace QcyWinRT.Services
{
    public sealed class QcyCharacteristicInfo
    {
        public string UuidDisplay { get; private set; }
        public string PropertiesDisplay { get; private set; }
        public string RoleLabel { get; private set; }

        public QcyCharacteristicInfo(string uuidDisplay, string propertiesDisplay, string roleLabel)
        {
            UuidDisplay = uuidDisplay ?? string.Empty;
            PropertiesDisplay = propertiesDisplay ?? string.Empty;
            RoleLabel = roleLabel ?? string.Empty;
        }

        public static string FormatProperties(GattCharacteristicProperties properties)
        {
            List<string> flags = new List<string>();
            if ((properties & GattCharacteristicProperties.Broadcast) != 0)
            {
                flags.Add("Broadcast");
            }
            if ((properties & GattCharacteristicProperties.Read) != 0)
            {
                flags.Add("Read");
            }
            if ((properties & GattCharacteristicProperties.WriteWithoutResponse) != 0)
            {
                flags.Add("WriteNoResp");
            }
            if ((properties & GattCharacteristicProperties.Write) != 0)
            {
                flags.Add("Write");
            }
            if ((properties & GattCharacteristicProperties.Notify) != 0)
            {
                flags.Add("Notify");
            }
            if ((properties & GattCharacteristicProperties.Indicate) != 0)
            {
                flags.Add("Indicate");
            }
            if ((properties & GattCharacteristicProperties.AuthenticatedSignedWrites) != 0)
            {
                flags.Add("AuthSignedWrite");
            }
            if ((properties & GattCharacteristicProperties.ExtendedProperties) != 0)
            {
                flags.Add("ExtProps");
            }
            if ((properties & GattCharacteristicProperties.ReliableWrites) != 0)
            {
                flags.Add("ReliableWrite");
            }
            if ((properties & GattCharacteristicProperties.WritableAuxiliaries) != 0)
            {
                flags.Add("WritableAux");
            }

            string joined = flags.Count > 0 ? string.Join(", ", flags.ToArray()) : "None";
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} (0x{1:X2})",
                joined,
                (uint)properties);
        }
    }
}

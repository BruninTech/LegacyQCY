using System;
using System.Globalization;

namespace QcyWinRT.Services
{
    public sealed class QcyPairedDevice
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public string ServiceShortCode { get; private set; }
        public bool IsPrimaryA001 { get; private set; }
        public string DisplaySubtitle { get; private set; }

        public QcyPairedDevice(string id, string name, string serviceShortCode, bool isPrimaryA001)
        {
            Id = id ?? string.Empty;
            Name = !string.IsNullOrWhiteSpace(name) ? name : "QCY Device";
            ServiceShortCode = serviceShortCode ?? string.Empty;
            IsPrimaryA001 = isPrimaryA001;
            DisplaySubtitle = string.Format(
                CultureInfo.InvariantCulture,
                "Paired BLE GATT Service {0} | {1}",
                ServiceShortCode,
                Id);
        }
    }
}

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QcyWinRT.Protocol;
using Windows.Storage;

namespace QcyWinRT.Services
{
    public sealed class QcyBackupStore
    {
        public const string JsonFileName = "qcy-backup.json";
        public const string TextFileName = "qcy-backup.txt";

        private readonly SemaphoreSlim ioLock = new SemaphoreSlim(1, 1);
        private QcyBackupSnapshot snapshot = new QcyBackupSnapshot();
        private bool isLoaded;

        public byte[] SavedEqData
        {
            get { return snapshot.SavedEqData; }
        }

        public byte[] SavedTouchData
        {
            get { return snapshot.SavedTouchData; }
        }

        public string SavedDeviceId
        {
            get { return snapshot.SavedDeviceId; }
        }

        public bool HasCompleteBackup
        {
            get { return snapshot.HasCompleteBackup; }
        }

        public string JsonFilePath
        {
            get { return Path.Combine(ApplicationData.Current.LocalFolder.Path, JsonFileName); }
        }

        public string TextFilePath
        {
            get { return Path.Combine(ApplicationData.Current.LocalFolder.Path, TextFileName); }
        }

        public async Task LoadAsync()
        {
            await ioLock.WaitAsync();
            try
            {
                if (isLoaded)
                {
                    return;
                }

                StorageFolder folder = ApplicationData.Current.LocalFolder;
                try
                {
                    StorageFile file = await folder.GetFileAsync(JsonFileName);
                    string json = await FileIO.ReadTextAsync(file);
                    snapshot = QcyBackupSnapshot.FromJson(json);
                }
                catch (FileNotFoundException)
                {
                    snapshot = new QcyBackupSnapshot();
                }

                isLoaded = true;
            }
            finally
            {
                ioLock.Release();
            }
        }

        public async Task<bool> SaveInitialEqDataIfNeededAsync(byte[] data, string deviceId)
        {
            await ioLock.WaitAsync();
            try
            {
                if (!snapshot.SaveInitialEqDataIfNeeded(data, deviceId, DateTimeOffset.Now))
                {
                    return false;
                }

                await WriteFilesInternalAsync();
                return true;
            }
            finally
            {
                ioLock.Release();
            }
        }

        public async Task<bool> SaveInitialTouchDataIfNeededAsync(byte[] data, string deviceId)
        {
            await ioLock.WaitAsync();
            try
            {
                if (!snapshot.SaveInitialTouchDataIfNeeded(data, deviceId, DateTimeOffset.Now))
                {
                    return false;
                }

                await WriteFilesInternalAsync();
                return true;
            }
            finally
            {
                ioLock.Release();
            }
        }

        private async Task WriteFilesInternalAsync()
        {
            StorageFolder folder = ApplicationData.Current.LocalFolder;

            StorageFile jsonFile = await folder.CreateFileAsync(
                JsonFileName,
                CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteTextAsync(jsonFile, snapshot.ToJson());

            StorageFile textFile = await folder.CreateFileAsync(
                TextFileName,
                CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteTextAsync(textFile, snapshot.ToHumanReadableText());
        }
    }
}

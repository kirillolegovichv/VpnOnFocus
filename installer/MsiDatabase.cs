using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace VpnOnFocus.Installer
{
    public sealed class MsiDatabase : IDisposable
    {
        private uint _handle;

        public MsiDatabase(string path)
        {
            Check(MsiOpenDatabaseW(path, new IntPtr(3), out _handle), "Create MSI");
        }

        public void Import(string directory, string file)
        {
            Check(MsiDatabaseImportW(_handle, directory, file), "Import " + file);
        }

        public void AddCabinet(string name, string path)
        {
            const string sql = "INSERT INTO `_Streams` (`Name`, `Data`) VALUES (?, ?)";
            uint view;
            Check(MsiDatabaseOpenViewW(_handle, sql, out view), "Open cabinet stream");
            var record = MsiCreateRecord(2);
            try
            {
                Check(MsiRecordSetStringW(record, 1, name), "Set cabinet name");
                Check(MsiRecordSetStreamW(record, 2, path), "Read cabinet");
                Check(MsiViewExecute(view, record), "Embed cabinet");
            }
            finally
            {
                MsiCloseHandle(record);
                MsiCloseHandle(view);
            }
        }

        public void SetSummary(string packageCode)
        {
            uint summary;
            Check(MsiGetSummaryInformationW(_handle, null, 10, out summary), "Open MSI summary");
            try
            {
                SetSummaryValue(summary, 1, 2, 1252, null);
                SetSummaryValue(summary, 2, 30, 0, "Installation Database");
                SetSummaryValue(summary, 3, 30, 0, "VpnOnFocus");
                SetSummaryValue(summary, 4, 30, 0, "VpnOnFocus");
                SetSummaryValue(summary, 7, 30, 0, "x64;1033");
                SetSummaryValue(summary, 9, 30, 0, packageCode);
                SetSummaryValue(summary, 14, 3, 500, null);
                // Compressed cabinet and per-user installation without elevation.
                SetSummaryValue(summary, 15, 3, 10, null);
                Check(MsiSummaryInfoPersist(summary), "Save MSI summary");
            }
            finally
            {
                MsiCloseHandle(summary);
            }
        }

        public void Commit()
        {
            Check(MsiDatabaseCommit(_handle), "Commit MSI");
        }

        public void Dispose()
        {
            if (_handle == 0)
                return;

            MsiCloseHandle(_handle);
            _handle = 0;
        }

        private static void SetSummaryValue(uint summary, uint property, uint type, int number, string text)
        {
            Check(MsiSummaryInfoSetPropertyW(summary, property, type, number, IntPtr.Zero, text), "Set MSI summary");
        }

        private static void Check(uint result, string operation)
        {
            if (result != 0)
                throw new Win32Exception((int)result, operation + " failed (Windows Installer error " + result + ").");
        }

        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern uint MsiOpenDatabaseW(string path, IntPtr mode, out uint database);

        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern uint MsiDatabaseImportW(uint database, string directory, string file);

        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern uint MsiDatabaseOpenViewW(uint database, string query, out uint view);

        [DllImport("msi.dll", ExactSpelling = true)]
        private static extern uint MsiCreateRecord(uint fieldCount);

        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern uint MsiRecordSetStringW(uint record, uint field, string value);

        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern uint MsiRecordSetStreamW(uint record, uint field, string path);

        [DllImport("msi.dll", ExactSpelling = true)]
        private static extern uint MsiViewExecute(uint view, uint record);

        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern uint MsiGetSummaryInformationW(uint database, string path, uint updates, out uint summary);

        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern uint MsiSummaryInfoSetPropertyW(uint summary, uint property, uint type, int number, IntPtr time, string text);

        [DllImport("msi.dll", ExactSpelling = true)]
        private static extern uint MsiSummaryInfoPersist(uint summary);

        [DllImport("msi.dll", ExactSpelling = true)]
        private static extern uint MsiDatabaseCommit(uint database);

        [DllImport("msi.dll", ExactSpelling = true)]
        private static extern uint MsiCloseHandle(uint handle);
    }
}

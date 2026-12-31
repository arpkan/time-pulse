using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TimePulse
{
    /// <summary>
    /// Result of asking Windows about, or changing, the packaged "start with Windows" task.
    /// Values 0-4 match Windows.ApplicationModel.StartupTaskState.
    /// </summary>
    public enum PackagedStartupState
    {
        Unavailable = -1,
        Disabled = 0,
        DisabledByUser = 1,
        Enabled = 2,
        DisabledByPolicy = 3,
        EnabledByPolicy = 4
    }

    /// <summary>
    /// The few things that differ when TimePulse runs from its MSIX (Microsoft Store) package:
    /// where files may be written, and how "Start with Windows" is registered.
    /// The portable exe and the SnapDeck module have no package identity, so nothing here applies to them.
    /// </summary>
    public static class PackagedApp
    {
        // Must match TaskId in packaging/AppxManifest.template.xml.
        public const string StartupTaskId = "TimePulseStartup";

        private const int ErrorSuccess = 0;
        private const int ErrorInsufficientBuffer = 122;
        private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

        private static readonly Lazy<string?> LazyFamilyName = new Lazy<string?>(ReadFamilyName);

        public static string? FamilyName => LazyFamilyName.Value;

        public static bool IsPackaged => !string.IsNullOrEmpty(FamilyName);

        /// <summary>The package's own LocalState folder. Windows deletes it when the app is uninstalled.</summary>
        public static string LocalStateDirFor(string familyName) => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", familyName, "LocalState");

        private static string? ReadFamilyName()
        {
            try
            {
                uint length = 0;
                if (GetCurrentPackageFamilyName(ref length, null) != ErrorInsufficientBuffer || length == 0)
                    return null;
                var name = new StringBuilder((int)length);
                return GetCurrentPackageFamilyName(ref length, name) == ErrorSuccess ? name.ToString() : null;
            }
            catch
            {
                return null;
            }
        }

        public static PackagedStartupState GetStartupState() => WithStartupTask(ReadState);

        /// <summary>
        /// Turns the startup task on or off and returns the state Windows ended up with. If the user switched it
        /// off in Windows Settings or Task Manager, Windows keeps it off and this returns DisabledByUser.
        /// </summary>
        public static PackagedStartupState SetStartupEnabled(bool enable) => WithStartupTask(task =>
        {
            if (!enable)
            {
                task.Disable();
                return ReadState(task);
            }

            task.RequestEnableAsync(out var operation);
            try
            {
                WaitForCompletion(operation);
                operation.GetResults(out int state);
                return (PackagedStartupState)state;
            }
            finally
            {
                Marshal.ReleaseComObject(operation);
            }
        });

        private static PackagedStartupState ReadState(IStartupTask task)
        {
            task.GetState(out int state);
            return (PackagedStartupState)state;
        }

        // Runs on a thread-pool (MTA) thread so the wait can never block a COM call back into the UI thread.
        private static PackagedStartupState WithStartupTask(Func<IStartupTask, PackagedStartupState> action)
        {
            if (!IsPackaged) return PackagedStartupState.Unavailable;
            try
            {
                var work = Task.Run(() =>
                {
                    IStartupTaskStatics? statics = null;
                    IStartupTaskOperation? operation = null;
                    IStartupTask? task = null;
                    try
                    {
                        statics = GetStartupTaskStatics();
                        Marshal.ThrowExceptionForHR(WindowsCreateString(StartupTaskId, StartupTaskId.Length, out IntPtr id));
                        try { statics.GetAsync(id, out operation); }
                        finally { WindowsDeleteString(id); }
                        WaitForCompletion(operation);
                        operation.GetResults(out task);
                        return action(task);
                    }
                    finally
                    {
                        if (task != null) Marshal.ReleaseComObject(task);
                        if (operation != null) Marshal.ReleaseComObject(operation);
                        if (statics != null) Marshal.ReleaseComObject(statics);
                    }
                });
                return work.Wait(CallTimeout + CallTimeout) ? work.Result : PackagedStartupState.Unavailable;
            }
            catch
            {
                return PackagedStartupState.Unavailable;
            }
        }

        private static IStartupTaskStatics GetStartupTaskStatics()
        {
            const string className = "Windows.ApplicationModel.StartupTask";
            Marshal.ThrowExceptionForHR(WindowsCreateString(className, className.Length, out IntPtr name));
            try
            {
                Guid iid = typeof(IStartupTaskStatics).GUID;
                Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, ref iid, out IntPtr factory));
                try { return (IStartupTaskStatics)Marshal.GetObjectForIUnknown(factory); }
                finally { Marshal.Release(factory); }
            }
            finally
            {
                WindowsDeleteString(name);
            }
        }

        private static void WaitForCompletion(object operation)
        {
            const int started = 0;
            const int completed = 1;
            var info = (IAsyncInfo)operation;
            long deadline = Environment.TickCount64 + (long)CallTimeout.TotalMilliseconds;
            int status;
            while (true)
            {
                info.GetStatus(out status);
                if (status != started) break;
                if (Environment.TickCount64 > deadline) throw new TimeoutException();
                Thread.Sleep(5);
            }
            if (status != completed) throw new InvalidOperationException("Startup task call did not complete.");
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetCurrentPackageFamilyName(ref uint length, StringBuilder? name);

        [DllImport("combase.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int WindowsCreateString(string source, int length, out IntPtr hstring);

        [DllImport("combase.dll", ExactSpelling = true)]
        private static extern int WindowsDeleteString(IntPtr hstring);

        [DllImport("combase.dll", ExactSpelling = true)]
        private static extern int RoGetActivationFactory(IntPtr className, ref Guid iid, out IntPtr factory);

        // .NET 8 has no built-in WinRT marshalling, so each interface starts with the three IInspectable slots.
        // IDs and method order are from windows.applicationmodel.idl in the Windows SDK.

        [ComImport, Guid("EE5B60BD-A148-41A7-B26E-E8B88A1E62F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IStartupTaskStatics
        {
            void GetIids(out int count, out IntPtr iids);
            void GetRuntimeClassName(out IntPtr name);
            void GetTrustLevel(out int level);
            void GetForCurrentPackageAsync(out IntPtr operation);
            void GetAsync(IntPtr taskId, out IStartupTaskOperation operation);
        }

        [ComImport, Guid("F75C23C8-B5F2-4F6C-88DD-36CB1D599D17"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IStartupTask
        {
            void GetIids(out int count, out IntPtr iids);
            void GetRuntimeClassName(out IntPtr name);
            void GetTrustLevel(out int level);
            void RequestEnableAsync(out IStartupTaskStateOperation operation);
            void Disable();
            void GetState(out int state);
            void GetTaskId(out IntPtr taskId);
        }

        // IAsyncOperation<StartupTask>
        [ComImport, Guid("CBEC7A4E-A046-5330-873D-0FCE228792FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IStartupTaskOperation
        {
            void GetIids(out int count, out IntPtr iids);
            void GetRuntimeClassName(out IntPtr name);
            void GetTrustLevel(out int level);
            void SetCompleted(IntPtr handler);
            void GetCompleted(out IntPtr handler);
            void GetResults(out IStartupTask task);
        }

        // IAsyncOperation<StartupTaskState>
        [ComImport, Guid("5239A934-80E2-518F-B819-1F316F379A3F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IStartupTaskStateOperation
        {
            void GetIids(out int count, out IntPtr iids);
            void GetRuntimeClassName(out IntPtr name);
            void GetTrustLevel(out int level);
            void SetCompleted(IntPtr handler);
            void GetCompleted(out IntPtr handler);
            void GetResults(out int state);
        }

        [ComImport, Guid("00000036-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAsyncInfo
        {
            void GetIids(out int count, out IntPtr iids);
            void GetRuntimeClassName(out IntPtr name);
            void GetTrustLevel(out int level);
            void GetId(out uint id);
            void GetStatus(out int status);
            void GetErrorCode(out int errorCode);
            void Cancel();
            void Close();
        }
    }
}

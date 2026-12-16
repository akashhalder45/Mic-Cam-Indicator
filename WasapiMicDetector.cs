using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WpfApp1
{
    public static class WasapiMicDetector
    {
        private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        private enum AudioSessionState { Inactive = 0, Active = 1, Expired = 2 }
        private const int DEVICE_STATE_ACTIVE = 0x00000001;

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            int GetCount(out int pcDevices);
            int Item(int nDevice, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate([MarshalAs(UnmanagedType.LPStruct)] Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            int GetAudioSessionControl(IntPtr AudioSessionGuid, int StreamFlags, out IntPtr SessionControl);
            int GetSimpleAudioVolume(IntPtr AudioSessionGuid, int StreamFlags, out IntPtr AudioVolume);
            int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            int GetCount(out int SessionCount);
            int GetSession(int SessionCount, out IAudioSessionControl Session);
        }

        [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            int GetState(out AudioSessionState pRetVal);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            // IAudioSessionControl methods
            int GetState(out AudioSessionState pRetVal);
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, [MarshalAs(UnmanagedType.LPStruct)] Guid EventContext);
            int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, [MarshalAs(UnmanagedType.LPStruct)] Guid EventContext);
            int GetGroupingParam(out Guid pRetVal);
            int SetGroupingParam([MarshalAs(UnmanagedType.LPStruct)] Guid Override, [MarshalAs(UnmanagedType.LPStruct)] Guid EventContext);
            int RegisterAudioSessionNotification(IntPtr NewNotifications);
            int UnregisterAudioSessionNotification(IntPtr NewNotifications);

            // IAudioSessionControl2 methods
            int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int GetProcessId(out uint pRetVal);
        }

        public static (bool InUse, string? ExePath) GetMicrophoneUsage()
        {
            IMMDeviceEnumerator? enumerator = null;
            IMMDeviceCollection? collection = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                if (enumerator.EnumAudioEndpoints(EDataFlow.eCapture, DEVICE_STATE_ACTIVE, out collection) != 0 || collection == null)
                    return (false, null);

                collection.GetCount(out int deviceCount);
                Guid iidSessionManager2 = typeof(IAudioSessionManager2).GUID;

                for (int d = 0; d < deviceCount; d++)
                {
                    IMMDevice? device = null;
                    IAudioSessionManager2? sessionManager = null;
                    IAudioSessionEnumerator? sessionEnum = null;

                    try
                    {
                        if (collection.Item(d, out device) != 0 || device == null)
                            continue;

                        if (device.Activate(iidSessionManager2, 0, IntPtr.Zero, out object mgrObj) != 0 || mgrObj is not IAudioSessionManager2 mgr)
                            continue;

                        sessionManager = mgr;
                        if (sessionManager.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null)
                            continue;

                        sessionEnum.GetCount(out int count);
                        for (int i = 0; i < count; i++)
                        {
                            IAudioSessionControl? session = null;
                            try
                            {
                                if (sessionEnum.GetSession(i, out session) == 0 && session != null)
                                {
                                    if (session.GetState(out AudioSessionState state) == 0 && state == AudioSessionState.Active)
                                    {
                                        string? exePath = null;
                                        if (session is IAudioSessionControl2 session2 && session2.GetProcessId(out uint pid) == 0 && pid > 0)
                                        {
                                            try
                                            {
                                                using var proc = Process.GetProcessById((int)pid);
                                                exePath = proc.MainModule?.FileName;
                                            }
                                            catch
                                            {
                                                // Ignore access denied / exited process
                                            }
                                        }

                                        return (true, exePath);
                                    }
                                }
                            }
                            finally
                            {
                                if (session != null) Marshal.ReleaseComObject(session);
                            }
                        }
                    }
                    finally
                    {
                        if (sessionEnum != null) Marshal.ReleaseComObject(sessionEnum);
                        if (sessionManager != null) Marshal.ReleaseComObject(sessionManager);
                        if (device != null) Marshal.ReleaseComObject(device);
                    }
                }
            }
            catch
            {
                // Ignore COM errors
            }
            finally
            {
                if (collection != null) Marshal.ReleaseComObject(collection);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }

            return (false, null);
        }
    }
}

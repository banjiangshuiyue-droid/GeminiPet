using System;
using System.Runtime.InteropServices;

namespace GeminiPet.Platform
{
    /// <summary>
    /// Reads Windows system master playback audio peak (0.0..1.0) via WASAPI COM IAudioMeterInformation.
    /// Supports automatic hot-swapping when the user switches default playback devices (e.g. Bluetooth headphones).
    /// Zero external packages, zero microphone permissions needed.
    /// </summary>
    public class AudioReactor : IDisposable
    {
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [ComImport]
        [Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMNotificationClient
        {
            [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, uint newState);
            [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
            [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
            [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string defaultDeviceId);
            [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, PropertyKey key);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid fmtid;
            public int pid;
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IntPtr ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient pClient);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient pClient);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport]
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            [PreserveSig]
            int GetPeakValue(out float pfPeak);
        }

        private sealed class EndpointNotificationClient : IMMNotificationClient
        {
            private readonly AudioReactor _owner;
            public EndpointNotificationClient(AudioReactor owner) => _owner = owner;

            public int OnDeviceStateChanged(string deviceId, uint newState)
            {
                _owner.MarkDeviceDirty();
                return 0;
            }

            public int OnDeviceAdded(string pwstrDeviceId) => 0;

            public int OnDeviceRemoved(string deviceId)
            {
                _owner.MarkDeviceDirty();
                return 0;
            }

            public int OnDefaultDeviceChanged(int flow, int role, string defaultDeviceId)
            {
                // eRender = 0, eConsole = 0 or eMultimedia = 1
                if (flow == 0 && (role == 0 || role == 1))
                {
                    _owner.MarkDeviceDirty();
                }
                return 0;
            }

            public int OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) => 0;
        }

        private IMMDeviceEnumerator? _enumerator;
        private EndpointNotificationClient? _notifyClient;
        private IAudioMeterInformation? _meter;
        private volatile bool _deviceDirty;
        private double _activeSeconds;
        private double _quietSeconds;
        private double _retryCooldown;

        public float CurrentPeak { get; private set; }
        public bool IsMusicPlaying { get; private set; }

        public AudioReactor()
        {
            InitEnumeratorAndMeter();
        }

        private void MarkDeviceDirty()
        {
            _deviceDirty = true;
        }

        private void InitEnumeratorAndMeter()
        {
            try
            {
                _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                _notifyClient = new EndpointNotificationClient(this);
                _enumerator.RegisterEndpointNotificationCallback(_notifyClient);
                BindDefaultMeter();
            }
            catch
            {
                _meter = null;
            }
        }

        private void BindDefaultMeter()
        {
            ReleaseMeter();
            if (_enumerator == null) return;

            try
            {
                // eRender = 0, eMultimedia = 1
                if (_enumerator.GetDefaultAudioEndpoint(0, 1, out IMMDevice device) == 0 && device != null)
                {
                    try
                    {
                        Guid iid = typeof(IAudioMeterInformation).GUID;
                        if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out object obj) == 0)
                        {
                            _meter = obj as IAudioMeterInformation;
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }
                _deviceDirty = false;
            }
            catch
            {
                _meter = null;
            }
        }

        private void ReleaseMeter()
        {
            if (_meter != null)
            {
                try { Marshal.ReleaseComObject(_meter); } catch { }
                _meter = null;
            }
        }

        public void Update(double dt)
        {
            if (_deviceDirty)
            {
                BindDefaultMeter();
            }

            if (_meter == null)
            {
                CurrentPeak = 0f;
                IsMusicPlaying = false;
                _retryCooldown -= dt;
                if (_retryCooldown <= 0)
                {
                    _retryCooldown = 3.0;
                    BindDefaultMeter();
                }
                return;
            }

            try
            {
                if (_meter.GetPeakValue(out float peak) == 0)
                {
                    CurrentPeak = peak;
                    if (peak > 0.025f)
                    {
                        _activeSeconds += dt;
                        _quietSeconds = 0.0;
                        if (_activeSeconds >= 1.8) IsMusicPlaying = true;
                    }
                    else
                    {
                        _quietSeconds += dt;
                        if (_quietSeconds >= 2.5)
                        {
                            _activeSeconds = 0.0;
                            IsMusicPlaying = false;
                        }
                    }
                }
                else
                {
                    _deviceDirty = true;
                }
            }
            catch
            {
                CurrentPeak = 0f;
                IsMusicPlaying = false;
                _deviceDirty = true;
            }
        }

        public void Dispose()
        {
            ReleaseMeter();
            if (_enumerator != null)
            {
                if (_notifyClient != null)
                {
                    try { _enumerator.UnregisterEndpointNotificationCallback(_notifyClient); } catch { }
                    _notifyClient = null;
                }
                try { Marshal.ReleaseComObject(_enumerator); } catch { }
                _enumerator = null;
            }
        }
    }
}

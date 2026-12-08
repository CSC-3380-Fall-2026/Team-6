#nullable enable

using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// =============================================================================
// WiimoteBluetoothPairer.cs — Automatic Windows Bluetooth Discovery & Connect
// =============================================================================
// Why this file exists: 
//   I had to make this in order to bypass windows requiring a 'pin' for the wiimote. The other option was to use legacy bluetooth settings, which would be external from the game. This helper talks directly to
//   Windows' native Bluetooth library (bthprops.cpl) using a two-pass strategy:
//FOLLOWING THE 'PASS' markers will make it easier to understand what each section of code is doing.
//     - Pass 1 (Cleanup): Removes stale, unauthenticated "remembered" Wii
//       Remote entries from past sessions that can block a fresh connection,
//       while leaving permanent pairings (fAuthenticated == true) untouched.
//     - Pass 2 (Connect): Runs a live Bluetooth check for a blinking
//       Wii Remote and enables its HID service directly
// =============================================================================

/// <summary>
/// Discovers and connects Wii Remotes via the Windows Bluetooth API without requiring DevicePairingWizard.
/// </summary>
public static class WiimoteBluetoothPairer
{
    // [Shared - Pass 1 & Pass 2] Windows Bluetooth APIs store device names in fixed 248-character UTF-16 buffers.
    // 248 is not an arbitrary number, it is the max amount of bytes/characters a device name can hold in BluetoothDeviceInfo.
    private const int BluetoothMaxNameSize = 248;

    // [Pass 2] Each Bluetooth inquiry unit is 1.28 seconds, so a multiplier of 4 gives
    // a ~5.12-second scan window. This is long enough to catch blinking remotes and
    // let Windows resolve their shenanigans with names.
    private const byte InquiryTimeoutMultiplier = 4;

    // [Pass 2] Win32 ERROR_SUCCESS return code from BluetoothSetServiceState.
    private const uint ErrorSuccess = 0;

    // [Pass 2] Flag passed to BluetoothSetServiceState to turn on a device's service driver.
    private const uint BluetoothServiceEnable = 0x00000001;

    // [Shared - Pass 1 & Pass 2] Bluetooth "Class of Device" (CoD) hardware category for a Peripheral/Gamepad.
    // Wii Remotes advertise 0x002504.
    private const uint WiimoteClassOfDevice = 0x002504;

    // [Shared - Pass 1 & Pass 2] Mask covering the 24-bit Class of Device field (ignoring any upper bits).
    private const uint ClassOfDeviceMask = 0x00FFFFFF;

    // [Pass 2] Number of times to retry enabling the HID service if the Bluetooth stack is still initializing.
    private const int MaxServiceEnableAttempts = 2;

    // [Pass 2] Delay between HID service enable attempts (in milliseconds).
    private const int ServiceRetryDelayMs = 400;

    // [Pass 2] Standard Bluetooth SIG UUID for the Human Interface Device (HID) profile.
    // Enabling this service tells Windows to load the HID driver so HidSharp
    // can talk to the Wii Remote just like a plugged-in USB controller.
    // So this literally tells windows "yo this is a controller, it is meant to be used like a controller."
    private static readonly Guid HidServiceGuid = new("00001124-0000-1000-8000-00805F9B34FB");

    // [Shared - Pass 1 & Pass 2] Official Wii Remotes (and Wii Remote Plus) broadcast names starting with
    // "Nintendo RVL-CNT-01".
    private const string WiimoteNamePrefix = "Nintendo RVL-CNT-01";

    /// <summary>
    /// [Setup] Scans for an actively discoverable Wii Remote and connects it via the Windows HID service
    /// by running Pass 1 (cleanup) and Pass 2 (live inquiry + HID connect) on a background thread.
    /// </summary>
    public static Task<bool> TryAutoConnectAsync(
        CancellationToken cancellationToken = default,
        Action<string>? log = null)
    {
        // Task.Run is mandatory here: BluetoothFindFirstDevice with fIssueInquiry = true
        // blocks for ~5 seconds while the radio listens for devices, which would
        // freeze Godot's main thread and window if called directly.
        return Task.Run(() => ScanAndConnect(cancellationToken, log), cancellationToken);
    }

    /// <summary>
    /// [Setup] Enumerates all local Windows Bluetooth radios and runs Pass 1 + Pass 2 on each radio
    /// until a Wii Remote is connected.
    /// </summary>
    private static bool ScanAndConnect(CancellationToken cancellationToken, Action<string>? log)
    {
        // Guard against non-Windows platforms where bthprops.cpl does not exist.
        if (!OperatingSystem.IsWindows())
        {
            log?.Invoke("ScanAndConnect skipped: non-Windows OS.");
            return false;
        }

        log?.Invoke("ScanAndConnect started.");

        // Initialize the Win32 radio search parameters (dwSize is required by Windows).
        BluetoothFindRadioParams radioParams = new()
        {
            dwSize = (uint)Marshal.SizeOf<BluetoothFindRadioParams>()
        };

        // Find the first local Bluetooth radio adapter.
        IntPtr radioFindHandle = BluetoothFindFirstRadio(ref radioParams, out IntPtr radioHandle);
        if (radioFindHandle == IntPtr.Zero)
        {
            int findRadioError = Marshal.GetLastWin32Error();
            log?.Invoke($"BluetoothFindFirstRadio returned null (Win32Error={findRadioError}).");
            return false;
        }

        log?.Invoke("BluetoothFindFirstRadio succeeded.");

        // Walk each local Bluetooth radio. Every handle opened by Win32 must be
        // closed in a finally block (CloseHandle for each radio, BluetoothFindRadioClose
        // for the search enumerator) so Windows kernel handles never leak.
        // This is what the internet told me to do and it seemed wise.
        try
        {
            do
            {
                try
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        log?.Invoke("ScanAndConnect canceled before scanning radio.");
                        return false;
                    }

                    // Run Pass 1 (Cleanup) and Pass 2 (Connect) on this radio.
                    if (TryConnectOnRadio(radioHandle, cancellationToken, log))
                    {
                        return true;
                    }
                }
                finally
                {
                    // Always release the current radio handle before moving to the next radio.
                    CloseHandle(radioHandle);
                }
            }
            while (BluetoothFindNextRadio(radioFindHandle, out radioHandle));
        }
        finally
        {
            // Always close the radio search enumerator handle.
            BluetoothFindRadioClose(radioFindHandle);
        }

        return false;
    }

    /// <summary>
    /// [Pass 1 + Pass 2 Orchestrator] Runs Pass 1 (stale cache cleanup) followed by Pass 2
    /// (live Bluetooth inquiry and HID service activation) on a single radio.
    /// </summary>
    private static bool TryConnectOnRadio(
        IntPtr radioHandle,
        CancellationToken cancellationToken,
        Action<string>? log)
    {
        // Pass 1: Clear any leftover unauthenticated entries before scanning. This makes sure we're grabbing a fresh signal.
        RemoveStaleUnauthenticatedWiimotes(radioHandle, cancellationToken, log);
        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        // Pass 2: Ask the radio to perform a live inquiry scan (fIssueInquiry = true).
        // Include remembered and authenticated entries so already-seen or stale paired remotes stay visible in logs.
        BluetoothDeviceSearchParams inquiryParams = new()
        {
            dwSize = (uint)Marshal.SizeOf<BluetoothDeviceSearchParams>(),
            fReturnAuthenticated = true,
            fReturnRemembered = true,
            fReturnUnknown = true,
            fReturnConnected = false,
            fIssueInquiry = true,
            cTimeoutMultiplier = InquiryTimeoutMultiplier,
            hRadio = radioHandle
        };

        // Pass 2: Prepare the device info struct that Windows will populate for each discovered device.
        BluetoothDeviceInfo deviceInfo = new()
        {
            dwSize = (uint)Marshal.SizeOf<BluetoothDeviceInfo>()
        };

        // Pass 2: Start the live Bluetooth inquiry scan.
        log?.Invoke($"Pass 2: Starting Bluetooth inquiry scan (cTimeoutMultiplier={InquiryTimeoutMultiplier})...");
        IntPtr deviceFindHandle = BluetoothFindFirstDevice(ref inquiryParams, ref deviceInfo);
        if (deviceFindHandle == IntPtr.Zero)
        {
            int findDeviceError = Marshal.GetLastWin32Error();
            log?.Invoke($"Pass 2: BluetoothFindFirstDevice returned null (Win32Error={findDeviceError}).");
            return false;
        }

        try
        {
            do
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }

                // Pass 2: Short Bluetooth inquiries often return a device's MAC address and Class of
                // Device before Windows finishes querying its friendly name. If szName is
                // empty, ask Windows directly via BluetoothGetDeviceInfo to refresh it.
                // This is important because it adds a bit of redundancy. So like if the name doesn't load in time it can just grab the class of device hexadecimal.
                if (string.IsNullOrEmpty(deviceInfo.szName))
                {
                    deviceInfo.dwSize = (uint)Marshal.SizeOf<BluetoothDeviceInfo>();
                    uint refreshResult = BluetoothGetDeviceInfo(radioHandle, ref deviceInfo);
                    int refreshWin32Error = Marshal.GetLastWin32Error();
                    log?.Invoke($"Pass 2: BluetoothGetDeviceInfo(0x{deviceInfo.Address:X12}) returned {refreshResult} (Win32Error={refreshWin32Error}).");
                }

                log?.Invoke($"Pass 2 device: {FormatDeviceSummary(in deviceInfo)}");

                // Pass 2: Ignore non-Wii Remote Bluetooth devices.
                if (!IsWiimoteDevice(in deviceInfo))
                {
                    continue;
                }

                // Pass 2: Skip if Windows already considers this Wii Remote connected.
                if (deviceInfo.fConnected)
                {
                    log?.Invoke($"Pass 2: Skipping Wii Remote 0x{deviceInfo.Address:X12} because fConnected=true.");
                    continue;
                }

                // Pass 2: Never touch remotes that already have a permanent Windows pairing;
                // those reconnect automatically when the player presses any button. EAAASY
                if (deviceInfo.fAuthenticated)
                {
                    log?.Invoke($"Pass 2: Wii Remote 0x{deviceInfo.Address:X12} already has a stored Windows pairing (fAuthenticated=true, fConnected=false); skipping re-pair so permanent pairing stays intact (wake remote with a button or remove it in Windows Bluetooth settings if pairing is stale).");
                    continue;
                }

                // Pass 2: Enable the HID service directly (no PIN prompt).
                log?.Invoke($"Pass 2: Attempting direct HID service connection for 0x{deviceInfo.Address:X12}...");
                if (EnableHidServiceWithRetry(radioHandle, ref deviceInfo, cancellationToken, log))
                {
                    return true;
                }
            }
            while (BluetoothFindNextDevice(deviceFindHandle, ref deviceInfo));
        }
        finally
        {
            // Pass 2: Always close the device search enumerator handle.
            BluetoothFindDeviceClose(deviceFindHandle);
        }

        return false;
    }

    // [Pass 1] Windows caches "remembered" Bluetooth entries from past sessions.
    // For temporary (1+2) Wii Remote connections, those stale cached entries can
    // block a fresh connection on the next launch. We remove entries where
    // fRemembered == true and fAuthenticated == false (temporary sessions only),
    // while preserving fAuthenticated == true entries so permanent pairings stay intact.
    private static void RemoveStaleUnauthenticatedWiimotes(
        IntPtr radioHandle,
        CancellationToken cancellationToken,
        Action<string>? log)
    {
        // Pass 1: fIssueInquiry = false makes this a fast local cache lookup (no radio scan).
        BluetoothDeviceSearchParams cachedParams = new()
        {
            dwSize = (uint)Marshal.SizeOf<BluetoothDeviceSearchParams>(),
            fReturnAuthenticated = false,
            fReturnRemembered = true,
            fReturnUnknown = false,
            fReturnConnected = false,
            fIssueInquiry = false,
            cTimeoutMultiplier = InquiryTimeoutMultiplier,
            hRadio = radioHandle
        };

        // Pass 1: Prepare the device info struct for enumerating cached entries.
        BluetoothDeviceInfo deviceInfo = new()
        {
            dwSize = (uint)Marshal.SizeOf<BluetoothDeviceInfo>()
        };

        // Pass 1: Query Windows' cached remembered devices.
        log?.Invoke("Pass 1: Enumerating cached remembered devices...");
        IntPtr deviceFindHandle = BluetoothFindFirstDevice(ref cachedParams, ref deviceInfo);
        if (deviceFindHandle == IntPtr.Zero)
        {
            int findCachedError = Marshal.GetLastWin32Error();
            log?.Invoke($"Pass 1: BluetoothFindFirstDevice returned null (Win32Error={findCachedError}).");
            return;
        }

        try
        {
            do
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                log?.Invoke($"Pass 1 device: {FormatDeviceSummary(in deviceInfo)}");

                // Pass 1: Only clear unauthenticated, disconnected cached Wii Remote entries
                // so existing permanent SYNC pairings and active connections stay intact.
                if (IsWiimoteDevice(in deviceInfo) && deviceInfo.fRemembered && !deviceInfo.fAuthenticated && !deviceInfo.fConnected)
                {
                    ulong address = deviceInfo.Address;
                    uint removeResult = BluetoothRemoveDevice(ref address);
                    int removeWin32Error = Marshal.GetLastWin32Error();
                    log?.Invoke($"Pass 1: BluetoothRemoveDevice(0x{address:X12}) returned {removeResult} (Win32Error={removeWin32Error}).");
                }
            }
            while (BluetoothFindNextDevice(deviceFindHandle, ref deviceInfo));
        }
        finally
        {
            // Pass 1: Always close the cached device search enumerator handle.
            BluetoothFindDeviceClose(deviceFindHandle);
        }
    }

    // [Pass 2] Tells Windows to load and enable the Bluetooth HID driver for this Wii Remote
    // so HidSharp can see and open it like a normal USB HID controller. Retries
    // briefly in case the Bluetooth stack is still initializing the connection.
    private static bool EnableHidServiceWithRetry(
        IntPtr radioHandle,
        ref BluetoothDeviceInfo deviceInfo,
        CancellationToken cancellationToken,
        Action<string>? log)
    {
        Guid hidGuid = HidServiceGuid;

        for (int attempt = 0; attempt < MaxServiceEnableAttempts; attempt++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            // Pass 2: Ask Windows to enable the HID service on the discovered Wii Remote.
            uint result = BluetoothSetServiceState(radioHandle, ref deviceInfo, ref hidGuid, BluetoothServiceEnable);
            int win32Error = Marshal.GetLastWin32Error();
            log?.Invoke($"EnableHidServiceWithRetry attempt {attempt + 1}/{MaxServiceEnableAttempts}: BluetoothSetServiceState returned {result} (Win32Error={win32Error}).");

            if (result == ErrorSuccess)
            {
                return true;
            }

            // Pass 2: Wait briefly before retrying if another attempt remains (abort early if canceled).
            bool hasMoreAttempts = attempt + 1 < MaxServiceEnableAttempts;
            if (hasMoreAttempts)
            {
                try
                {
                    if (cancellationToken.WaitHandle.WaitOne(ServiceRetryDelayMs))
                    {
                        return false;
                    }
                }
                catch (ObjectDisposedException)
                {
                    return false;
                }
            }
        }

        return false;
    }

    // [Shared - Pass 1 & Pass 2] Identifies a Wii Remote by its broadcasted name prefix
    // or, if the name wasn't resolved yet, by its Bluetooth Class of Device (0x002504).
    private static bool IsWiimoteDevice(in BluetoothDeviceInfo deviceInfo)
    {
        return IsWiimote(deviceInfo.szName)
            || (deviceInfo.ulClassofDevice & ClassOfDeviceMask) == WiimoteClassOfDevice;
    }

    // [Shared - Pass 1 & Pass 2] Checks whether a device name matches the official Wii Remote prefix.
    private static bool IsWiimote(string? deviceName)
    {
        return !string.IsNullOrEmpty(deviceName)
            && deviceName.StartsWith(WiimoteNamePrefix, StringComparison.OrdinalIgnoreCase);
    }

    // [Shared - Pass 1 & Pass 2] Formats a BluetoothDeviceInfo struct into a readable string for diagnostic logging.
    private static string FormatDeviceSummary(in BluetoothDeviceInfo deviceInfo)
    {
        string displayName = string.IsNullOrEmpty(deviceInfo.szName) ? "<empty>" : deviceInfo.szName;
        return $"szName=\"{displayName}\", Address=0x{deviceInfo.Address:X12}, CoD=0x{deviceInfo.ulClassofDevice:X6}, fConnected={deviceInfo.fConnected}, fRemembered={deviceInfo.fRemembered}, fAuthenticated={deviceInfo.fAuthenticated}";
    }

    #region Win32 Bluetooth P/Invoke

    // P/Invoke (Platform Invoke) lets C# call native C/C++ functions inside
    // Windows system DLLs (here bthprops.cpl for Bluetooth and kernel32.dll for
    // closing handles).
    //
    //For clarity: P/INVOKE is given by .NET as garbage collection and memory safety.
    //bthprops.cpl is what windows gives to scan for bluetooth. That's a library I draw from for this file.
    //kernel32.dll corresponds to core windows functions, like CloseHandle(). We have to interact with this since bluetooth is part of windows settings.

    // [StructLayout(LayoutKind.Sequential)] forces .NET to lay out fields in memory
    // in the exact byte-by-byte order that C++ expects in Windows' bluetoothapis.h.
    // Windows also uses dwSize as a struct-version check: callers must populate
    // dwSize = Marshal.SizeOf<...>() before passing a struct to any Win32 function.

    // [Setup] Search parameters for enumerating local Bluetooth radios.
    [StructLayout(LayoutKind.Sequential)]
    private struct BluetoothFindRadioParams
    {
        public uint dwSize;
    }

    // [Shared - Pass 1 & Pass 2] Controls whether BluetoothFindFirstDevice searches the local cache
    // (Pass 1: fIssueInquiry = false) or runs a live radio scan (Pass 2: fIssueInquiry = true).
    [StructLayout(LayoutKind.Sequential)]
    private struct BluetoothDeviceSearchParams
    {
        public uint dwSize;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fReturnAuthenticated;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fReturnRemembered;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fReturnUnknown;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fReturnConnected;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fIssueInquiry;
        public byte cTimeoutMultiplier;
        public IntPtr hRadio;
    }

    // [Shared - Pass 1 & Pass 2] Win32 SYSTEMTIME layout embedded inside BluetoothDeviceInfo.
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime
    {
        public ushort wYear;
        public ushort wMonth;
        public ushort wDayOfWeek;
        public ushort wDay;
        public ushort wHour;
        public ushort wMinute;
        public ushort wSecond;
        public ushort wMilliseconds;
    }

    // [Shared - Pass 1 & Pass 2] Device metadata returned by Windows for each Bluetooth device.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BluetoothDeviceInfo
    {
        public uint dwSize;
        public ulong Address;
        public uint ulClassofDevice;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fConnected;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fRemembered;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAuthenticated;
        public SystemTime stLastSeen;
        public SystemTime stLastUsed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = BluetoothMaxNameSize)]
        public string szName;
    }

    // [Setup] Opens an enumeration handle for the first local Bluetooth radio.
    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern IntPtr BluetoothFindFirstRadio(ref BluetoothFindRadioParams pbtfrp, out IntPtr phRadio);

    // [Setup] Advances the radio enumeration handle to the next local Bluetooth radio.
    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindNextRadio(IntPtr hFind, out IntPtr phRadio);

    // [Setup] Closes the radio enumeration handle opened by BluetoothFindFirstRadio.
    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindRadioClose(IntPtr hFind);

    // [Shared - Pass 1 & Pass 2] Starts enumerating cached (Pass 1) or live-discovered (Pass 2) Bluetooth devices.
    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern IntPtr BluetoothFindFirstDevice(ref BluetoothDeviceSearchParams pbtsp, ref BluetoothDeviceInfo pbtdi);

    // [Shared - Pass 1 & Pass 2] Advances the device enumeration handle to the next Bluetooth device.
    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BluetoothDeviceInfo pbtdi);

    // [Shared - Pass 1 & Pass 2] Closes the device enumeration handle opened by BluetoothFindFirstDevice.
    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

    // [Pass 2] Refreshes device metadata (such as szName) when an inquiry result arrives without a name.
    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern uint BluetoothGetDeviceInfo(IntPtr hRadio, ref BluetoothDeviceInfo pbtdi);

    // [Pass 1] Deletes a cached/remembered Bluetooth device entry from Windows by MAC address.
    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern uint BluetoothRemoveDevice(ref ulong pAddress);

    // [Pass 2] Enables or disables a specific Bluetooth service (such as the HID profile) on a device.
    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern uint BluetoothSetServiceState(IntPtr hRadio, ref BluetoothDeviceInfo pbtdi, ref Guid pGuidService, uint dwServiceFlags);

    // [Setup] Closes a Win32 kernel handle (used here for each Bluetooth radio handle).
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    #endregion
}

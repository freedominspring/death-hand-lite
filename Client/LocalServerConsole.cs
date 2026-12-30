using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DeadSignalNative
{
    internal sealed class LocalServerConsole : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StartupInfo
        {
            internal int Size;
            internal string Reserved, Desktop, Title;
            internal uint X, Y, Width, Height, BufferWidth, BufferHeight, Fill, Flags;
            internal short Show, ReservedSize;
            internal IntPtr ReservedPointer, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo
        {
            internal IntPtr Process, Thread;
            internal uint ProcessId, ThreadId;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcessW(string application, StringBuilder command, IntPtr processAttributes,
            IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment, string directory,
            ref StartupInfo startup, out ProcessInfo process);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr process, uint milliseconds);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        private IntPtr handle;

        private LocalServerConsole(IntPtr process) { handle = process; }

        internal static LocalServerConsole Start(ProcessStartInfo start)
        {
            var environment = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry entry in start.EnvironmentVariables)
                environment[Convert.ToString(entry.Key)] = Convert.ToString(entry.Value);
            var block = new StringBuilder();
            foreach (var entry in environment) block.Append(entry.Key).Append('=').Append(entry.Value).Append('\0');
            block.Append('\0');
            IntPtr pointer = Marshal.StringToHGlobalUni(block.ToString());
            try {
                var startup = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfo)),
                    Title = "Death Hand Local Server", Flags = 1, Show = 1 };
                ProcessInfo process;
                // A new console with no inherited stdio handles prevents a visible-but-
                // empty window when the client itself was launched with redirected logs.
                const uint NewConsole = 0x10, UnicodeEnvironment = 0x400;
                if (!CreateProcessW(start.FileName, new StringBuilder("\"" + start.FileName + "\" " + start.Arguments),
                    IntPtr.Zero, IntPtr.Zero, false, NewConsole | UnicodeEnvironment, pointer, start.WorkingDirectory, ref startup, out process))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                CloseHandle(process.Thread);
                return new LocalServerConsole(process.Process);
            } finally { Marshal.FreeHGlobal(pointer); }
        }

        internal bool HasExited
        {
            get {
                uint result = WaitForSingleObject(handle, 0);
                if (result == uint.MaxValue) throw new Win32Exception(Marshal.GetLastWin32Error());
                return result == 0;
            }
        }

        public void Dispose()
        {
            if (handle == IntPtr.Zero) return;
            CloseHandle(handle);
            handle = IntPtr.Zero;
        }
    }
}

using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace DeadSignalNative
{
    // One-shot wakeups marshal to the UI thread; never accumulate frame callbacks.
    internal sealed class UiFrameTimer : IDisposable
    {
        private readonly Control owner;
        private readonly object gate = new object();
        private readonly NativeTimerHandle wakeup;
        private readonly ManualResetEvent shutdown = new ManualResetEvent(false);
        private readonly Thread waiter;
        private bool enabled, disposed, dispatching;
        private int interval = 1, generation, pendingGeneration = -1;
        internal event EventHandler Tick;
        internal readonly bool HighResolution;

        internal UiFrameTimer(Control owner)
        {
            this.owner = owner;
            wakeup = new NativeTimerHandle(out HighResolution);
            owner.HandleCreated += HandleCreated;
            owner.HandleDestroyed += HandleDestroyed;
            owner.Disposed += OwnerDisposed;
            waiter = new Thread(WaitForFrames) { IsBackground = true, Name = "Dead Signal frame wakeup" };
            waiter.Start();
        }

        internal int Interval
        {
            get { lock (gate) return interval; }
            set { lock (gate) { interval = Math.Max(1, value); Schedule(); } }
        }
        internal bool Enabled { get { lock (gate) return enabled; } }
        internal void Start()
        {
            lock (gate)
            {
                if (disposed || enabled) return;
                enabled = true; generation++; Schedule();
            }
        }
        internal void Stop()
        {
            lock (gate)
            {
                if (disposed) return;
                enabled = false; generation++; pendingGeneration = -1;
                CancelWaitableTimer(wakeup.SafeWaitHandle);
            }
        }
        private void Schedule()
        {
            if (!disposed && enabled && !dispatching && pendingGeneration < 0 && owner.IsHandleCreated && !owner.IsDisposed)
            {
                long due = -(long)interval * 10000;
                if (!SetWaitableTimer(wakeup.SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }
        private void WaitForFrames()
        {
            try
            {
                WaitHandle[] handles = { shutdown, wakeup };
                while (WaitHandle.WaitAny(handles) == 1) OnDue();
            }
            finally { wakeup.Dispose(); shutdown.Dispose(); }
        }
        private void OnDue()
        {
            int ticket;
            lock (gate)
            {
                if (disposed || !enabled || dispatching || pendingGeneration >= 0 || !owner.IsHandleCreated) return;
                ticket = generation; pendingGeneration = ticket;
            }
            try { owner.BeginInvoke(new Action(delegate { Dispatch(ticket); })); }
            catch (InvalidOperationException)
            {
                lock (gate) { if (pendingGeneration == ticket) pendingGeneration = -1; Schedule(); }
            }
        }
        private void Dispatch(int ticket)
        {
            lock (gate)
            {
                if (pendingGeneration != ticket) return;
                pendingGeneration = -1;
                if (disposed || !enabled || generation != ticket || owner.IsDisposed) { Schedule(); return; }
                dispatching = true;
            }
            try { var handler = Tick; if (handler != null) handler(this, EventArgs.Empty); }
            finally { lock (gate) { dispatching = false; Schedule(); } }
        }
        private void HandleCreated(object sender, EventArgs e) { lock (gate) Schedule(); }
        private void HandleDestroyed(object sender, EventArgs e)
        {
            lock (gate)
            {
                if (disposed) return;
                generation++; pendingGeneration = -1;
                CancelWaitableTimer(wakeup.SafeWaitHandle);
            }
        }
        private void OwnerDisposed(object sender, EventArgs e) { Dispose(); }
        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true; enabled = false; generation++; pendingGeneration = -1;
                CancelWaitableTimer(wakeup.SafeWaitHandle);
                shutdown.Set(); Tick = null;
            }
            owner.HandleCreated -= HandleCreated;
            owner.HandleDestroyed -= HandleDestroyed;
            owner.Disposed -= OwnerDisposed;
        }

        private sealed class NativeTimerHandle : WaitHandle
        {
            internal NativeTimerHandle(out bool highResolution)
            {
                IntPtr handle = IntPtr.Zero;
                try { handle = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x100002); }
                catch (EntryPointNotFoundException) { }
                highResolution = handle != IntPtr.Zero;
                if (!highResolution) handle = CreateWaitableTimer(IntPtr.Zero, false, null);
                if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                SafeWaitHandle = new SafeWaitHandle(handle, true);
            }
        }
        [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWaitableTimer(IntPtr attributes, bool manualReset, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long dueTime, int period, IntPtr completion, IntPtr argument, bool resume);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CancelWaitableTimer(SafeWaitHandle timer);
    }
}

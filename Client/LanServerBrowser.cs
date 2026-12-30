using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class LanServerEntry
    {
        public string Url, Name, Version;
        public override string ToString() { return Name + "  |  " + Url + "  |  v" + Version; }
    }

    internal static class LanServerBrowser
    {
        internal static List<LanServerEntry> Discover(string platform, int port = 0)
        {
            List<LanServerEntry> result = new List<LanServerEntry>();
            HashSet<string> seen = new HashSet<string>();
            JavaScriptSerializer json = new JavaScriptSerializer();
            string nonce = Guid.NewGuid().ToString("N");
            byte[] request = Encoding.UTF8.GetBytes(json.Serialize(new { type = "dead-signal-discover-v1", platform = platform, nonce = nonce }));
            using (UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
            {
                udp.EnableBroadcast = true;
                udp.Client.ReceiveTimeout = 200;
                HashSet<string> addresses = new HashSet<string> { "127.0.0.1", "255.255.255.255" };
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (UnicastIPAddressInformation item in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (item.Address.AddressFamily != AddressFamily.InterNetwork || item.IPv4Mask == null) continue;
                        byte[] ip = item.Address.GetAddressBytes(), mask = item.IPv4Mask.GetAddressBytes();
                        for (int i = 0; i < 4; i++) ip[i] |= (byte)~mask[i];
                        addresses.Add(new IPAddress(ip).ToString());
                    }
                }
                foreach (string address in addresses)
                    try { udp.Send(request, request.Length, new IPEndPoint(IPAddress.Parse(address), port > 0 ? port : platform == "native" ? 49150 : 49151)); } catch (SocketException) { }
                Stopwatch watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 1800)
                {
                    try
                    {
                        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        byte[] bytes = udp.Receive(ref remote);
                        if (bytes.Length > 1024) continue;
                        Dictionary<string, object> value = json.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                        if (value == null || !value.ContainsKey("type") || !value.ContainsKey("nonce") || !value.ContainsKey("platform") || !value.ContainsKey("port") || !value.ContainsKey("name") || !value.ContainsKey("version")) continue;
                        if ((string)value["type"] != "dead-signal-server-v1" || (string)value["nonce"] != nonce || (string)value["platform"] != platform) continue;
                        int httpPort = Convert.ToInt32(value["port"]);
                        if (httpPort < 1 || httpPort > 65535) continue;
                        string url = "http://" + remote.Address + ":" + httpPort;
                        if (seen.Add(url)) result.Add(new LanServerEntry { Url = url, Name = Convert.ToString(value["name"]), Version = Convert.ToString(value["version"]) });
                    }
                    catch (SocketException) { }
                    catch (ArgumentException) { }
                    catch (InvalidCastException) { }
                    catch (FormatException) { }
                    catch (OverflowException) { }
                }
            }
            result.Sort((a, b) => string.Compare(a.Url, b.Url, StringComparison.Ordinal));
            return result;
        }

        internal static string Pick(string platform, string currentUrl)
        {
            using (Form dialog = new Form())
            {
                dialog.Text = "Dead Signal " + platform + " - Connect to a server";
                dialog.ClientSize = new Size(650, 315);
                dialog.StartPosition = FormStartPosition.CenterScreen;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                Label label = new Label { Text = "Servers on your local network", AutoSize = true, Location = new Point(18, 16) };
                ListBox list = new ListBox { Left = 18, Top = 40, Width = 614, Height = 150 };
                TextBox address = new TextBox { Left = 18, Top = 212, Width = 614, Text = currentUrl };
                Label status = new Label { Left = 18, Top = 190, Width = 614, Height = 20, Text = "Scanning... You can also enter an IP address below." };
                Button scan = new Button { Text = "Scan Again", Left = 18, Top = 264, Width = 100 };
                Button local = new Button { Text = "This PC", Left = 126, Top = 264, Width = 100 };
                Button connect = new Button { Text = "Connect", Left = 416, Top = 264, Width = 100, DialogResult = DialogResult.OK };
                Button cancel = new Button { Text = "Cancel", Left = 524, Top = 264, Width = 108, DialogResult = DialogResult.Cancel };
                dialog.Controls.AddRange(new Control[] { label, list, address, status, scan, local, connect, cancel });
                dialog.AcceptButton = connect; dialog.CancelButton = cancel;
                list.SelectedIndexChanged += delegate { LanServerEntry entry = list.SelectedItem as LanServerEntry; if (entry != null) address.Text = entry.Url; };
                list.DoubleClick += delegate { if (list.SelectedItem != null) { dialog.DialogResult = DialogResult.OK; dialog.Close(); } };
                local.Click += delegate { address.Text = "http://localhost:3000"; };
                Action refresh = delegate
                {
                    scan.Enabled = false;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        List<LanServerEntry> servers = new List<LanServerEntry>();
                        string error = "";
                        try { servers = Discover(platform); } catch (Exception ex) { error = ex.Message; }
                        try { if (!dialog.IsDisposed && dialog.IsHandleCreated) dialog.BeginInvoke(new Action(delegate
                        {
                            if (dialog.IsDisposed) return;
                            list.Items.Clear(); foreach (LanServerEntry entry in servers) list.Items.Add(entry);
                            status.Text = error.Length > 0 ? "Discovery unavailable. Enter an IP address." : servers.Count == 0 ? "No server found. Check the host's Private-network firewall, or enter its IP." : "Select the host computer, then Connect.";
                            scan.Enabled = true;
                        })); } catch (InvalidOperationException) { }
                    });
                };
                scan.Click += delegate { refresh(); };
                dialog.Shown += delegate { refresh(); list.Focus(); };
                using (System.Windows.Forms.Timer controller = new System.Windows.Forms.Timer())
                {
                    ushort previous = 0;
                    controller.Interval = 80;
                    controller.Tick += delegate
                    {
                        NativeGamepadState pad;
                        for (int slot = 0; slot < 4; slot++)
                        {
                            if (!NativeXInput.TryGetState(slot, out pad)) continue;
                            int pressed = pad.Buttons & ~previous;
                            previous = pad.Buttons;
                            if ((pressed & NativeXInput.B) != 0) cancel.PerformClick();
                            else if ((pressed & NativeXInput.A) != 0) connect.PerformClick();
                            else if ((pressed & NativeXInput.X) != 0) scan.PerformClick();
                            else if (list.Items.Count > 0 && (pressed & (NativeXInput.DPadUp | NativeXInput.DPadDown)) != 0)
                                list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + ((pressed & NativeXInput.DPadDown) != 0 ? 1 : -1)));
                            break;
                        }
                    };
                    label.Text += "   |   D-pad: select   A: connect   B: cancel   X: rescan";
                    controller.Start();
                    return dialog.ShowDialog() == DialogResult.OK ? address.Text.Trim() : null;
                }
            }
        }
    }
}

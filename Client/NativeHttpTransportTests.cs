using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;

namespace DeadSignalNative
{
    internal static class NativeHttpTransportTests
    {
        internal static void VerifyApiIsolation(string url, Func<NativeServerResult> health)
        {
            if (!new Uri(url).IsLoopback) throw new InvalidOperationException("An isolated loopback fixture is required.");
            ServicePoint pool = ServicePointManager.FindServicePoint(new Uri(url));
            pool.ConnectionLimit = 2;
            HttpWebRequest[] held = new HttpWebRequest[2];
            Thread[] threads = new Thread[2];
            int opened = 0;
            using (CountdownEvent ready = new CountdownEvent(2))
            {
                try
                {
                    for (int i = 0; i < 2; i++)
                    {
                        int slot = i;
                        held[slot] = (HttpWebRequest)WebRequest.Create(url + "/__test/hold");
                        held[slot].Proxy = null;
                        held[slot].Timeout = 10000;
                        threads[slot] = new Thread(delegate()
                        {
                            bool signaled = false;
                            try
                            {
                                using (WebResponse response = held[slot].GetResponse())
                                using (StreamReader reader = new StreamReader(response.GetResponseStream()))
                                {
                                    Interlocked.Increment(ref opened);
                                    ready.Signal(); signaled = true;
                                    reader.ReadToEnd();
                                }
                            }
                            catch { if (!signaled) ready.Signal(); }
                        });
                        threads[slot].IsBackground = true;
                        threads[slot].Start();
                    }
                    if (!ready.Wait(5000)) throw new InvalidOperationException("Polling congestion fixture did not start.");
                    if (opened != 2) throw new InvalidOperationException("Polling fixture did not occupy both connections.");
                    Stopwatch elapsed = Stopwatch.StartNew();
                    NativeServerResult result = health();
                    if (!result.Ok || elapsed.ElapsedMilliseconds > 2500)
                        throw new InvalidOperationException("API blocked behind occupied polling slots: " + result.Error);
                    Console.WriteLine("API health with both default connection slots held PASS.");
                }
                finally
                {
                    foreach (HttpWebRequest request in held) if (request != null) request.Abort();
                    foreach (Thread thread in threads) if (thread != null) thread.Join(2000);
                }
            }
        }
    }
}

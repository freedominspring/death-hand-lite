using System;
using System.Globalization;
using System.IO;
using System.Net;

namespace DeadSignalNative
{
    internal static class NativeHttpTransport
    {
        private static readonly object logLock = new object();

        internal static void Configure(HttpWebRequest request, bool polling)
        {
            if (LiteOffline.Enabled) throw new InvalidOperationException("Lite does not use network transport.");
            // Long-held multiplayer polls must never occupy the API's connection slots.
            request.ConnectionGroupName = polling ? "DeadSignal.Polling" : "DeadSignal.Api";
            // Authentication bodies must never be forwarded to a redirect destination.
            request.AllowAutoRedirect = false;
            if (request.RequestUri.IsLoopback) request.Proxy = null;
            request.ServicePoint.ConnectionLimit = Math.Max(8, request.ServicePoint.ConnectionLimit);
            request.ServicePoint.Expect100Continue = false;
        }

        internal static void Record(string method, string serverUrl, string path, long elapsedMs, string status)
        {
            if (status.StartsWith("HTTP 2", StringComparison.Ordinal) &&
                path != "/health" && path != "/api/native/login" &&
                path != "/api/native/exploration-smp/info") return;
            try
            {
                Uri uri = new Uri(serverUrl);
                string endpoint = uri.Scheme + "://" + uri.Host + ":" + uri.Port;
                string line = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + " " +
                    method + " " + endpoint + path + " " + status + " " + elapsedMs + "ms" + Environment.NewLine;
                lock (logLock)
                {
                    Directory.CreateDirectory(Profile.DiagnosticDirectory);
                    string file = Path.Combine(Profile.DiagnosticDirectory, "connection.log");
                    if (File.Exists(file) && new FileInfo(file).Length > 1024 * 1024)
                    {
                        string previous = file + ".previous";
                        if (File.Exists(previous)) File.Delete(previous);
                        File.Move(file, previous);
                    }
                    File.AppendAllText(file, line);
                }
            }
            catch { } // Diagnostics must not prevent connection or expose credentials.
        }

        internal static string Failure(string serverUrl, string path, WebException error)
        {
            string reason;
            switch (error.Status)
            {
                case WebExceptionStatus.Timeout:
                    reason = "The server did not reply before the request timed out"; break;
                case WebExceptionStatus.ConnectFailure:
                    reason = "Could not connect. Check the server's listening address and port"; break;
                case WebExceptionStatus.NameResolutionFailure:
                    reason = "The server address could not be resolved"; break;
                case WebExceptionStatus.RequestCanceled:
                    reason = "The connection request was canceled before a response arrived"; break;
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.ReceiveFailure:
                case WebExceptionStatus.SendFailure:
                    reason = "The server connection closed before the request completed"; break;
                default:
                    reason = "The server request failed (" + error.Status + ")"; break;
            }
            Uri uri = new Uri(serverUrl);
            return reason + ". Endpoint: " + uri.Scheme + "://" + uri.Host + ":" + uri.Port +
                path + ". Details: data/diagnostics/connection.log.";
        }
    }
}

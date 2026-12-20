using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace Overspot;

internal static class SpotifyCallback
{
    internal static async Task<string> Receive(TcpListener server, string state, CancellationToken ct)
    {
        while (true)
        {
            using var connection = await server.AcceptTcpClientAsync(ct);
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                using var stream = connection.GetStream();
                var header = new byte[16384];
                int used = 0;
                while (used < header.Length)
                {
                    int count = await stream.ReadAsync(header.AsMemory(used), budget.Token);
                    if (count == 0) break;
                    used += count;
                    if (header.AsSpan(0, used).IndexOf("\r\n\r\n"u8) >= 0) break;
                }
                var lines = Encoding.ASCII.GetString(header, 0, used).Split("\r\n");
                var first = lines[0].Split(' ');
                const string prefix = "/callback?";
                if (first.Length != 3 || first[0] != "GET" || !first[1].StartsWith(prefix, StringComparison.Ordinal)) continue;
                if (!lines.Any(line => line.Equals($"Host: {server.LocalEndpoint}", StringComparison.OrdinalIgnoreCase))) continue;
                var query = HttpUtility.ParseQueryString(first[1][prefix.Length..]);
                if (query["state"] != state) continue;
                var code = query["code"];
                string body = string.IsNullOrEmpty(code) ? Lang.Get("BrowserDecline") :
                    Lang.Get("BrowserOK");
                var result = Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\n" +
                    "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n" + body);
                await stream.WriteAsync(result, budget.Token);
                if (string.IsNullOrEmpty(code)) throw new SpotifyError(Lang.Get("Cancelled"));
                return code;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (IOException) { }
        }
    }
}

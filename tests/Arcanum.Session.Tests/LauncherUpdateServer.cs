using System.Net;
using System.Net.Sockets;
using System.Text;
using Arcanum.Session.Launcher;

namespace Arcanum.Session.Tests;

/// <summary>A local HTTP server for the update tests: fixed answers by path, one request per connection, every request kept as text.</summary>
internal sealed class LauncherUpdateServer : IDisposable
{
    internal sealed record Answer(string Status, byte[] Body, string Headers = "", long? Length = null, TimeSpan Before = default, TimeSpan HoldAfter = default);

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();

    public LauncherUpdateServer()
    {
        _listener.Start();
        _ = Task.Run(ServeAsync);
    }

    public Dictionary<string, Answer> Answers { get; } = new(StringComparer.Ordinal);
    public List<string> Requests { get; } = [];
    public string Root => "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
    public LauncherUpdateAddresses Addresses => new(new Uri(Root + "/releases"), Root + "/download/", address => address.AbsoluteUri.StartsWith(Root + "/", StringComparison.Ordinal));

    public void Ok(string path, byte[] body) => Answers[path] = new("200 OK", body);
    public void Ok(string path, string body) => Ok(path, Encoding.UTF8.GetBytes(body));

    private async Task ServeAsync()
    {
        try
        {
            while (true) { var client = await _listener.AcceptTcpClientAsync(_stop.Token); _ = Task.Run(() => AnswerAsync(client)); }
        }
        catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        try
        {
            using var _ = client;
            var stream = client.GetStream();
            var text = new StringBuilder();
            var buffer = new byte[4096];
            while (!text.ToString().Contains("\r\n\r\n"))
            {
                var read = await stream.ReadAsync(buffer, _stop.Token);
                if (read == 0) return;
                text.Append(Encoding.ASCII.GetString(buffer, 0, read));
            }
            lock (Requests) Requests.Add(text.ToString());
            var path = text.ToString().Split(' ')[1];
            var answer = Answers.GetValueOrDefault(path) ?? new("404 Not Found", []);
            await Task.Delay(answer.Before, _stop.Token);
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {answer.Status}\r\nContent-Length: {answer.Length ?? answer.Body.Length}\r\nConnection: close\r\n{answer.Headers}\r\n"), _stop.Token);
            await stream.WriteAsync(answer.Body, _stop.Token);
            await Task.Delay(answer.HoldAfter, _stop.Token);
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or SocketException) { }
    }

    public void Dispose() { _stop.Cancel(); _listener.Stop(); }
}

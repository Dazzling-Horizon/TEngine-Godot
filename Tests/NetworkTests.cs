using System;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TEngine;

internal static class NetworkTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        var logs = Directory.CreateTempSubdirectory("TEngine-log-");
        var logger = new LogModule();
        try
        {
            string file = Path.Combine(logs.FullName, "demo.log");
            logger.Configure(file, 128);
            logger.Write(LogLevel.Debug, "hidden");
            logger.Write(LogLevel.Info, new string('a',90));
            logger.Write(LogLevel.Error,"expected");
            check(logger.Snapshot().Length == 2 && File.Exists(file+".1") && File.ReadAllText(file).Contains("expected"), "severity and rotation");
        }
        finally { logs.Delete(true); }
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var ct = cancel.Token;
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        using var listener = new HttpListener();
        var uri = new Uri($"http://127.0.0.1:{port}/");
        listener.Prefixes.Add(uri.AbsoluteUri);
        listener.Start();
        async Task Serve()
        {
            for (int i = 0; i < 2; ++i)
            {
                var ctx = await listener.GetContextAsync().WaitAsync(ct);
                using var response = ctx.Response;
                if (i == 0) await response.OutputStream.WriteAsync("42"u8.ToArray(),ct);
                else await ctx.Request.InputStream.CopyToAsync(response.OutputStream,ct);
            }
            var connection = await listener.GetContextAsync().WaitAsync(ct);
            using var peer = (await connection.AcceptWebSocketAsync(null)).WebSocket;
            var data = new byte[8192];
            var received = await peer.ReceiveAsync(data.AsMemory(),ct);
            await peer.SendAsync(data.AsMemory(0,3), WebSocketMessageType.Text,false,ct);
            await peer.SendAsync(data.AsMemory(3,received.Count - 3),WebSocketMessageType.Text,true,ct);
            await peer.CloseAsync(WebSocketCloseStatus.NormalClosure,"done",ct);
        }
        var server = Serve();
        var network = new NetworkModule();
        try
        {
            check(await network.GetAsync<int>(uri,ct) == 42, "HTTP GET");
            check(await network.PostAsync<string,string>(uri,"测试",ct) == "测试", "HTTP POST UTF8");
            GamePacket? echoed = null;
            bool closed = false;
            network.Received += p => echoed = p;
            network.Disconnected += _ => closed = true;
            await network.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"),ct);
            var id = await network.SendAsync("ping", 7,ct);
            while (!closed) { await Task.Delay(5,ct); network.Update(0,0); }
            check(echoed?.Type == "ping" && echoed.Sequence == id && echoed.Payload.GetInt32() == 7, "fragmented WebSocket message");
            check(!network.Connected, "clean WebSocket close");
            await server;
        }
        finally { network.Shutdown(); }
    }
}

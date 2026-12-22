using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Vega;

internal static class LocalChatTests
{
    private const string First = ": keepalive\r\n\r\ndata: {\"choices\":[{\"delta\":{\"role\":\"assistant\"}}]}\r\n\r\n" +
        "data: {\"choices\":[\r\ndata: {\"delta\":{\"content\":\"¡Hola\"}}]}\r\n\r\n";
    private const string Last = "data: {\"choices\":[{\"delta\":{\"content\":\"!\\n\"}}]}\n\ndata: [DONE]\n\n";
    private const string Incomplete = "La respuesta local se interrumpió o no tiene formato válido. Revisa el servidor e inténtalo de nuevo.";

    private static int Main()
    {
        var tests = new Action[] {
            delegate { Stream("Magnitude", 10100, "/inference/v1/chat/completions"); },
            delegate { Stream("Ollama", 11434, "/v1/chat/completions"); },
            RejectUnsupportedInputs, ReportUnavailable, ReportMissingModel, RejectRedirect,
            RejectMalformedOrIncompleteStream, CancelBeforeRequest, CancelOpenStream
        };
        int passed = 0;
        foreach (Action test in tests)
        {
            try { test(); passed++; Console.WriteLine(test.Method.Name + ": passed"); }
            catch (Exception ex) { Console.Error.WriteLine(test.Method.Name + ": " + ex); }
        }
        Console.WriteLine("Local chat: " + passed + "/" + tests.Length + " passed.");
        return passed == tests.Length ? 0 : 1;
    }

    private static void Stream(string provider, int port, string path)
    {
        var firstDelta = new TaskCompletionSource<bool>();
        var deltas = new List<string>();
        using (var server = new FakeServer(async delegate(NetworkStream wire, string headers, string body)
        {
            Equal("POST " + path + " HTTP/1.1", headers.Split('\n')[0]);
            var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(body);
            Equal("local/model:small", json["model"]);
            Equal(true, json["stream"]);
            var messages = (System.Collections.ArrayList)json["messages"];
            Equal(2, messages.Count);
            Message(messages[0], "system", "Eres ‘Vega’.\nEscucha.");
            Message(messages[1], "user", "¿Qué es una \"Saga\"?");
            StartChunks(wire);
            SendChunk(wire, First);
            await firstDelta.Task;
            SendChunk(wire, Last);
            SendText(wire, "0\r\n\r\n");
        }))
        {
            LocalChat client = Client(server, port, path);
            Task request = client.StreamAsync(provider, "local/model:small", "Eres ‘Vega’.\nEscucha.", "¿Qué es una \"Saga\"?", delegate(string delta)
            {
                deltas.Add(delta);
                firstDelta.TrySetResult(true);
            }, CancellationToken.None);
            WaitForRequest(server, request);
            server.Completion.GetAwaiter().GetResult();
            Equal(2, deltas.Count);
            Equal("¡Hola", deltas[0]);
            Equal("!\n", deltas[1]);
        }
    }

    private static void RejectUnsupportedInputs()
    {
        var client = UncalledClient();
        Error("Elige Magnitude u Ollama como proveedor local.", delegate { Run(client, "Otro", "model"); });
        Error("Selecciona o escribe el identificador de un modelo local.", delegate { Run(client, "Magnitude", " "); });
        foreach (string model in new[] { "kimi-k2.5:cloud", "gpt-oss:120b-cloud", "remote-CLOUD", "https://example.test/model" })
            Error("Los modelos en la nube no están permitidos. Elige un modelo instalado localmente.",
                delegate { Run(client, "Ollama", model); });
    }

    private static void ReportUnavailable()
    {
        const string message = "No se pudo conectar con Ollama. Inicia el servidor local y revisa el puerto 11434.";
        var client = new LocalChat(delegate { throw new WebException("offline", WebExceptionStatus.ConnectFailure); });
        Error(message, delegate { Run(client, "Ollama", "model"); });
    }

    private static void ReportMissingModel()
    {
        ResponseError("404 Not Found", "", "No se encontró el modelo local en Ollama. Comprueba el identificador y que el modelo esté instalado.");
    }

    private static void RejectRedirect()
    {
        ResponseError("307 Temporary Redirect", "", "Ollama intentó redirigir la solicitud. Revisa la configuración del servidor local.",
            "Location: http://127.0.0.1:1/otro\r\n");
    }

    private static void RejectMalformedOrIncompleteStream()
    {
        ResponseError("200 OK", "data: no es JSON\n\n", Incomplete);
        ResponseError("200 OK", First, Incomplete, "", "¡Hola");
        ResponseError("200 OK", "data: {\"error\":{\"message\":\"internal\"}}\n\n",
            "Ollama no pudo generar la respuesta. Revisa que el modelo local esté instalado y disponible.");
        ResponseError("200 OK", "data: [DONE]\n\n", "El modelo local no devolvió texto. Prueba otra pregunta u otro modelo instalado.");
    }

    private static void CancelBeforeRequest()
    {
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            Canceled(cancel.Token, delegate {
                UncalledClient().StreamAsync("Ollama", "model", "sys", "pregunta", UnexpectedDelta, cancel.Token).GetAwaiter().GetResult();
            });
        }
    }

    private static void CancelOpenStream()
    {
        var deltas = new List<string>();
        var firstDelta = new TaskCompletionSource<bool>();
        var stop = new TaskCompletionSource<bool>();
        using (var cancel = new CancellationTokenSource())
        using (var server = new FakeServer(async delegate(NetworkStream wire, string headers, string body)
        {
            StartChunks(wire);
            SendChunk(wire, First);
            await stop.Task;
        }))
        {
            Task request = Client(server, 11434, "/v1/chat/completions").StreamAsync("Ollama", "model", "sys", "pregunta", delegate(string delta)
            {
                deltas.Add(delta);
                firstDelta.TrySetResult(true);
            }, cancel.Token);
            try
            {
                Task ready = Task.WhenAny(firstDelta.Task, request, server.Completion, Task.Delay(3000)).GetAwaiter().GetResult();
                if (ready != firstDelta.Task)
                {
                    if (ready == server.Completion || ready == request) ready.GetAwaiter().GetResult();
                    throw new Exception("Expected text while the stream was open");
                }
                cancel.Cancel();
                Canceled(cancel.Token, delegate { WaitForRequest(server, request); });
                Equal(1, deltas.Count);
                Equal("¡Hola", deltas[0]);
            }
            finally { stop.TrySetResult(true); }
            server.Completion.GetAwaiter().GetResult();
        }
    }

    private static void ResponseError(string status, string body, string message, string headers = "", string expectedText = "")
    {
        var actual = new StringBuilder();
        using (var server = new FakeServer(delegate(NetworkStream wire, string requestHeaders, string requestBody)
        {
            Send(wire, status, body, headers);
            return Task.FromResult(0);
        }))
        {
            LocalChat client = Client(server, 11434, "/v1/chat/completions");
            Error(message, delegate {
                client.StreamAsync("Ollama", "model", "sys", "pregunta", delegate(string d) { actual.Append(d); }, CancellationToken.None)
                    .GetAwaiter().GetResult();
            });
            server.Completion.GetAwaiter().GetResult();
            Equal(expectedText, actual.ToString());
        }
    }

    private static void WaitForRequest(FakeServer server, Task request)
    {
        Task timeout = Task.Delay(3000);
        Task finished = Task.WhenAny(request, server.Completion, timeout).GetAwaiter().GetResult();
        if (finished == server.Completion)
        {
            server.Completion.GetAwaiter().GetResult();
            finished = Task.WhenAny(request, timeout).GetAwaiter().GetResult();
        }
        if (finished == timeout) throw new Exception("Expected the local request to finish");
        request.GetAwaiter().GetResult();
    }

    private static LocalChat Client(FakeServer server, int port, string path)
    {
        return new LocalChat(delegate(Uri uri)
        {
            Equal("http://127.0.0.1:" + port + path, uri.AbsoluteUri);
            var request = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + server.Port + path);
            request.Proxy = new ForbiddenProxy();
            return request;
        });
    }

    private static LocalChat UncalledClient()
    {
        return new LocalChat(delegate { throw new Exception("Unexpected HTTP request"); });
    }

    private static void Run(LocalChat client, string provider, string model)
    {
        client.StreamAsync(provider, model, "sys", "pregunta", UnexpectedDelta, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static void UnexpectedDelta(string delta) { throw new Exception("Unexpected text: " + delta); }

    private static void Canceled(CancellationToken token, Action run)
    {
        try { run(); }
        catch (OperationCanceledException ex) { Equal(token, ex.CancellationToken); return; }
        throw new Exception("Expected cancellation");
    }

    private static void Error(string expected, Action run)
    {
        try { run(); }
        catch (InvalidOperationException ex) { Equal(expected, ex.Message); return; }
        throw new Exception("Expected error: " + expected);
    }

    private static void Message(object message, string role, string content)
    {
        var fields = (Dictionary<string, object>)message;
        Equal(role, fields["role"]);
        Equal(content, fields["content"]);
    }

    private static void Equal(object expected, object actual)
    {
        if (!object.Equals(expected, actual)) throw new Exception("Expected <" + expected + ">; got <" + actual + ">");
    }

    private static void Send(NetworkStream wire, string status, string body, string headers = "")
    {
        SendText(wire, "HTTP/1.1 " + status + "\r\nContent-Type: text/event-stream\r\nConnection: close\r\n" + headers + "\r\n" + body);
    }

    private static void StartChunks(NetworkStream wire)
    {
        SendText(wire, "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nTransfer-Encoding: chunked\r\n\r\n");
    }

    private static void SendChunk(NetworkStream wire, string value)
    {
        SendText(wire, Encoding.UTF8.GetByteCount(value).ToString("X") + "\r\n" + value + "\r\n");
    }

    private static void SendText(NetworkStream wire, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        wire.Write(bytes, 0, bytes.Length);
    }

    private sealed class ForbiddenProxy : IWebProxy
    {
        public ICredentials Credentials { get; set; }
        public Uri GetProxy(Uri uri) { throw new Exception("Proxy used for a local request"); }
        public bool IsBypassed(Uri uri) { throw new Exception("Proxy consulted for a local request"); }
    }

    private sealed class FakeServer : IDisposable
    {
        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        public int Port { get { return ((IPEndPoint)listener.LocalEndpoint).Port; } }
        public Task Completion { get; private set; }

        public FakeServer(Func<NetworkStream, string, string, Task> respond)
        {
            listener.Start();
            Completion = Task.Run(async delegate
            {
                using (TcpClient client = await listener.AcceptTcpClientAsync())
                using (NetworkStream wire = client.GetStream())
                {
                    var headers = new StringBuilder();
                    using (var reader = new BinaryReader(wire, Encoding.ASCII, true))
                    {
                        while (!headers.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                            headers.Append((char)reader.ReadByte());
                        string headerText = headers.ToString().Replace("\r", "");
                        int length = 0;
                        foreach (string header in headerText.Split('\n'))
                            if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                length = int.Parse(header.Substring("Content-Length:".Length));
                        await respond(wire, headerText, Encoding.UTF8.GetString(reader.ReadBytes(length)));
                    }
                }
            });
        }

        public void Dispose() { listener.Stop(); }
    }
}

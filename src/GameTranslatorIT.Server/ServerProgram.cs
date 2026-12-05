using System.IO;
using System.Net;
using System.Net.Sockets;
using GameTranslatorIT.Server.Contracts;

namespace GameTranslatorIT.Server;

/// <summary>
/// Servizio locale di assistenza e autenticazione amministratore.
/// Viene avviato dall'app con l'argomento --server, in un processo separato:
/// l'interfaccia non può concedere privilegi da sola, deve ottenere un token
/// da questo servizio e ogni azione amministratore viene verificata qui.
/// </summary>
public static class ServerProgram
{
    public const string ServerArgument = "--server";

    public static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        var options = ServerOptions.FromArguments(args);
        ServerLog.Initialize(options.ServerLogPath);

        var version = typeof(ServerProgram).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        ServerLog.Write("INFO", $"Avvio servizio assistenza {version} (PID {Environment.ProcessId}).");

        FileStream? lockFile = null;
        try
        {
            lockFile = new FileStream(
                Path.Combine(options.DataDirectory, "server.lock"),
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
        }
        catch (IOException)
        {
            ServerLog.Write("INFO", "Servizio già attivo in un altro processo: uscita.");
            return 0;
        }

        using (lockFile)
        {
            TcpListener listener;
            try
            {
                var bindAddress = IPAddress.TryParse(options.BindAddress, out var parsedBind)
                    ? parsedBind
                    : IPAddress.Loopback;
                listener = new TcpListener(bindAddress, options.Port);
                listener.Start(100);
            }
            catch (Exception ex)
            {
                ServerLog.Write("ERROR", $"Impossibile avviare il servizio: {ex.Message}");
                return 1;
            }

            var endpoint = listener.LocalEndpoint as IPEndPoint ?? throw new InvalidOperationException("Endpoint non disponibile.");
            var endpointInfo = new EndpointInfo
            {
                Port = endpoint.Port,
                ProcessId = Environment.ProcessId,
                StartedAt = DateTimeOffset.UtcNow
            };
            AdminCredentialStore.WriteAtomic(options.EndpointPath, ApiJson.Serialize(endpointInfo));
            var reachable = IPAddress.IsLoopback(endpoint.Address)
                ? "solo loopback"
                : "rete locale/Internet";
            ServerLog.Write("INFO", $"In ascolto su http://{options.BindAddress}:{endpoint.Port}/ ({reachable}).");

            var clock = new ActivityClock();
            clock.Touch();
            var credentials = new AdminCredentialStore(options);
            var sessions = new SessionStore(options);
            var tickets = new TicketStore(options);
            var router = new RequestRouter(credentials, sessions, tickets, version);

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var watchdog = WatchdogAsync(stop, clock);

            try
            {
                while (!stop.IsCancellationRequested)
                {
                    TcpClient client;
                    try
                    {
                        client = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (SocketException ex)
                    {
                        ServerLog.Write("WARN", $"Connessione non accettata: {ex.Message}");
                        continue;
                    }

                    _ = HandleClientAsync(client, router, clock, stop.Token);
                }
            }
            finally
            {
                listener.Stop();
                TryDeleteEndpoint(options.EndpointPath, endpointInfo.ProcessId);
                ServerLog.Write("INFO", "Servizio assistenza arrestato.");
            }

            try { await watchdog.ConfigureAwait(false); } catch { /* Arresto già in corso. */ }
        }

        return 0;
    }

    private static async Task WatchdogAsync(CancellationTokenSource stop, ActivityClock clock)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stop.Token).ConfigureAwait(false);
                if (DateTimeOffset.UtcNow - clock.LastActivity <= ServerOptions.IdleTimeout) continue;
                ServerLog.Write("INFO", "Nessuna attività: arresto automatico del servizio assistenza.");
                stop.Cancel();
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // Arresto regolare.
        }
    }

    private static async Task HandleClientAsync(
        TcpClient client, RequestRouter router, ActivityClock clock, CancellationToken stopToken)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                await using var stream = client.GetStream();
                var request = await HttpRequest.ReadAsync(stream, ServerOptions.MaxBodyBytes, timeout.Token)
                    .ConfigureAwait(false);
                if (request is null) return;

                clock.Touch();
                var response = await router.HandleAsync(request).ConfigureAwait(false);
                await response.WriteAsync(stream, timeout.Token).ConfigureAwait(false);
            }
            catch (HttpProtocolException ex)
            {
                try
                {
                    await using var stream = client.GetStream();
                    await HttpResponse.Error(ex.StatusCode, ex.Message).WriteAsync(stream, CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch
                {
                    // Il client ha già chiuso la connessione.
                }
            }
            catch (OperationCanceledException)
            {
                // Timeout o arresto del servizio.
            }
            catch (Exception ex)
            {
                ServerLog.Write("WARN", $"Richiesta non completata: {ex.Message}");
            }
        }
    }

    private static void TryDeleteEndpoint(string path, int processId)
    {
        try
        {
            if (!File.Exists(path)) return;
            var info = ApiJson.Deserialize<EndpointInfo>(File.ReadAllText(path));
            if (info?.ProcessId == processId) File.Delete(path);
        }
        catch
        {
            // Il file verrà sovrascritto al prossimo avvio.
        }
    }
}

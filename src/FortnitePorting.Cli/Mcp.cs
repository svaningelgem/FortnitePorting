using System.ComponentModel;
using System.Net;
using System.Text.Json;
using CUE4Parse_Conversion.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog;

namespace FortnitePorting.Cli;

internal static class Mcp
{
    public const int DefaultPort = 24680;

    public static async Task RunAsync(CliSettings settings, int? port, CancellationToken cancellationToken)
    {
        var files = new Lazy<Task<GameFiles>>(() => GameFiles.LoadAsync(settings));
        using var exporting = new SemaphoreSlim(1, 1);

        var options = new McpServerOptions
        {
            ServerInfo = new Implementation { Name = "FortnitePorting.Cli", Version = Program.Version },
            ToolCollection =
            [
                McpServerTool.Create(
                    ([Description(Outfits.SEARCH_DESCRIPTION)] string? search = null, CancellationToken cancellationToken = default) =>
                        Report(async () => string.Join('\n', await Outfits.ListAsync(await files.Value, search, cancellationToken))),
                    new McpServerToolCreateOptions { Name = "list_outfits", Description = Outfits.LIST_DESCRIPTION, ReadOnly = true }),
                McpServerTool.Create(
                    ([Description(Outfits.ID_DESCRIPTION)] string id,
                        [Description(Outfits.STYLES_DESCRIPTION)] string[]? styles = null,
                        [Description(Outfits.TARGET_DESCRIPTION)] ExportTarget to = ExportTarget.Blender,
                        CancellationToken cancellationToken = default) => Report(async () =>
                    {
                        var chosenStyles = Outfits.ParseStyles(styles ?? []);
                        await exporting.WaitAsync(cancellationToken);
                        try
                        {
                            return await Outfits.ExportAsync(settings, await files.Value, id, chosenStyles, to, null, cancellationToken);
                        }
                        finally
                        {
                            exporting.Release();
                        }
                    }),
                    new McpServerToolCreateOptions { Name = "export_outfit", Description = "Export one outfit to Blender or Unreal running the Fortnite Porting plugin, or to the assets folder" }),
                McpServerTool.Create(
                    ([Description(Weapons.SEARCH_DESCRIPTION)] string? search = null, CancellationToken cancellationToken = default) =>
                        Report(async () => string.Join('\n', await Weapons.ListAsync(await files.Value, search, cancellationToken))),
                    new McpServerToolCreateOptions { Name = "list_weapons", Description = Weapons.LIST_DESCRIPTION, ReadOnly = true }),
                McpServerTool.Create(
                    ([Description(Weapons.PATH_DESCRIPTION)] string path,
                        [Description(Export.TARGET_DESCRIPTION)] ExportTarget to = ExportTarget.Blender,
                        [Description(Export.FORMAT_DESCRIPTION)] EMeshFormat? format = null,
                        CancellationToken cancellationToken = default) => Report(async () =>
                    {
                        await exporting.WaitAsync(cancellationToken);
                        try
                        {
                            return await Weapons.ExportAsync(settings, await files.Value, path, to, format, null, cancellationToken);
                        }
                        finally
                        {
                            exporting.Release();
                        }
                    }),
                    new McpServerToolCreateOptions { Name = "export_weapon", Description = Weapons.EXPORT_DESCRIPTION + "; an AssetsFolder export lists the files it wrote" }),
                McpServerTool.Create(
                    ([Description(Assets.SEARCH_DESCRIPTION)] string search, [Description(Assets.LIMIT_DESCRIPTION)] int limit = Assets.DefaultLimit) =>
                        Report(async () => string.Join('\n', Assets.Find(await files.Value, search, limit))),
                    new McpServerToolCreateOptions { Name = "find_assets", Description = Assets.FIND_DESCRIPTION, ReadOnly = true }),
                McpServerTool.Create(
                    ([Description(Assets.PATH_DESCRIPTION)] string path, [Description(Assets.ROW_DESCRIPTION)] string? row = null) =>
                        Report(async () => await Assets.DumpAsync(await files.Value, path, row)),
                    new McpServerToolCreateOptions { Name = "dump_asset", Description = Assets.DUMP_DESCRIPTION, ReadOnly = true })
            ]
        };

        try
        {
            if (port is null)
            {
                // stdout carries the protocol
                Console.SetOut(Console.Error);
                await using var server = McpServer.Create(new StdioServerTransport("FortnitePorting"), options);
                await server.RunAsync(cancellationToken);
            }
            else
            {
                _ = Task.Run(() => files.Value);
                await ServeHttpAsync(port.Value, options, cancellationToken);
            }
        }
        finally
        {
            if (files is { IsValueCreated: true, Value.IsCompletedSuccessfully: true })
                files.Value.Result.Dispose();
        }
    }

    private static async Task ServeHttpAsync(int port, McpServerOptions options, CancellationToken cancellationToken)
    {
        using var listener = new HttpListener();
        try
        {
            listener.Prefixes.Add($"http://localhost:{port}/");
            listener.Start();
        }
        catch (Exception e) when (e is HttpListenerException or ArgumentException)
        {
            throw new InvalidOperationException($"Can't serve on port {port}: {e.Message} Pass another --port.");
        }

        await using var stop = cancellationToken.Register(listener.Stop);
        Console.WriteLine($"Serving MCP at http://localhost:{port}/mcp until Ctrl+C. Add it to your assistant with:");
        foreach (var (assistant, command) in ReadmeClientCommands())
            Console.WriteLine($"  {assistant,-12} {command.Replace($"localhost:{DefaultPort}", $"localhost:{port}")}");
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            _ = HandleAsync(context, options, cancellationToken);
        }
    }

    // the README's table of assistants, so the two can't disagree
    private static IEnumerable<(string Assistant, string Command)> ReadmeClientCommands()
    {
        using var readme = new StreamReader(typeof(Mcp).Assembly.GetManifestResourceStream("README.md")!);
        return readme.ReadToEnd().Split('\n')
            .Where(line => line.StartsWith('|') && line.Contains($"localhost:{DefaultPort}/mcp"))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Select(cells => (cells[1], cells[2].Trim('`')))
            .ToList();
    }

    // stateless: no server-to-client notifications
    private static async Task HandleAsync(HttpListenerContext context, McpServerOptions options, CancellationToken cancellationToken)
    {
        using var response = context.Response;
        try
        {
            if (context.Request.HttpMethod != "POST")
            {
                response.StatusCode = (int) HttpStatusCode.MethodNotAllowed;
                response.AddHeader("Allow", "POST");
                return;
            }

            // only this PC, and no web pages: only browsers send an Origin
            if (!context.Request.IsLocal || context.Request.Headers["Origin"] is not null)
            {
                response.StatusCode = (int) HttpStatusCode.Forbidden;
                return;
            }

            var message = await JsonSerializer.DeserializeAsync(context.Request.InputStream, McpJsonUtilities.DefaultOptions.GetTypeInfo<JsonRpcMessage>(), cancellationToken);
            if (message is not JsonRpcRequest)
            {
                response.StatusCode = (int) HttpStatusCode.Accepted;
                return;
            }

            if (context.Request.Headers["MCP-Protocol-Version"] is { } protocolVersion)
                (message.Context ??= new()).ProtocolVersion = protocolVersion;

            await using var transport = new StreamableHttpServerTransport { Stateless = true };
            await using var server = McpServer.Create(transport, options);
            _ = server.RunAsync(cancellationToken);
            response.ContentType = "text/event-stream";
            response.AddHeader("Cache-Control", "no-cache, no-store");
            await transport.HandlePostRequestAsync(message, response.OutputStream, cancellationToken);
        }
        catch (JsonException)
        {
            response.StatusCode = (int) HttpStatusCode.BadRequest;
        }
        catch (Exception e) when (e is HttpListenerException or OperationCanceledException)
        {
            // the client or the server went away
        }
        catch (Exception e)
        {
            Log.Error(e, "MCP request failed");
        }
    }

    private static async Task<string> Report(Func<Task<string>> tool)
    {
        try
        {
            return await tool();
        }
        catch (Exception e) when (Program.IsUserError(e))
        {
            throw new McpException(e.Message);
        }
    }
}
